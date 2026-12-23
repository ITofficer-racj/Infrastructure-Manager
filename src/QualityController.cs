using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using System.Text.RegularExpressions;

public record Finding(string Category,string Check,string Type,string Name,string Detail,string Url);
public record QualityPage(List<Finding> All,List<Finding> Results,string Category,string Check,string Type,string Q,int Number);

[Authorize(Roles="Admin,Report")]
public class QualityController(Store store):Controller {
    static bool Missing(string s)=>s.Trim().ToUpperInvariant() is "" or "-" or "—" or "N/A" or "NA" or "UNKNOWN" or "NONE" or "NULL" or "NOT AVAILABLE";
    public static List<Finding> Inspect(List<Server> servers,List<Asset> assets){
        var findings=new List<Finding>();
        var ids=new List<(string Key,Finding Row)>();
        servers=servers.Where(x=>!x.Archived).ToList();
        assets=assets.Where(x=>!x.Archived&&Asset.Schema.ContainsKey(x.Kind)&&x.Kind!="pdus").ToList();
        var cameras=assets.Where(a=>a.Kind=="recorders").SelectMany(a=>a.Body.Rows("Channels")).Select(ch=>ch.Get("Camera")).ToHashSet();
        void Identity(string field,string value,string type,string name,string url){
            if(Missing(value)){findings.Add(new("Missing","Missing "+field,type,name,"",url));return;}
            string normalized=value.Trim().ToUpperInvariant();
            if(field=="MAC address"){
                normalized=Regex.Replace(normalized,"[-:. ]","");
                if(!Regex.IsMatch(normalized,"^[A-F0-9]{12}$")||normalized is "000000000000" or "FFFFFFFFFFFF"){
                    findings.Add(new("Review","Invalid MAC address",type,name,"Check format",url));return;
                }
            }
            ids.Add((field+"|"+normalized,new("Duplicates","Repeated "+field,type,name,value,url)));
        }
        void Warranty(Inventory data,string type,string name,string path){
            foreach(var (section,rows) in data){
                int i=0;
                foreach(var row in rows){
                    i++;
                    if(row.Get("Under warranty")=="yes"&&Missing(row.Get("Warranty expiry")))
                        findings.Add(new("Missing","Missing warranty expiry",type,name,section+(rows.Count>1?" · row "+i:""),path+"#"+Uri.EscapeDataString(section)));
                }
            }
        }
        foreach(var a in assets){
            var d=a.Body;var k=a.Kind;var path=$"/assets/{k}/{a.Id}";
            var type=Asset.Titles[k];
            var name=a.Label;
            void Flag(string group,string reason,string detail="")=>findings.Add(new(group,reason,type,name,detail,path));
            if(k is "vpn" or "credentials" or "ssids")continue;
            Warranty(d,type,name,path);
            foreach(var field in new[]{"Serial number","MAC address"})
                if(Asset.Specs(k,"Overview").Any(x=>x.Key==field))Identity(field,d.Get(field),type,name,path);
            if(k=="cameras"&&!cameras.Contains(a.Id.ToString()))Flag("Links","Camera without NVR",d.Get("IP address"));
            if(k=="computers"&&d.Get("Status")=="Active"&&Missing(d.Get("Employee name")))Flag("Links","Computer without employee",d.Get("Department"));
            if((k=="licenses"&&d.Get("Purchase type")=="Annual"||k=="plans")&&Missing(d.Get("Expiry date")))Flag("Missing","Missing subscription expiry");
            if(k=="mail"&&!Missing(d.Get("Email address")))Identity("email address",d.Get("Email address"),type,name,path);
            if(k=="pbx"){
                int i=0;
                foreach(var phone in d.Rows("Phones"))Identity("MAC address",phone.Get("MAC address"),"IP phones",name+" · phone "+(++i),path+"#Phones");
            }
        }
        foreach(var s in servers){
            var path="/servers/"+s.Id;
            Warranty(s.Data,"Servers",s.Label,path);
            var hw=s.Data.Rows("Hardware").FirstOrDefault();
            if(s.Data.Get("Type")=="Physical"&&Missing(hw?.Get("Service tag")??"")||!Missing(hw?.Get("Serial number")??""))
                Identity("Serial number",hw?.Get("Serial number")??"","Servers",s.Label,path+"#Hardware");
            foreach(var nic in s.Data.Rows("Network"))Identity("MAC address",nic.Get("MAC address"),"Servers",s.Label+" · "+nic.Get("Port or adapter"),path+"#Network");
        }
        foreach(var group in ids.GroupBy(x=>x.Key).Where(g=>g.Count()>1))findings.AddRange(group.Select(x=>x.Row));
        var (devices,invalid)=IpController.Collect(servers,assets);
        foreach(var (ip,owners) in devices.Where(x=>x.Value.Count>1))
            foreach(var owner in owners)findings.Add(new("Duplicates","Repeated IP address",owner.Type,owner.Name,$"{ip>>24}.{ip>>16&255}.{ip>>8&255}.{ip&255}",owner.Url));
        foreach(var owner in invalid.Distinct())findings.Add(new("Review","Invalid IP address",owner.Type,owner.Name,owner.Field,owner.Url));
        return findings.OrderBy(x=>x.Check).ThenBy(x=>x.Detail).ThenBy(x=>x.Name).ToList();
    }
    [HttpGet("/quality")]
    public IActionResult Index(string category="",string check="",string type="",string q="",int number=1){
        using var db=store.Open();
        var all=Inspect(Inventory.Read(db),Asset.Read(db));
        q=(q??"").Trim();
        var results=all.Where(x=>(string.IsNullOrEmpty(category)||category==x.Category)&&(string.IsNullOrEmpty(check)||check==x.Check)&&(string.IsNullOrEmpty(type)||type==x.Type)
          &&string.Join(" ",x.Name,x.Type,x.Detail,x.Check).Contains(q,StringComparison.OrdinalIgnoreCase)).ToList();
        return View("~/Views/Home/Quality.cshtml",new QualityPage(all,results,category,check,type,q,Math.Clamp(number,1,Math.Max(1,(results.Count+49)/50))));
    }
}
