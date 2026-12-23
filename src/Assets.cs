using MySqlConnector;
using static Store;
public record Asset(int Id,string Kind,int Version,Inventory Body,bool Archived){
    public static readonly Dictionary<string,string> Titles=new(){
        ["docs"]="IT Documentation",["computers"]="Computers",["departments"]="Departments",["cloud"]="Cloud services",["providers"]="Provider accounts",["hosting"]="Hosting",["domains"]="Domains",
        ["dns"]="DNS",["certs"]="SSL certificates",["websites"]="Websites & subdomains",
        ["pbx"]="Telephony & PBX",["printers"]="Printers",["firewalls"]="Firewalls",["routers"]="Routers",["vlans"]="VLAN Management",["ups"]="UPS",["racks"]="Cabinets & Racks",["pdus"]="PDUs",["switches"]="Network Switches",["mail"]="Email accounts",["plans"]="Email subscriptions",["licenses"]="Software licenses",
        ["recorders"]="NVR / DVR",["cameras"]="Camera Inventory",
        ["internet"]="Internet Lines",["vpn"]="VPN Accounts",["nas"]="NAS & Storage",
        ["controllers"]="Controllers",["sites"]="Sites",["ssids"]="SSIDs",
        ["aps"]="Access Points",["credentials"]="AP Credentials",["fingerprint"]="Fingerprint"
    };
    public static readonly string[] CloudKinds=["cloud","providers","hosting","domains","dns","certs","websites"];
    const string Auth="|Username:adminlogin|Password:secret";
    const string Service="|Provider account:providers|Provider|Purpose:long"+Auth;
    const string Billing="|Expiry date:date|Auto renewal:check|Renewal cost|Currency|Notes:long";
    const string W=Inventory.Warranty, Login="|Username|Password:secret";
    public static readonly Dictionary<string,Dictionary<string,string>> Schema=new(){
        ["docs"]=new(){
            ["Overview"]="Document title|Category:Recovery,Configuration,Emergency,Installation,Troubleshooting,Network diagram,Other|Status:Draft,Published,Under review|Revision|Owner|Last reviewed:date|Tags|Summary:long|Instructions:long|Verification:long|Rollback:long",
            ["Related devices"]="Device:endpoint|Purpose",
            ["Revision notes"]="Date:date|Revision|Author|Changes:long"
        },
        ["departments"]=new(){["Overview"]="Department name|Status:Active,Disabled|Notes:long"},
        ["computers"]=new(){
            ["Overview"]="Computer name|Computer type:Desktop,Laptop,All-in-One,Other|Brand|Model|Serial number|Department|Employee name|Login name|Location|Status:Active,Spare,Under Maintenance,Retired,Archived|Purchase date:date|IP address|MAC address|Notes:long"+W,
            ["Hardware"]="CPU|RAM|Disk type|Disk size|Graphics card",
            ["Network & Security"]="Domain joined:Yes,No|DHCP:Active,Not Active|Antivirus:Active,Not Active|Antivirus name",
            ["Software"]="Operating system|Microsoft Office|Installed applications:long|Software licenses:*licenses",
            ["Email & Printers"]="Email source|Printer source|Printer IP|Email accounts:*mail|Printers:*printers",
            ["Preventive Maintenance"]="Year|PM date:date|Status:Unconfirmed,Pending,In Progress,Completed,Requires Follow-up,Replacement Required|RAM total|RAM used|RAM free|Disk total|Disk used|Disk free|Condition|Performed by|Notes:long",
            ["Maintenance"]="Maintenance date:date|Fault|Status:Open,In Progress,Resolved|Completion date:date|Work performed:long|Replaced parts|Cost|Performed by|Covered by warranty:check|Notes:long",
            ["Assignment History"]="Employee name|Department|Login name|Assignment date:date|Return date:date|Issue condition|Return condition|Handover notes:long",
            ["Source history"]="Year|Original record:long"
        },
        ["providers"]=new(){["Overview"]="Account label|Provider|Dashboard URL|Purpose:long"+Auth+Billing},
        ["cloud"]=new(){["Overview"]="Service name|Service type"+Service+"|Dashboard URL|Plan|Subscription date:date"+Billing},
        ["hosting"]=new(){["Overview"]="Hosting name"+Service+"|Hosting type:Shared,VPS,Dedicated,Cloud,Other|Server IP|Control panel URL|Storage capacity|Subscription date:date"+Billing},
        ["domains"]=new(){["Overview"]="Domain name"+Service+"|Hosting:hosting|Registration date:date"+Billing},
        ["dns"]=new(){
            ["Overview"]="DNS zone|Domain:domains"+Service+"|Nameservers:long|Dashboard URL"+Billing,
            ["Records"]="Name|Record type:A,AAAA,CNAME,MX,TXT,NS,SRV,CAA,Other|Value:secret|TTL|Priority|Notes:long"
        },
        ["certs"]=new(){["Overview"]="Certificate name|Domain:domains"+Service+"|Certificate type|Issue date:date"+Billing},
        ["websites"]=new(){["Overview"]="Website name|Website URL|Subdomain|Domain:domains|Hosting:hosting|SSL certificate:certs"+Service+"|Physical directory|Database name|Database username:adminlogin|Database password:secret|Admin panel URL|Admin username:adminlogin|Admin password:secret"+Billing},
        ["pbx"]=new(){
            ["Overview"]="PBX name|Brand|Model|Serial number|Hardware version|Firmware version|Max extensions|Management URL|Username:adminlogin|Password:secret|SIP port|Voice VLAN|Location|LAN type|LAN MAC address|IP address|LAN subnet mask|LAN gateway|LAN preferred DNS|LAN alternative DNS|LAN IP address 2|LAN subnet mask 2|WAN type|WAN MAC address|WAN IP address|WAN subnet mask|WAN gateway|WAN preferred DNS|WAN alternative DNS|Snapshot time|Snapshot uptime|Extensions at snapshot|Notes:long"+W,
            ["Extensions"]="Extension number|Type|Caller ID name|Caller ID|Employee name|Department|Location|Extension password:secret|Notes:long",
            ["Phones"]="MAC address|Manufacturer|Model|IP address|Extension:@Extensions|Location|Connected switch|Switch port|Notes:long"+W,
            ["Telephone lines"]="Telephone number|Provider|Line type:Analog,SIP Trunk,PRI,Other|Reference number|Subscription cost|Renewal date:date|Notes:long",
            ["Maintenance"]=Inventory.Fields["Maintenance"]
        },
        ["printers"]=new(){
            ["Overview"]="Printer model|Connection:IP,USB|IP address|Admin Username:adminlogin|Admin Password:secret|Ink / Toner|Department|Employee name|Serial number|Location|Notes:long"+W,
            ["Maintenance"]=Inventory.Fields["Maintenance"]
        },
        ["firewalls"]=new(){
            ["Overview"]="Firewall name|Brand|Model|Serial number|Management IP|Management port|Firmware version|Location|Cabinet|Support expiry:date|Notes:long"+W,
            ["Accounts"]="Username|Password:secret|Role|Notes:long",
            ["Interfaces"]="Interface name|Role:WAN,LAN,DMZ,Other|IP address|Subnet mask|Internet line:internet|Notes:long",
            ["Licenses"]="License type|License key:secret|Expiry date:date|Renewal date:date|Notes:long",
            ["Maintenance"]=Inventory.Fields["Maintenance"]
        },
        ["routers"]=new(){
            ["Overview"]="Router name|Brand|Model|Serial number|Management IP"+Login+"|Operation mode:Bridge,Router|Network connection:Connected to Firewall,Standalone (Outside Network)|Internet line:internet|Firewall:firewalls|Firewall interface:fwport|LAN IP|WAN IP|Wi-Fi SSID|Wi-Fi password:secret|Location|Notes:long"+W,
            ["Maintenance"]=Inventory.Fields["Maintenance"]
        },
        ["vlans"]=new(){
            ["Overview"]="VLAN name|VLAN ID:count|Network address|Subnet mask|Gateway|DHCP:Enabled,Disabled|DHCP start IP|DHCP end IP|DNS servers|Firewall:firewalls|Switches:*switches|Purpose:long|Notes:long"
        },
        ["ups"]=new(){
            ["Overview"]="UPS name|Brand|Model|Serial number|Capacity|Unit:VA,kVA|Location|IP address"+Login+"|Battery count:count|Battery type|Last battery replacement:date|Next battery replacement:date|Outlet count:count|Notes:long"+W,
            ["Connected devices"]="Outlet number:count|Device:endpoint|Manual name|Notes:long",
            ["Maintenance"]=Inventory.Fields["Maintenance"]
        },
        ["pdus"]=new(){
            ["Overview"]="PDU name|Brand|Model|Serial number|Location|Type:Basic,Metered,Switched,Smart|Rated current (A)|Outlet count:count|IP address"+Login+"|Notes:long"+W,
            ["Outlets"]="Outlet number:count|Device:endpoint|Manual name|Notes:long",
            ["Maintenance"]=Inventory.Fields["Maintenance"]
        },
        ["racks"]=new(){
            ["Overview"]="Cabinet name|Cabinet number|Building|Location|Rack size (U):count|Brand|Model|Serial number|Notes:long"+W,
            ["Equipment"]="Start U:count|Height (U):count|Start hole:count|Hole count:count|Device:endpoint|Manual name|Notes:long",
            ["Maintenance"]=Inventory.Fields["Maintenance"]
        },
        ["switches"]=new(){
            ["Overview"]="Switch name|IP address|MAC address|Brand|Model|Serial number|Location|Building|Cabinet|Management:Managed,Unmanaged|Management VLAN|Firmware|Total ports:count|PoE support:Yes,No|PoE budget (W)|Username|Password:secret|Notes:long"+W,
            ["Ports"]="Port number:count|Port label|Status:Used,Available,Reserved,Disabled|Connected device:endpoint|Manual device|Remote port|VLAN|Mode:Access,Trunk,Hybrid|Speed|PoE:On,Off,Auto,Unsupported|Notes:long",
            ["Maintenance"]=Inventory.Fields["Maintenance"]
        },
        ["mail"]=new(){
            ["Overview"]="Email address|Department|Mobile access:Yes,No|Status:Active,Disabled|Display name|Provider|Mailbox type:Individual,Shared,Other|Subscription:plans|Username|Password:secret|Notes:long",
            ["Employees"]="Employee name|Department|Notes:long"
        },
        ["plans"]=new(){["Overview"]="Subscription name|Provider|Plan|Seats:count|Expiry date:date|Renewal date:date|Account manager|Contact details|Notes:long"},
        ["licenses"]=new(){
            ["Overview"]="Software name|Version|Purchase type:Annual,One-time|License key:secret|Seats:count|Vendor|Purchase date:date|Expiry date:date|Renewal date:date|Notes:long",
            ["Assignments"]="Employee or device|Department|Notes:long"
        },
        ["recorders"]=new(){
            ["Overview"]="Device name|Device number|Device type:NVR,DVR|Brand|Model|Firmware version|Serial number|Old IP address|IP address|MAC address|Location|Total channels:count|Recording days:count|Total HDD (TB):capacity|Connected switch|Switch port|Admin username|Admin password:secret|Camera username|Camera password:secret|Online key:secret|Stream key:secret|Notes:long"+W,
            ["Channels"]="Channel number:count|Connection:Channel,Plug & Play|Camera:cameras|Camera IP|Camera name|Location",
            ["Users & permissions"]="Username|Password:secret|Employee name|Department|User type:Administrator,Operator,User|Notes:long|Access:matrix|Live:grant|Playback:grant|Export:grant|PTZ:grant",
            ["HDD & storage"]="HDD quantity:count|Capacity per drive (TB):capacity",
            ["Maintenance"]=Inventory.Fields["Maintenance"]
        },
        ["cameras"]=new(){
            ["Overview"]="Camera name|IP address|Old IP address|MAC address|Username|Password:secret|Brand|Model|Firmware version|Serial number|Location|Connected switch|Switch port|Notes:long"+W,
            ["Maintenance"]=Inventory.Fields["Maintenance"]
        },
        ["internet"]=new(){["Overview"]="Service provider|Reference number|Building number|Contact details:long|Account manager|Manager mobile|Manager email|Notes:long"},
        ["vpn"]=new(){["Overview"]="Username|Password:secret|Pre-shared key:secret"},
        ["nas"]=new(){
            ["Overview"]="Device name|Manufacturer|Model|Serial number|IP address|MAC address|DSM version"+Login+"|Online account|Online password:secret|Online web URL|QuickConnect ID|Location|Total capacity (TB)|Notes:long"+W,
            ["Storage pools"]="Pool name|RAID type|Capacity (TB)|Notes:long",
            ["Disks"]="Disk name|Storage pool:@Storage pools|Type:HDD,SSD|Capacity (TB)|Model|Serial number|Notes:long"+W,
            ["Volumes"]="Volume name|Storage pool:@Storage pools|Capacity (TB)|Notes:long",
            ["Shared folders"]="Folder name|Volume:@Volumes|Path|Notes:long",
            ["Network ports"]="Port name|IP address|MAC address|Speed|Connected switch|Switch port|Notes:long"+W,
            ["Applications"]="Application name|Version|Description|Port|Access URL|Notes:long",
            ["Accounts"]="Account name|Application:@Applications"+Login+"|Permission|Notes:long",
            ["Backup tasks"]="Task name|Application:@Applications|Microsoft 365 tenant|Backup source|Services:services|Email accounts:long|Schedule:Daily,Weekly,Continuous,Manual,Custom|Days:days|Times:times|Backup destination|Storage pool:@Storage pools|Volume:@Volumes|Shared folder:@Shared folders|Full backup path|Retention policy|Status:Enabled,Disabled|Notes:long",
            ["Maintenance"]=Inventory.Fields["Maintenance"]
        },
        ["controllers"]=new(){["Overview"]="Controller name|Host server:server|Server application:application|Server account:account|Controller IP|Controller URL"+Login+"|Notes:long"+W,["Maintenance"]=Inventory.Fields["Maintenance"]},
        ["sites"]=new(){["Overview"]="Site name|Controller:controllers|Notes:long"},
        ["ssids"]=new(){["Overview"]="SSID|Site:sites|Wi-Fi password:secret|Access permission|Notes:long"},
        ["aps"]=new(){
            ["Overview"]="AP name|Management:Standalone,Controller|Site:sites|SSIDs:*ssids|Admin accounts:*credentials|IP address|MAC address|Brand|Model|Serial number|AP type:Indoor,Outdoor|Location|Connected switch|Switch port|Notes:long"+W,
            ["Local SSIDs"]="SSID|Wi-Fi password:secret|Access permission|Notes:long",
            ["Local accounts"]="Account name"+Login+"|Notes:long",
            ["Maintenance"]=Inventory.Fields["Maintenance"]
        },
        ["credentials"]=new(){["Overview"]="Credential name|Site:sites"+Login+"|Notes:long"},
        ["fingerprint"]=new(){["Overview"]="Device name|IP address|MAC address|Location|Name at UNIS|Device ID|Brand|Model|Serial number|Admin username|Admin password:secret|UNIS server:server|Server application:application|Connected switch|Switch port|Notes:long"+W,["Maintenance"]=Inventory.Fields["Maintenance"]}
    };
    public static IEnumerable<(string Key,string Type)> Specs(string kind,string section)=>Schema[kind][section].Split('|').Select(x=>(x.Split(':')[0],x.Split(':').ElementAtOrDefault(1)??""));
    public string Label {
        get {
            var name=Body.Get(Specs(Kind,"Overview").First().Key);
            if(name==""&&Kind is ("cameras" or "recorders"))name=Body.Get("IP address");
            if(Kind=="internet")name=string.Join(" · ",new[]{name,Body.Get("Reference number"),Body.Get("Building number")}.Where(x=>x!=""));
            return name==""?Titles[Kind]+" #"+Id:name;
        }
    }
    public static List<Asset> Read(MySqlConnection db){
        using var cmd=Cmd(db,"SELECT id,kind,version_no,body,archived FROM imgr_assets WHERE kind<>'ipplan' ORDER BY id");
        using var r=cmd.ExecuteReader();var a=new List<Asset>();
        while(r.Read())a.Add(new(r.GetInt32(0),r.GetString(1),r.GetInt32(2),Inventory.Load(r.GetString(3)),r.GetBoolean(4)));
        return a;
    }
    public static void Alerts(MySqlConnection db,List<Entry> items,List<Asset>? snapshot=null){
        foreach(var a in (snapshot??Read(db)).Where(x=>!x.Archived&&x.Kind!="pdus"))
        foreach(var (section,rows) in a.Body)
        foreach(var row in rows){
            if(a.Kind=="pbx"&&section=="Telephone lines"&&DateOnly.TryParseExact(row.Get("Renewal date"),"yyyy-MM-dd",out var lineDue))
                items.Add(new(-a.Id,a.Label+" · "+row.Get("Telephone number"),"Telephone renewal",lineDue,0,a.Kind));
            if(section=="Overview"&&CloudKinds.Contains(a.Kind)&&DateOnly.TryParseExact(row.Get("Expiry date"),"yyyy-MM-dd",out var cloudDue))
                items.Add(new(-a.Id,a.Label,Titles[a.Kind]+" expiry",cloudDue,0,a.Kind));
            if(section=="Overview"&&(a.Kind=="plans"||a.Kind=="licenses"&&row.Get("Purchase type")!="One-time")){
                var category=a.Kind=="plans"?"Email":"Software";
                var renewal=row.Get("Renewal date");
                if(DateOnly.TryParseExact(renewal,"yyyy-MM-dd",out var renew))
                    items.Add(new(-a.Id,a.Label,category+" renewal",renew,0,a.Kind));
                if(row.Get("Expiry date")!=renewal&&DateOnly.TryParseExact(row.Get("Expiry date"),"yyyy-MM-dd",out var expiry))
                    items.Add(new(-a.Id,a.Label,category+" expiry",expiry,0,a.Kind));
            }
            if(a.Kind=="ups"&&section=="Overview"&&DateOnly.TryParseExact(row.Get("Next battery replacement"),"yyyy-MM-dd",out var battery))
                items.Add(new(-a.Id,a.Label,"Battery replacement",battery,0,a.Kind));
            if(a.Kind=="firewalls"){
                if(section=="Overview"&&DateOnly.TryParseExact(row.Get("Support expiry"),"yyyy-MM-dd",out var support))
                    items.Add(new(-a.Id,a.Label,"Support expiry",support,0,a.Kind));
                if(section=="Licenses"){
                    var title=a.Label+" · "+row.Get("License type");
                    if(DateOnly.TryParseExact(row.Get("Renewal date"),"yyyy-MM-dd",out var renew))
                        items.Add(new(-a.Id,title,"Firewall renewal",renew,0,a.Kind));
                    if(row.Get("Expiry date")!=row.Get("Renewal date")&&DateOnly.TryParseExact(row.Get("Expiry date"),"yyyy-MM-dd",out var end))
                        items.Add(new(-a.Id,title,"Firewall expiry",end,0,a.Kind));
                }
            }
            if(row.Get("Under warranty")!="yes"||!DateOnly.TryParseExact(row.Get("Warranty expiry"),"yyyy-MM-dd",out var due))continue;
            var extra=section=="Overview"?"":" · "+section+" "+row.Get(Specs(a.Kind,section).First().Key);
            items.Add(new(-a.Id,a.Label+extra,"Warranty expiry",due,0,a.Kind));
        }
        items.Sort((x,y)=>x.Due.CompareTo(y.Due));
    }
}
