using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using static Store;

[Authorize(Roles="Admin"),Route("assets/cameras/details")]
public class CameraDetailsController(Store store):Controller {
    [JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
    public record Device(string Ip,string Model,string Serial,string Mac,string Firmware);
    public record Batch(Device[] Devices,string[]? Selected);
    static string Mac(string v)=>v.Trim().Replace("-","").Replace(":","").Replace(".","").ToUpperInvariant();
    static bool Same(string a,string b)=>string.Equals(a.Trim(),b.Trim(),StringComparison.OrdinalIgnoreCase);
    [HttpPost,RequestSizeLimit(2097152)]
    public IActionResult Apply([FromBody]Batch? batch){
        if(!ModelState.IsValid||batch?.Devices is not {Length:>0 and <=1000} rows)return BadRequest();
        for(int i=0;i<rows.Length;i++){
            if(rows[i] is not {Ip:not null,Mac:not null} device)return BadRequest();
            rows[i]=device with {Ip=Inventory.CleanAddress(device.Ip),Mac=Inventory.CleanAddress(device.Mac)};
        }
        HashSet<string> ips=[],macs=[],serials=new(StringComparer.OrdinalIgnoreCase);
        foreach(var r in rows){
            if(r==null||new[]{r.Ip,r.Model,r.Mac,r.Serial,r.Firmware}.Any(v=>string.IsNullOrWhiteSpace(v)||v.Length>180||v!=v.Trim()||v.Any(char.IsControl))
               ||!System.Net.IPAddress.TryParse(r.Ip,out var addr)||addr.AddressFamily!=System.Net.Sockets.AddressFamily.InterNetwork||addr.ToString()!=r.Ip
               ||!Regex.IsMatch(r.Model,@"^i?DS-2(CD|DE)",RegexOptions.IgnoreCase)
               ||!Regex.IsMatch(r.Mac,"^([0-9A-F]{2}:){5}[0-9A-F]{2}$")
               ||!ips.Add(r.Ip)||!macs.Add(Mac(r.Mac))||!serials.Add(r.Serial))return BadRequest();
        }
        using var db=store.Open();using var gate=new RecordGate(db);
        var all=Asset.Read(db);
        var inventory=all.Where(x=>x.Kind=="cameras").ToList();
        var recorders=all.Where(x=>x.Kind=="recorders").ToList();
        var preview=new List<object>();
        var planned=new Dictionary<string,Asset>();
        foreach(var r in rows){
            var matches=inventory.Where(x=>Same(x.Body.Get("IP address"),r.Ip)).ToList();
            var a=matches.Count==1?matches[0]:null;
            var status=matches.Count switch{0=>"Missing",>1=>"Duplicate IP",_=>""};
            string ticket="",basis="";int links=0;
            List<string> fields=[];
            if(a!=null){
                var v=a.Body;
                var mac=Mac(v.Get("MAC address"));var sn=v.Get("Serial number").Trim();
                links=recorders.Sum(n=>n.Body.Rows("Channels").Count(c=>c.Get("Camera")==a.Id.ToString()));
                basis=mac!=""||sn!=""?"IP + hardware ID":"IP only";
                if(a.Archived)status="Archived";
                else if(mac!=""&&mac!=Mac(r.Mac)||sn!=""&&!Same(sn,r.Serial))status="Hardware ID conflict";
                else if(inventory.Any(o=>o.Id!=a.Id&&(Mac(o.Body.Get("MAC address"))==Mac(r.Mac)||Same(o.Body.Get("Serial number"),r.Serial))))status="Hardware ID used elsewhere";
                else if(recorders.Any(o=>Same(o.Body.Get("IP address"),r.Ip)||Mac(o.Body.Get("MAC address"))==Mac(r.Mac)||Same(o.Body.Get("Serial number"),r.Serial)))status="Recorder conflict";
                else if(v.Get("Model").Trim()!=""&&!Same(v.Get("Model"),r.Model)||v.Get("Brand").Trim()!=""&&!Same(v.Get("Brand"),"Hikvision"))status="Model or brand conflict";
                else{
                    foreach(var (key,value) in new[]{("MAC address",r.Mac),("Brand","Hikvision"),("Model",r.Model),("Serial number",r.Serial),("Firmware version",r.Firmware)}){
                        if(!string.IsNullOrWhiteSpace(v.Get(key)))continue;
                        v["Overview"].Single().Values[key]=value;
                        fields.Add(key);
                    }
                    if(fields.Count==0)status="Already complete";
                    else{ticket=$"{a.Id}-{a.Version}";planned.Add(ticket,a);}
                }
            }
            preview.Add(new{ticket,status,basis,links,fields});
        }
        if(batch.Selected==null)return Json(new{preview});
        var targets=batch.Selected.ToHashSet();
        if(targets.Count==0||targets.Count!=batch.Selected.Length||targets.Any(t=>t==null||!planned.ContainsKey(t)))return Conflict();
        using var tx=db.BeginTransaction();
        MySqlConnector.MySqlCommand Q(string sql,params object[] args){
            var c=Cmd(db,sql,args);c.Transaction=tx;return c;
        }
        foreach(var t in targets){
            var a=planned[t];var json=JsonSerializer.Serialize(a.Body);
            var actor=User.Identity!.Name!;
            using var update=Q("UPDATE imgr_assets SET body=@p0,modified_by=@p1,version_no=version_no+1,modified_at=UTC_TIMESTAMP() WHERE kind='cameras' AND id=@p2 AND version_no=@p3 AND archived=0",json,actor,a.Id,a.Version);
            if(update.ExecuteNonQuery()!=1)return Conflict();
            using var read=Q("SELECT body FROM imgr_assets WHERE id=@p0 AND version_no=@p1",a.Id,a.Version+1);
            if(read.ExecuteScalar() is not string saved||!JsonNode.DeepEquals(JsonNode.Parse(json),JsonNode.Parse(saved)))return Conflict();
            using var audit=Q("INSERT INTO imgr_events(actor,action_name,subject_id) VALUES(@p0,'Filled camera details',@p1)",actor,a.Id);
            if(audit.ExecuteNonQuery()!=1)return Conflict();
        }
        tx.Commit();
        return Json(new{saved=true,count=targets.Count});
    }
}
