using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using System.Globalization;
using static System.Globalization.CultureInfo;

public record ReportView(string Key,string Title,string[] Fields,string[] Columns,List<string[]> Rows,string Summary);

[Authorize(Roles="Admin,Report")]
public class ReportsController(Store store):Controller {
    public static readonly Dictionary<string,string> Menu=new(){
        ["all"]="All devices",["computers"]="Computers",["pm"]="Annual computer PM",["repairs"]="Computer repairs",["pbx"]="Telephony & PBX",["cloud"]="Hosting & Cloud",["servers"]="Servers & VMs",["network"]="Network & VLANs",["wireless"]="Wireless",
        ["cctv"]="CCTV inventory",["access"]="Camera permissions",["internet"]="Internet lines",["nas"]="NAS storage",
        ["backup"]="Backup tasks",["email"]="Email accounts",["licenses"]="Subscriptions & licenses",
        ["printers"]="Printers",["power"]="UPS & cabinets",["warranty"]="Warranties",["maintenance"]="Maintenance costs",["renewals"]="Renewals"
    };
    static readonly Dictionary<string,string> Headers=new(){
        ["computers"]="Computer|Department|Employee|Status|Brand|Model|Serial number|IP address|Location|CPU|RAM|Disk|OS|Office|Domain|DHCP|Antivirus",
        ["pm"]="Computer|Department|Employee|Year|Status|PM date|Condition|RAM total|RAM used|RAM free|Disk total|Disk used|Disk free|Performed by",
        ["repairs"]="Computer|Department|Maintenance date|Fault|Status|Completion date|Performed by|Replaced parts|Cost",
        ["cloud"]="Category|Name|Provider|Expiry date|Auto renewal|Renewal cost|Currency",
        ["pbx"]="PBX|Extension|Caller ID name|Employee|Department|Manufacturer|Model|MAC address|IP address",
        ["all"]="Category|Name|IP address|Model|Serial number|Location|Department|Warranty expiry",
        ["servers"]="Name|Type|Host|IP address|Operating system|CPU|RAM (GB)|Disks (GB)|Location",
        ["network"]="Category|Name|IP address|Model|Location|VLAN ID|Gateway|Ports|Firmware",
        ["wireless"]="Category|Name|IP address|Location|Controller|Site|SSIDs",
        ["cctv"]="Category|Name|IP address|Model|Location|Total channels|Used|Available|Brand|MAC address|Serial number|Firmware version",
        ["access"]="Recorder|Employee|Department|User type|Live|Playback|Export|PTZ",
        ["internet"]="Provider|Reference|Building|Account manager|Mobile|Email",
        ["nas"]="Name|IP address|Model|Capacity (TB)|DSM|Location",
        ["backup"]="Device|Job|Schedule|Days|Times|Status|Retention",
        ["email"]="Email|Type|Subscription|Employee|Department|Expiry date|Mobile access|Status",
        ["licenses"]="Category|Name|Type|Seats|Expiry date|Renewal date",
        ["printers"]="Model|Connection|IP address|Ink / Toner|Department|Employee|Location|Serial number",
        ["power"]="Category|Name|Location|Capacity|Battery count|Next battery replacement|Total U|Used U|Available U|Used holes|Free holes",
        ["warranty"]="Name|Category|Expiry date|Days left|Status",
        ["maintenance"]="Name|Category|Location|Department|Maintenance date|Fault|Replaced parts|Provider|Cost",
        ["renewals"]="Name|Category|Due date|Days left|Status"
    };
    [HttpGet("/reports")]
    public IActionResult Index(string report="all",string? q=null,string? location=null,string? department=null,
        DateOnly? from=null,DateOnly? to=null,string? period=null,[FromQuery] string[]? col=null,bool excel=false){
        if(!Menu.TryGetValue(report,out var title)||!ModelState.IsValid||from>to)return BadRequest("Check report and date range.");
        var fields=Headers[report].Split('|');
        var columns=fields.Where(f=>col==null||col.Length==0||col.Contains(f)).ToArray();
        if(columns.Length==0)return BadRequest("Choose at least one available column.");
        var indexes=columns.Select(x=>Array.IndexOf(fields,x)).ToArray();
        var rows=new List<string[]>();decimal total=0;int missing=0;
        int dateIndex=Array.FindIndex(fields,f=>f.EndsWith(" date")||f=="Next battery replacement"||f=="Warranty expiry");
        var today=HomeController.Today;
        // Column selection only projects already safe cells. Never map request keys to inventory fields.
        void Add(params string[] cells){
            string At(string name)=>Array.IndexOf(fields,name) is int i&&i>=0?cells[i]:"";
            if(!At("Location").Contains(location??"",StringComparison.OrdinalIgnoreCase)||!At("Department").Contains(department??"",StringComparison.OrdinalIgnoreCase))return;
            if(dateIndex>=0&&(from.HasValue||to.HasValue||period is "expired" or "soon")){
                if(!DateOnly.TryParseExact(cells[dateIndex],"yyyy-MM-dd",out var d)||d<from||d>to)return;
                if(period=="expired"&&d>=today||period=="soon"&&(d<today||d>today.AddDays(30)))return;
            }
            if(!cells.Any(s=>s.Contains(q?.Trim()??"",StringComparison.OrdinalIgnoreCase)))return;
            if((report=="maintenance"||report=="repairs")&&columns.Contains("Cost")){
                if(decimal.TryParse(cells[^1],NumberStyles.AllowDecimalPoint|NumberStyles.AllowLeadingSign,InvariantCulture,out var amount)&&amount is > -1000000000000m and < 1000000000000m){
                    cells[^1]=amount.ToString("0.000",InvariantCulture);total+=decimal.Parse(cells[^1],InvariantCulture);
                }else missing++;
            }
            rows.Add(indexes.Select(i=>cells[i]).ToArray());
        }
        using var db=store.Open();
        if(report is "renewals" or "warranty"){
            var entries=new List<Entry>();
            using(var r=Store.Cmd(db,"SELECT id,title,category,due FROM imgr_renewals WHERE archived=0").ExecuteReader())
                while(r.Read())entries.Add(new(r.GetInt32(0),r.GetString(1),r.GetString(2),DateOnly.FromDateTime(r.GetDateTime(3)),0));
            Inventory.Alerts(db,entries);Asset.Alerts(db,entries);
            foreach(var e in entries.Where(e=>report=="renewals"||e.Category is "Warranty" or "Warranty expiry").OrderBy(e=>e.Due)){
                int days=e.Due.DayNumber-today.DayNumber;
                Add(e.Title,e.Category,e.Due.ToString("yyyy-MM-dd",InvariantCulture),days.ToString(),days<0?"Expired":days==0?"Due today":days<=30?"Within 30 days":"Upcoming");
            }
        }else{
            var servers=Inventory.Read(db).Where(s=>!s.Archived).ToDictionary(s=>s.Id.ToString());
            var assets=Asset.Read(db).Where(a=>!a.Archived&&a.Kind is not ("pdus" or "vpn" or "credentials")).ToDictionary(a=>a.Id.ToString());
            string Name(string id)=>assets.GetValueOrDefault(id)?.Label??"";
            string Host(string id)=>servers.GetValueOrDefault(id)?.Label??"";
            void Maintenance(Inventory data,string label,string type){
                foreach(var m in data.Rows("Maintenance"))Add(label,type,data.Get("Location"),data.Get("Department"),m.Get("Maintenance date"),m.Get("Fault"),m.Get("Replaced parts"),m.Get("Provider"),m.Get("Cost"));
            }
            string Warranty(Inventory d)=>d.Get("Under warranty")=="yes"?d.Get("Warranty expiry"):"";
            foreach(var s in servers.Values){
                var d=s.Data;var h=d.Rows("Hardware").FirstOrDefault()??new Item();
                switch(report){
                    case "all":Add("Server",s.Label,d.Get("IP address"),h.Get("Model"),h.Get("Serial number"),d.Get("Location"),"",Warranty(d));break;
                    case "servers":Add(s.Label,d.Get("Type"),Host(d.Get("Host")),d.Get("IP address"),d.Get("Operating system"),d.Get("Type")=="VM"?h.Get("vCPU")+" vCPU":h.Get("CPU model"),h.Get("RAM (GB)"),string.Join(", ",d.Rows("Disks").Select(x=>x.Get("Capacity (GB)"))),d.Get("Location"));break;
                    case "maintenance":Maintenance(d,s.Label,"Server");break;
                    case "licenses":foreach(var r in d.Rows("Licenses"))Add(s.Label,r.Get("Product"),r.Get("Type"),r.Get("Quantity"),r.Get("Perpetual")=="yes"?"":r.Get("License expiry"),"");break;
                    case "backup":foreach(var r in d.Rows("Backup"))Add(s.Label,r.Get("Job name"),r.Get("Schedule"),"","",r.Get("Enabled"),r.Get("Retention"));break;
                }
            }
            foreach(var a in assets.Values){
                var d=a.Body;var k=a.Kind;var n=a.Label;var type=Asset.Titles[k];
                string G(string field)=>d.Get(field);
                string loc=G("Location"),model=G(k=="printers"?"Printer model":"Model");
                var ip=G(k=="controllers"?"Controller IP":k is "routers" or "firewalls"?"Management IP":"IP address");
                string Left(string size,int used)=>int.TryParse(size,out var max)?(max-used).ToString():"";
                switch(report){
                    case "cloud" when Asset.CloudKinds.Contains(k):
                        var provider=assets.GetValueOrDefault(G("Provider account"));
                        Add(type,n,G("Provider")!=""?G("Provider"):provider?.Body.Get("Provider")??"",G("Expiry date"),G("Auto renewal")=="yes"?"Yes":"No",G("Renewal cost"),G("Currency"));break;
                    case "pbx" when k=="pbx":
                        var phones=d.Rows("Phones").ToLookup(r=>r.Get("Extension"));
                        foreach(var ext in d.Rows("Extensions").Append(new Item()))
                            foreach(var phone in phones[ext.Key].DefaultIfEmpty(new Item()))
                                if(ext.Key!=""||phone.Key!="")Add(n,ext.Get("Extension number"),ext.Get("Caller ID name"),ext.Get("Employee name"),ext.Get("Department"),phone.Get("Manufacturer"),phone.Get("Model"),phone.Get("MAC address"),phone.Get("IP address"));
                        break;
                    case "computers" when k=="computers":
                        string First(string section,string f)=>d.Rows(section).FirstOrDefault()?.Get(f)??"";
                        Add(n,G("Department"),G("Employee name"),G("Status"),G("Brand"),model,G("Serial number"),ip,loc,First("Hardware","CPU"),First("Hardware","RAM"),string.Join(", ",d.Rows("Hardware").Select(r=>r.Get("Disk type")+" "+r.Get("Disk size"))),First("Software","Operating system"),First("Software","Microsoft Office"),First("Network & Security","Domain joined"),First("Network & Security","DHCP"),First("Network & Security","Antivirus"));break;
                    case "pm" when k=="computers":
                        foreach(var r in d.Rows("Preventive Maintenance"))Add(n,G("Department"),G("Employee name"),r.Get("Year"),r.Get("Status"),r.Get("PM date"),r.Get("Condition"),r.Get("RAM total"),r.Get("RAM used"),r.Get("RAM free"),r.Get("Disk total"),r.Get("Disk used"),r.Get("Disk free"),r.Get("Performed by"));break;
                    case "repairs" when k=="computers":
                        foreach(var r in d.Rows("Maintenance"))Add(n,G("Department"),r.Get("Maintenance date"),r.Get("Fault"),r.Get("Status"),r.Get("Completion date"),r.Get("Performed by"),r.Get("Replaced parts"),r.Get("Cost"));break;
                    case "all" when k is "computers" or "pbx" or "printers" or "switches" or "firewalls" or "routers" or "ups" or "racks" or "nas" or "recorders" or "cameras" or "controllers" or "aps" or "fingerprint":
                        Add(type,n,ip,model,G("Serial number"),loc,G("Department"),Warranty(d));break;
                    case "network" when k is "switches" or "firewalls" or "routers" or "vlans":
                        Add(type,n,k=="vlans"?G("Network address"):ip,model,loc,G("VLAN ID"),G("Gateway"),G("Total ports"),G(k=="switches"?"Firmware":"Firmware version"));break;
                    case "wireless" when k is "controllers" or "aps" or "ssids" or "sites":
                        var site=assets.GetValueOrDefault(G("Site"));
                        Add(type,n,ip,loc,Name(site?.Body.Get("Controller")??G("Controller")),Name(G("Site")),string.Join(", ",G("SSIDs").Split(',').Select(Name)));break;
                    case "cctv" when k is "recorders" or "cameras":
                        int channels=d.Rows("Channels").Count();Add(type,n,ip,model,loc,G("Total channels"),k=="recorders"?channels.ToString():"",Left(G("Total channels"),channels),G("Brand"),G("MAC address"),G("Serial number"),G("Firmware version"));break;
                    case "access" when k=="recorders":
                        foreach(var r in d.Rows("Users & permissions")){
                            string Scope(string right)=>r.Get("Access")=="Full"||r.Get(right)=="*"?"All":r.Get(right)==""?"None":string.Join(", ",d.Rows("Channels").Where(ch=>r.Get(right).Split(',').Contains(ch.Key)).Select(ch=>"CH"+ch.Get("Channel number")));
                            Add(n,r.Get("Employee name"),r.Get("Department"),r.Get("User type"),Scope("Live"),Scope("Playback"),Scope("Export"),Scope("PTZ"));
                        }break;
                    case "internet" when k=="internet":Add(G("Service provider"),G("Reference number"),G("Building number"),G("Account manager"),G("Manager mobile"),G("Manager email"));break;
                    case "nas" when k=="nas":Add(n,ip,model,G("Total capacity (TB)"),G("DSM version"),loc);break;
                    case "backup" when k=="nas":foreach(var r in d.Rows("Backup tasks"))Add(n,r.Get("Task name"),r.Get("Schedule"),r.Get("Days"),r.Get("Times"),r.Get("Status"),r.Get("Retention policy"));break;
                    case "email" when k=="mail":
                        var plan=assets.GetValueOrDefault(G("Subscription"));
                        foreach(var r in d.Rows("Employees").DefaultIfEmpty(new Item()))Add(n,G("Mailbox type"),plan?.Label??"",r.Get("Employee name"),G("Department")==""?r.Get("Department"):G("Department"),plan?.Body.Get("Expiry date")??"",G("Mobile access"),G("Status"));break;
                    case "licenses" when k is "plans" or "licenses":Add(type,n,G(k=="plans"?"Plan":"Purchase type"),G("Seats"),G("Expiry date"),G("Renewal date"));break;
                    case "licenses" when k=="firewalls":foreach(var r in d.Rows("Licenses"))Add(type,n,r.Get("License type"),"",r.Get("Expiry date"),r.Get("Renewal date"));break;
                    case "printers" when k=="printers":Add(model,G("Connection"),ip,G("Ink / Toner"),G("Department"),G("Employee name"),loc,G("Serial number"));break;
                    case "power" when k is "ups" or "racks":
                        var (used,holes)=Power.Usage(d);
                        Add(type,n,loc,(G("Capacity")+" "+G("Unit")).Trim(),G("Battery count"),G("Next battery replacement"),G("Rack size (U)"),k=="racks"?used.ToString():"",Left(G("Rack size (U)"),used),k=="racks"?holes.ToString():"",int.TryParse(G("Rack size (U)"),out int size)?(size*3-holes).ToString():"");break;
                    case "maintenance":Maintenance(d,n,type);break;
                }
            }
        }
        var summary=(report=="maintenance"||report=="repairs")&&columns.Contains("Cost")?$"Total {total:0.000} · Missing or invalid costs excluded: {missing}":"";
        var modelView=new ReportView(report,title,fields,columns,rows,summary);
        if(excel)return File(ReportBook.Write(modelView),"application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",$"IM-{report}-{today:yyyyMMdd}.xlsx");
        return View("~/Views/Home/Reports.cshtml",modelView);
    }
}
