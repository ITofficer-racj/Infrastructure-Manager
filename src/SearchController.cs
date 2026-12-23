using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using static Store;

[Authorize(Roles="Admin,Report")]
public class SearchController(Store store):Controller {
    // Only explicitly approved, schema-defined values are eligible for either matching or display.
    static readonly HashSet<string> Fields=new((
        "Document title|Tags|Computer name|Department name|Server name|IP address|Old IP address|Management IP|Controller IP|Server IP|Camera IP|iDRAC IP|LAN IP address 2|WAN IP address|Network address|"+
        "MAC address|LAN MAC address|WAN MAC address|Serial number|Service tag|Device name|Device number|Device ID|Name at UNIS|"+
        "Employee name|Employee|Department|Display name|Email address|Extension number|Caller ID name|"+
        "Brand|Manufacturer|Model|Printer model|Location|Building|Building number|Cabinet name|Cabinet number|"+
        "Software name|Application name|Name|Product|Vendor|Instance name|Database name|Site name|Hostname|Application pool|Operating system|"+
        "PBX name|Firewall name|Router name|VLAN name|VLAN ID|UPS name|Switch name|Controller name|AP name|SSID|Camera name|"+
        "Service provider|Reference number|Account manager|Provider|Plan|Subscription name|Account label|Service name|Hosting name|Domain name|DNS zone|Certificate name|Website name|Subdomain|"+
        "Credential name|Manual name|Disk name|Interface name|Port name|Replica VM name").Split('|'));
    static string Mac(string v)=>v.Replace(":","").Replace("-","").Replace(".","").Replace(" ","");
    static string Short(string v)=>v.Length>120?v[..117]+"…":v;
    record Hit(string Group,string Title,string Detail,string Link,int Rank);

    [HttpPost("/global-search"),RequestSizeLimit(4096)]
    public IActionResult Find([FromForm]string? term){
        var q=term?.Trim()??"";
        if(q.Length is <2 or >100)return BadRequest();
        var compact=Mac(q);
        var mac=compact.Length>=4&&compact.All(Uri.IsHexDigit);
        var hits=new List<Hit>();
        int Rank(string field,string value){
            if(mac&&field.Contains("MAC address")){value=Mac(value);return Score(value,compact);}
            return Score(value,q);
        }
        static int Score(string value,string term)=>value.Equals(term,StringComparison.OrdinalIgnoreCase)?0:
            value.StartsWith(term,StringComparison.OrdinalIgnoreCase)?1:value.Contains(term,StringComparison.OrdinalIgnoreCase)?2:3;
        void Match(Inventory body,string? kind,int id){
            string group=kind==null?"Servers":Asset.Titles[kind];
            string link=kind==null?"/servers/"+id:$"/assets/{kind}/{id}";
            string title="",sub="",detail="";
            int best=3;
            foreach(var (section,rows) in body){
                if(kind==null?!Inventory.Fields.ContainsKey(section):!Asset.Schema[kind].ContainsKey(section))continue;
                var specs=(kind==null?Inventory.Definitions(section):Asset.Specs(kind,section)).ToArray();
                foreach(var row in rows){
                    foreach(var (field,type) in specs){
                        if(type!=""&&!(type=="count"&&field=="VLAN ID"))continue;
                        if(!Fields.Contains(field)&&!(kind=="vpn"&&field=="Username"&&User.IsInRole("Admin")))continue;
                        string v=row.Get(field).Trim();
                        if(v.Length==0)continue;
                        if(section=="Overview"&&title=="")title=Short(v);
                        int rank=Rank(field,v);
                        if(rank>=best)continue;
                        best=rank;sub=section;
                        detail=(section=="Overview"?"":section+" · ")+field+" · "+Short(v);
                    }
                }
            }
            if(best<3)hits.Add(new(group,title==""?group+" #"+id:title,detail,link+"#"+Uri.EscapeDataString(sub),best));
        }
        using var db=store.Open();
        using(var cmd=Cmd(db,"SELECT id,kind,body FROM imgr_assets WHERE archived=0 AND kind NOT IN ('pdus','ipplan') UNION ALL SELECT id,NULL,body FROM imgr_servers WHERE archived=0")){
            using var reader=cmd.ExecuteReader();
            while(reader.Read()){
                HttpContext.RequestAborted.ThrowIfCancellationRequested();
                string? kind=reader.IsDBNull(1)?null:reader.GetString(1);
                if(kind=="docs"&&!User.IsInRole("Admin"))continue;
                if(kind!=null&&!Asset.Schema.ContainsKey(kind))continue;
                Match(Inventory.Load(reader.GetString(2)),kind,reader.GetInt32(0));
            }
        }
        using(var cmd=Cmd(db,"SELECT id,title,category,due FROM imgr_renewals WHERE archived=0")){
            using var r=cmd.ExecuteReader();
            while(r.Read()){
                int rank=Math.Min(Score(r.GetString(1),q),Score(r.GetString(2),q));
                if(rank<3)hits.Add(new("Renewals",Short(r.GetString(1)),r.GetString(2)+" · "+r.GetDateTime(3).ToString("yyyy-MM-dd"),"/#reminder-"+r.GetInt32(0),rank));
            }
        }
        return Json(hits.OrderBy(x=>x.Rank).ThenBy(x=>x.Group).ThenBy(x=>x.Title).Select(x=>new{x.Group,x.Title,x.Detail,x.Link}));
    }
}
