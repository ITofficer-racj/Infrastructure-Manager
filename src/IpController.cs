using System.Net;
using System.Text.Json;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using MySqlConnector;
using static Store;

[Authorize(Roles="Admin,Report")]
public class IpController(Store store):Controller {
    internal record Endpoint(string Name,string Type,string Mac,string Location,string Url,string Field,string Owner);
    record Net(string Key,string Name,string Cidr,long Start,long End);
    record Rule(string Key,string Kind,string Reason,long Start,long End);
    static bool Parse(string? text,out long n){
        n=0;
        if(!IPAddress.TryParse(text,out var ip)||ip.AddressFamily!=System.Net.Sockets.AddressFamily.InterNetwork||ip.ToString()!=text)return false;
        foreach(var b in ip.GetAddressBytes())n=n*256+b;
        return true;
    }
    static Net? Network(Item row){
        string cidr=row.Get("cidr");var p=cidr.Split('/');
        if(p.Length!=2||!Parse(p[0],out long start)||!int.TryParse(p[1],out int bits)||bits<16||bits>30||bits.ToString()!=p[1])return null;
        long size=1L<<(32-bits);
        return start%size==0?new(row.Key,row.Get("name"),cidr,start+1,start+size-2):null;
    }
    static Rule Range(Item r){
        Parse(r.Get("start"),out long start);Parse(r.Get("end"),out long end);
        return new(r.Key,r.Get("kind"),r.Get("reason"),start,end);
    }
    static (int id,int version,Inventory plan) Load(MySqlConnection db){
        using var cmd=Cmd(db,"SELECT id,version_no,body FROM imgr_assets WHERE kind='ipplan'");
        using var reader=cmd.ExecuteReader();
        if(reader.Read())return (reader.GetInt32(0),reader.GetInt32(1),Inventory.Load(reader.GetString(2)));
        return (0,0,new(){["networks"]=[],["rules"]=[]});
    }
    internal static (Dictionary<long,List<Endpoint>>,List<Endpoint>) Collect(List<Server> servers,List<Asset> assets){
        var devices=new Dictionary<long,List<Endpoint>>();
        var invalid=new List<Endpoint>();
        void Add(string raw,Endpoint entry){
            foreach(string ip in raw.Split([',',';',' ','\r','\n','\t','،'],StringSplitOptions.RemoveEmptyEntries|StringSplitOptions.TrimEntries)){
                if(!Parse(ip,out long n)){invalid.Add(entry);continue;}
                if(!devices.TryGetValue(n,out var list))devices[n]=list=[];
                int pos=list.FindIndex(x=>x.Owner==entry.Owner);
                if(pos<0)list.Add(entry);
                else if(list[pos].Mac==""&&entry.Mac!="")list[pos]=entry;
            }
        }
        foreach(var server in servers.Where(x=>!x.Archived)){
            var d=server.Data;var path="/servers/"+server.Id;
            foreach(string section in new[]{"Overview","Network","Hardware"})
            foreach(var row in d.Rows(section)){
                string field=section=="Hardware"?"iDRAC IP":"IP address";
                Add(row.Get(field),new(server.Label,"Servers",row.Get("MAC address"),d.Get("Location"),path+"#"+section,field,path));
            }
        }
        var sections=new Dictionary<string,string[]>{
            ["Overview"]=["IP address","Management IP","Controller IP","Server IP","LAN IP address 2","WAN IP address"],
            ["Network ports"]=["IP address"],["Interfaces"]=["IP address"],["Phones"]=["IP address"],["Channels"]=["Camera IP"]
        };
        foreach(var a in assets.Where(x=>!x.Archived&&x.Kind!="pdus"&&Asset.Schema.ContainsKey(x.Kind))){
            var d=a.Body;var path=$"/assets/{a.Kind}/{a.Id}";
            if(a.Kind=="printers"&&d.Get("Connection")=="USB")continue;
            foreach(var (section,fields) in sections){
                if(!Asset.Schema[a.Kind].ContainsKey(section))continue;
                foreach(var row in d.Rows(section))
                foreach(var field in fields){
                    if(string.IsNullOrWhiteSpace(row.Get(field)))continue;
                    if(section=="Channels"&&(row.Get("Camera")!=""||row.Get("Connection")=="Plug & Play"))continue;
                    var owner=path;var name=a.Label;var type=Asset.Titles[a.Kind];
                    if(a.Kind=="controllers"&&d.Get("Host server")!="")owner="/servers/"+d.Get("Host server");
                    if(section=="Phones"){
                        owner+="/"+row.Key;type="IP phones";
                        var extension=d.Rows("Extensions").FirstOrDefault(x=>x.Key==row.Get("Extension"));
                        name=string.Join(" · ",new[]{row.Get("Model"),extension?.Get("Extension number"),extension?.Get("Employee name")}.Where(x=>!string.IsNullOrWhiteSpace(x)));
                        if(name=="")name=a.Label;
                    }
                    if(section=="Channels"){type="Unlinked channels";owner+="/"+row.Key;name+=" · Channel "+row.Get("Channel number");}
                    var mac=a.Kind=="pbx"&&section=="Overview"?row.Get(field=="WAN IP address"?"WAN MAC address":"LAN MAC address"):row.Get("MAC address");
                    Add(row.Get(field),new(name,type,mac,row.Get("Location")!=""?row.Get("Location"):d.Get("Location"),path+"#"+Uri.EscapeDataString(section),field,owner));
                }
            }
        }
        return (devices,invalid);
    }
    internal static List<IpCount> Counts(MySqlConnection db,List<Server> servers,List<Asset> assets){
        var (_,_,plan)=Load(db);
        var (devices,_)=Collect(servers,assets);
        var rules=plan["rules"].Select(Range).OrderBy(r=>r.Start).ToList();
        var rows=new List<IpCount>();
        foreach(var net in plan["networks"].Select(Network).OfType<Net>()){
            int used=0,duplicates=0,unrecorded=0,index=0;
            for(long ip=net.Start;ip<=net.End;ip++){
                while(index<rules.Count&&rules[index].End<ip)index++;
                if(devices.TryGetValue(ip,out var owners)){used++;if(owners.Count>1)duplicates++;}
                else if(index==rules.Count||rules[index].Start>ip)unrecorded++;
            }
            rows.Add(new(net.Name,net.Cidr,used,duplicates,unrecorded));
        }
        return rows;
    }
    [HttpGet("/ips")]
    public IActionResult Index(){
        using var db=store.Open();
        var (_,version,plan)=Load(db);
        var (devices,invalid)=Collect(Inventory.Read(db),Asset.Read(db));
        ViewBag.Map=JsonSerializer.Serialize(new{version,networks=plan["networks"].Select(Network),rules=plan["rules"].Select(Range),devices,invalid,admin=User.IsInRole("Admin")});
        return View("~/Views/Home/Ips.cshtml");
    }
    [HttpPost("/ips"),Authorize(Roles="Admin")]
    public IActionResult Change(int? version,string? actionName,string? key,string? name,string? cidr,string? kind,string? start,string? end,string? reason){
        IActionResult Return(string note){TempData["note"]=note;return Redirect("/ips");}
        using var db=store.Open();using var gate=new RecordGate(db);
        var (id,current,plan)=Load(db);
        if(version!=current||!ModelState.IsValid)return Return("Settings changed. Review the latest map and try again.");
        var nets=plan["networks"].Select(x=>Network(x)!).ToList();
        var rules=plan["rules"].Select(Range).ToList();
        var row=new Item{Key=Guid.NewGuid().ToString("N")};
        string audit;
        switch(actionName){
            case "network":
                name=name?.Trim();if(string.IsNullOrEmpty(name)||name.Length>60)return Return("Enter a network name up to 60 characters.");
                row.Values["name"]=name;row.Values["cidr"]=cidr?.Trim()??"";
                var net=Network(row);
                if(net==null)return Return("Use a network base address and prefix /16 to /30.");
                if(nets.Any(n=>n.Start<=net.End&&n.End>=net.Start))return Return("This network overlaps an existing network.");
                plan["networks"].Add(row);audit="Added subnet "+net.Cidr;break;
            case "removeNetwork":
                var found=nets.Find(n=>n.Key==key);
                if(found==null||rules.Any(r=>r.Start>=found.Start&&r.End<=found.End))return Return("Remove the network rules first.");
                plan["networks"].RemoveAll(x=>x.Key==key);audit="Removed subnet "+found.Cidr;break;
            case "rule":
                start=start?.Trim();end=string.IsNullOrWhiteSpace(end)?start:end.Trim();reason=reason?.Trim()??"";
                if(kind is not ("Reserved" or "DHCP" or "Excluded")||!Parse(start,out var left)||!Parse(end,out var right)||left>right||!nets.Any(n=>left>=n.Start&&right<=n.End))return Return("Enter a valid usable address or ordered range inside one network.");
                if(reason.Length>140||kind=="Reserved"&&reason=="")return Return("Enter a reservation reason. Maximum 140 characters.");
                if(rules.Any(r=>left<=r.End&&right>=r.Start&&(r.Kind==kind||r.Kind!="DHCP"&&kind!="DHCP")))return Return("This range overlaps another rule. Check existing rules.");
                row.Values=new(){{"start",start!},{"end",end!},{"kind",kind},{"reason",reason}};
                plan["rules"].Add(row);audit="Added "+kind+" "+start;break;
            case "removeRule":
                var rule=plan["rules"].Find(x=>x.Key==key);
                if(rule==null)return Return("Rule no longer exists.");
                plan["rules"].Remove(rule);audit="Removed "+rule.Get("kind")+" "+rule.Get("start");break;
            default:return BadRequest();
        }
        using var save=new VerifiedSave(db,User.Identity!.Name!);
        if(save.Record(ref id,current,JsonSerializer.Serialize(plan),"ipplan",audit)==null)return Return("Not saved. Refresh and retry.");
        return Return("✓ Saved · "+audit);
    }
}
