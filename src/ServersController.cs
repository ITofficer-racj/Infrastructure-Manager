using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Mvc;
using System.Text.Json;
using MySqlConnector;
using static Store;

[Authorize,Route("servers")]
public class ServersController(Store store,IDataProtectionProvider provider):Controller {
    string Me=>User.Identity!.Name!;
    bool Admin=>User.IsInRole("Admin");
    IDataProtector Seal(string key,string field)=>provider.CreateProtector("IMGR.Server.v1",key,field);
    void Log(MySqlConnection db,string action,int id)=>Cmd(db,"INSERT INTO imgr_events(actor,action_name,subject_id) VALUES (@p0,@p1,@p2)",Me,action,id).ExecuteNonQuery();
    [HttpGet(""),HttpGet("{id:int}")]
    public IActionResult Index(int id=0){
        if(id<0&&!Admin)return Forbid();
        using var db=store.Open();
        var all=Inventory.Read(db);
        if(!Admin)all.RemoveAll(s=>s.Archived);
        var current=all.Find(s=>s.Id==id);
        if(id>0&&current==null)return NotFound();
        var files=new List<object>();
        if(current!=null){
            foreach(var (section,rows) in current.Data)
            foreach(var row in rows)
            foreach(var (field,kind) in Inventory.Definitions(section)){
                if(kind=="secret"&&row.Values.Remove(field)&&Admin)row.Values[field]="stored";
            }
            if(Admin){
                using var reader=Cmd(db,"SELECT id,row_id,file_name FROM imgr_server_files WHERE server_id=@p0",id).ExecuteReader();
                while(reader.Read())files.Add(new{id=reader.GetInt32(0),row=reader.GetString(1),name=reader.GetString(2)});
            }
        }
        ViewBag.State=JsonSerializer.Serialize(new{id,admin=Admin,fields=Inventory.Fields,single=Inventory.Single,files,
            version=current?.Version??0,body=current?.Data??new Inventory(),
            servers=all.Select(s=>new{s.Id,s.Label,s.Archived,type=s.Data.Get("Type"),host=s.Data.Get("Host"),
                ip=s.Data.Get("IP address"),os=s.Data.Get("Operating system"),roles=s.Data.Get("Roles"),location=s.Data.Get("Location"),
                replica=s.Data.Rows("Replication").SelectMany(i=>new[]{i.Get("Replica host"),i.Get("Extended host")}),
                licenses=s.Data.Rows("Licenses").Select(i=>new{i.Key,name=i.Get("Product")}),databases=s.Data.Rows("Databases").Select(i=>new{i.Key,name=i.Get("Database name")})})});
        return View("~/Views/Servers/Index.cshtml");
    }
    [Authorize(Roles="Admin"),HttpPost("save"),RequestSizeLimit(2000000)]
    public IActionResult Save(int id,int version,string payload){
        if(!ModelState.IsValid||string.IsNullOrEmpty(payload)||id<0)return BadRequest("Invalid input.");
        Inventory data;
        try{data=Inventory.Load(payload);}catch(JsonException){return BadRequest("Invalid data.");}
        if(data==null||!data.TryGetValue("Overview",out var overview)||overview?.Count!=1)return BadRequest("Overview required.");
        using var db=store.Open();using var gate=new RecordGate(db);
        var all=Inventory.Read(db);
        var old=all.Find(s=>s.Id==id);
        if(id!=0&&(old==null||old.Archived||old.Version!=version))return Conflict("Another session changed this server. Reload before saving.");
        var seen=new HashSet<string>();
        foreach(var (section,rows) in data){
            if(!Inventory.Fields.ContainsKey(section)||rows==null||Inventory.Single.Contains(section)&&rows.Count>1)return BadRequest("Unknown section.");
            var specs=Inventory.Definitions(section).ToDictionary(x=>x.Name,x=>x.Kind);
            foreach(var row in rows){
                if(row?.Values==null||!Guid.TryParseExact(row.Key,"N",out _)||!seen.Add(row.Key))return BadRequest("Invalid row.");
                foreach(var (field,value) in row.Values.ToArray()){
                    if(!specs.TryGetValue(field,out var kind)||value==null||value.Length>12000)return BadRequest("Invalid field.");
                    if(kind=="secret"){
                        if(value=="keep"){
                            var prior=old?.Data.Rows(section).FirstOrDefault(x=>x.Key==row.Key)?.Get(field);
                            if(string.IsNullOrEmpty(prior))return Conflict("Saved value unavailable.");
                            row.Values[field]=prior;
                        }else if(value.StartsWith("new:")&&value.Length>4)row.Values[field]=Seal(row.Key,field).Protect(value[4..]);
                        else row.Values.Remove(field);
                    }
                    if(kind=="date"&&value!=""&&!DateOnly.TryParseExact(value,"yyyy-MM-dd",out _))return BadRequest("Check the dates.");
                    if(kind=="host"&&value!=""&&!all.Any(s=>s.Id.ToString()==value&&s.Id!=id&&s.Data.Get("Type")=="Physical"))return BadRequest("Choose a physical host.");
                }
            }
        }
        if(data.Get("Type")!="VM"&&(data.Get("Host")!=""||data.Rows("Replication").Any()))return BadRequest("Host and replication apply to VMs only.");
        if(old!=null&&data.Get("Type")!="Physical"&&all.Any(s=>s.Data.Get("Host")==id.ToString()||s.Data.Rows("Replication").Any(r=>r.Get("Replica host")==id.ToString()||r.Get("Extended host")==id.ToString())))return BadRequest("Reassign linked VMs first.");
        foreach(var (section,rows) in data)
        foreach(var row in rows)
        foreach(var (field,kind) in Inventory.Definitions(section)){
            var v=row.Get(field);if(v=="")continue;
            string[] targets=kind switch{"target"=>["Applications","SQL instances","Databases","IIS sites"],"app"=>["Applications","IIS sites"],"IIS sites" or "SQL instances"=>[kind],_=>[]};
            if(targets.Length>0&&!targets.Any(k=>data.Rows(k).Any(r=>r.Key==v)))return BadRequest("Check linked accounts and applications.");
            if(kind=="license"&&!all.Any(s=>s.Id!=id&&s.Data.Rows("Licenses").Any(r=>r.Key==v)))return BadRequest("Choose a saved license.");
            if(kind=="database"&&!data.Rows("Databases").Any(r=>r.Key==v)&&!all.Any(s=>s.Id!=id&&s.Data.Rows("Databases").Any(r=>r.Key==v)))return BadRequest("Choose a saved database.");
        }
        if(old!=null){
            var lost=old.Data.Values.SelectMany(x=>x).Select(x=>x.Key).Where(k=>!seen.Contains(k)).ToHashSet();
            if(lost.Count>0&&Asset.Read(db).Any(a=>lost.Contains(a.Body.Get("Server application"))||lost.Contains(a.Body.Get("Server account"))))return BadRequest("Unlink the wireless controller or fingerprint device before removing a linked server row.");
            if(lost.Count>0){
                if(all.Any(s=>s.Id!=id&&s.Data.Rows("Database links").Any(r=>lost.Contains(r.Get("Database")))))return BadRequest("Another server references this database.");
                if(all.Any(s=>s.Id!=id&&s.Data.Rows("Shared licenses").Any(r=>lost.Contains(r.Get("License")))))return BadRequest("Another server references this license.");
                using var reader=Cmd(db,"SELECT row_id FROM imgr_server_files WHERE server_id=@p0",id).ExecuteReader();
                while(reader.Read())if(lost.Contains(reader.GetString(0)))return BadRequest("Keep rows with files attached.");
            }
        }
        var json=JsonSerializer.Serialize(data);
        using var write=new VerifiedSave(db,Me);
        var revision=write.Record(ref id,version,json,null);
        if(revision==null)return Conflict();
        return Json(new{saved=true,id,version=revision});
    }
    [Authorize(Roles="Admin"),HttpPost("secret")]
    public IActionResult Secret(int id,string row,string field,string actionName){
        using var db=store.Open();
        var server=Inventory.Read(db).Find(x=>x.Id==id&&!x.Archived);
        if(server==null)return NotFound();
        foreach(var (section,items) in server.Data){
            if(!Inventory.Definitions(section).Contains((field,"secret")))continue;
            var saved=items.Find(i=>i.Key==row)?.Get(field);
            if(string.IsNullOrEmpty(saved))continue;
            Log(db,actionName=="copy"?"Requested copy":"Revealed secret",id);
            return Json(new{value=Seal(row,field).Unprotect(saved)});
        }
        return NotFound();
    }
    [Authorize(Roles="Admin"),HttpPost("upload"),RequestSizeLimit(5600000)]
    public IActionResult Upload(int id,string row,IFormFile file){
        if(file==null||file.Length is <=0 or >5242880||file.FileName.Length>180||!new[]{".pdf",".png",".jpg",".jpeg",".lic",".key"}.Contains(Path.GetExtension(file.FileName).ToLowerInvariant()))return BadRequest("Use PDF, PNG, JPG, LIC or KEY up to 5 MB.");
        using var db=store.Open();using var gate=new RecordGate(db);
        if(!Inventory.Read(db).Any(s=>s.Id==id&&!s.Archived&&s.Data.Values.Any(l=>l.Any(r=>r.Key==row))))return BadRequest("Save first.");
        using var buf=new MemoryStream();file.CopyTo(buf);
        Cmd(db,"INSERT INTO imgr_server_files(server_id,row_id,file_name,content) VALUES(@p0,@p1,@p2,@p3)",id,row,Path.GetFileName(file.FileName),Seal(row,"attachment").Protect(buf.ToArray())).ExecuteNonQuery();
        Log(db,"Attached file",id);return Ok();
    }
    [Authorize(Roles="Admin"),HttpGet("file/{id:int}")]
    public IActionResult Download(int id){
        using var db=store.Open();
        using var r=Cmd(db,"SELECT row_id,file_name,content,server_id FROM imgr_server_files WHERE id=@p0",id).ExecuteReader();
        if(!r.Read())return NotFound();
        var bytes=Seal(r.GetString(0),"attachment").Unprotect((byte[])r[2]);var name=r.GetString(1);var sid=r.GetInt32(3);r.Close();
        Log(db,"Downloaded file",sid);
        return File(bytes,"application/octet-stream",name);
    }
}
