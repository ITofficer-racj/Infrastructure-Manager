using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Mvc;
using MySqlConnector;
using System.Text.Json;
using static Store;
using static Asset;

[Authorize,Route("assets/{kind:regex(^(?!pdus$).+$)}")]
public class AssetsController(Store store,IDataProtectionProvider protection):Controller {
    bool Admin=>User.IsInRole("Admin");
    string Me=>User.Identity!.Name!;
    IDataProtector Seal(string kind,string key,string field)=>protection.CreateProtector("IMGR.Asset.v1",kind,key,field);
    void Log(MySqlConnection db,string action,int id)=>Cmd(db,"INSERT INTO imgr_events(actor,action_name,subject_id) VALUES(@p0,@p1,@p2)",Me,action,id).ExecuteNonQuery();

    [HttpGet(""),HttpGet("{id:int}")]
    public IActionResult Page(string kind,int id=0){
        if(!Schema.ContainsKey(kind))return NotFound();
        if((id<0||kind=="docs")&&!Admin)return Forbid();
        using var db=store.Open();
        var list=Read(db);list.RemoveAll(x=>x.Kind=="pdus");var servers=Inventory.Read(db);
        if(!Admin){list.RemoveAll(x=>x.Archived);servers.RemoveAll(x=>x.Archived);}
        var a=list.Find(x=>x.Id==id&&x.Kind==kind);
        if(id>0&&a==null)return NotFound();
        var files=new List<object>();
        if(a!=null){
            foreach(var (section,rows) in a.Body)
            foreach(var row in rows)
            foreach(var (key,type) in Specs(kind,section))
                if(type=="adminlogin"&&!Admin)row.Values.Remove(key);
                else if(type=="secret"&&row.Values.Remove(key)&&Admin)row.Values[key]="stored";
            if(kind=="computers"&&!Admin)a.Body.Remove("Source history");
            if(Admin){
                using var r=Cmd(db,"SELECT id,row_id,file_name FROM imgr_asset_files WHERE asset_id=@p0",id).ExecuteReader();
                while(r.Read())files.Add(new{id=r.GetInt32(0),row=r.GetString(1),name=r.GetString(2)});
            }
        }
        var wireless=new[]{"controllers","sites","ssids","aps","credentials"};
        var cctv=kind is "recorders" or "cameras";
        bool physical=kind is "docs" or "switches" or "racks" or "ups";
        var links=list.Where(x=>x.Kind is "racks" or "ups").SelectMany(x=>x.Body.Rows(x.Kind=="racks"?"Equipment":"Connected devices")
            .Where(r=>r.Get("Device")=="asset-"+id).Select(r=>new{x.Id,x.Kind,x.Label,x.Archived,hole=r.Get("Start hole"),position=r.Get(x.Kind=="racks"?"Start U":"Outlet number")}));
        var records=list.Where(x=>kind=="computers"&&(x.Kind is "printers" or "mail" or "licenses")||x.Kind==kind||CloudKinds.Contains(kind)&&CloudKinds.Contains(x.Kind)||(kind is "routers" or "firewalls")&&x.Kind=="internet"||(kind is "routers" or "vlans")&&x.Kind=="firewalls"||kind=="vlans"&&x.Kind=="switches"||(kind is "plans" or "mail")&&(x.Kind is "plans" or "mail")||cctv&&(x.Kind is "recorders" or "cameras")||wireless.Contains(kind)&&wireless.Contains(x.Kind))
          .Select(x=>new{x.Id,x.Label,x.Kind,x.Archived,
              ports=x.Body.Rows("Interfaces").Select(r=>new{r.Key,name=r.Get("Interface name")}),
              usedUnits=Power.Usage(x.Body).Units,
              departments=x.Body.Rows("Employees").Select(r=>r.Get("Department")),
              employees=x.Body.Rows("Employees").Select(r=>r.Get("Employee name")),
              channels=x.Body.Rows("Channels").Select(r=>new{r.Key,n=r.Get("Channel number"),camera=r.Get("Camera"),type=r.Get("Connection"),name=r.Get("Camera name"),ip=r.Get("Camera IP")}),
              users=x.Body.Rows("Users & permissions").Select(r=>new{login=r.Get("Username"),employee=r.Get("Employee name"),department=r.Get("Department"),role=r.Get("User type"),access=r.Get("Access"),grants=Cctv.Rights.Select(r.Get)}),
              values=Specs(x.Kind,"Overview").Where(t=>t.Type!="secret"&&t.Type!="adminlogin"&&t.Type!="long").ToDictionary(t=>t.Key,t=>x.Body.Get(t.Key))});
        ViewBag.Info=JsonSerializer.Serialize(new{kind,id,links,departmentNames=list.Where(x=>x.Kind=="departments"&&!x.Archived&&x.Body.Get("Status")!="Disabled").Select(x=>x.Label).Order(),cloudKinds=CloudKinds,targets=list.Where(x=>physical&&(kind=="docs"?DocumentFiles.Linkable(x.Kind):Power.Target(kind,x.Kind))&&x.Id!=id)
                .Select(x=>new{x.Id,x.Label,x.Kind,x.Archived,ip=x.Body.Get("IP address")}),
            hosts=servers.Where(x=>physical).Select(x=>new{x.Id,x.Label,x.Archived}),admin=Admin,titles=Titles.Where(t=>t.Key!="pdus").ToDictionary(),fields=Schema[kind],wireless,files,records,
            version=a?.Version??0,body=a?.Body??new Inventory(),
            servers=servers.Where(x=>kind is "controllers" or "fingerprint").Select(x=>new{x.Id,x.Label,x.Archived,
                apps=x.Data.Rows("Applications").Select(r=>new{r.Key,name=r.Get("Name")}),
                accounts=x.Data.Rows("Accounts").Select(r=>new{r.Key,name=r.Get("Username"),app=r.Get("Assigned to")})})});
        return View("~/Views/Assets/Index.cshtml");
    }
    static string? Check(string kind,int id,Inventory body,List<Asset> all,List<Server> servers){
        if(body==null||!body.TryGetValue("Overview",out var main)||main?.Count!=1)return "Include an overview.";
        var keys=new HashSet<string>();
        foreach(var (section,rows) in body){
            if(!Schema[kind].ContainsKey(section)||rows==null)return "Unknown section.";
            var fields=Specs(kind,section).ToDictionary(x=>x.Key,x=>x.Type);
            foreach(var row in rows){
                if(row?.Values==null||!Guid.TryParseExact(row.Key,"N",out _)||!keys.Add(row.Key))return "Invalid row.";
                foreach(var (key,value) in row.Values){
                    if(!fields.TryGetValue(key,out var type)||value==null||value.Length>(type=="grant"||(kind=="computers"||kind=="docs")&&type=="long"?300000:16000))return "Check field length or name.";
                    if(value==""||type=="secret")continue;
                    if(type=="date"&&!DateOnly.TryParseExact(value,"yyyy-MM-dd",out _))return "Check dates.";
                    if(type.Contains(',')&&!type.Split(',').Contains(value))return "Check "+key;
                    if(type=="times"&&value.Split(',').Any(t=>!TimeOnly.TryParseExact(t,"HH:mm",out _)))return "Check backup times.";
                }
            }
        }
        if(kind=="docs"){
            var title=body.Get("Document title").Trim();
            if(title.Length is <1 or >180)return "Enter a document title (1–180 characters).";
            var seen=new HashSet<string>();
            foreach(var link in body.Rows("Related devices")){
                var key=link.Get("Device");
                if(!seen.Add(key)||!servers.Any(x=>"server-"+x.Id==key)&&!all.Any(x=>DocumentFiles.Linkable(x.Kind)&&"asset-"+x.Id==key))
                    return "Choose a different saved device for each row.";
            }
        }
        if(kind is "computers" or "departments"){
            var name=body.Get(kind=="computers"?"Computer name":"Department name").Trim();
            if(name==""||all.Any(x=>x.Kind==kind&&x.Id!=id&&x.Label.Trim().Equals(name,StringComparison.OrdinalIgnoreCase)))return "Enter a unique name.";
            if(kind=="computers"){
                if(body.Get("Status")=="Archived")return "Use the archive action.";
                var years=new HashSet<int>();
                foreach(var m in body.Rows("Preventive Maintenance")){
                    if(!int.TryParse(m.Get("Year"),out var year)||year<1900||year>9999||year.ToString()!=m.Get("Year")||!years.Add(year))return "Use one PM row per year.";
                    if(m.Get("Status")=="Completed"&&m.Get("PM date")=="")return "Enter the PM date before completing the annual check.";
                }
                foreach(var m in body.Rows("Maintenance")){
                    if(m.Get("Cost")!=""&&(!decimal.TryParse(m.Get("Cost"),System.Globalization.NumberStyles.AllowDecimalPoint,System.Globalization.CultureInfo.InvariantCulture,out var cost)||cost<0))return "Check repair cost.";
                    if(m.Get("Completion date")!=""&&string.CompareOrdinal(m.Get("Completion date"),m.Get("Maintenance date"))<0)return "Check repair dates.";
                }
                var active=body.Rows("Assignment History").Where(m=>m.Get("Return date")=="").ToList();
                if(active.Count>1)return "Close the prior assignment before assigning another employee.";
                if(body.Rows("Assignment History").Any(m=>m.Get("Return date")!=""&&string.CompareOrdinal(m.Get("Return date"),m.Get("Assignment date"))<0))return "Check assignment dates.";
                if(active.Count==1&&new[]{"Employee name","Department","Login name"}.Any(f=>active[0].Get(f)!=body.Get(f)))return "Current assignment must match Overview. Use Transfer to change employees.";
            }
        }
        if(kind is ("ups" or "racks")&&Power.Check(kind,id,body,all,servers) is string powerError)return powerError;
        if(kind=="pbx"){
            var numbers=new HashSet<string>();var macs=new HashSet<string>();
            foreach(var ext in body.Rows("Extensions")){
                var number=ext.Get("Extension number").Trim();
                if(number!=""&&!numbers.Add(number))return "Duplicate extension number.";
            }
            foreach(var phone in body.Rows("Phones")){
                var mac=phone.Get("MAC address").Replace(":","").Replace("-","").Trim().ToUpperInvariant();
                if(mac!=""&&(mac.Length!=12||!mac.All(Uri.IsHexDigit)||!macs.Add(mac)))return "Check duplicate or invalid MAC addresses.";
            }
        }
        if(kind=="printers"&&body.Get("Connection")!="IP"&&body.Get("IP address")!="")return "Choose IP before entering an IP address.";
        if(kind=="vlans"&&body.Get("VLAN ID")!=""&&(!int.TryParse(body.Get("VLAN ID"),out var vlan)||vlan<1||vlan>4094))return "VLAN ID must be between 1 and 4094.";
        if(kind=="routers"){
            if(body.Get("Network connection").StartsWith("Standalone")&&(body.Get("Firewall")!=""||body.Get("Firewall interface")!=""))return "Remove the firewall link for a standalone router.";
            if(body.Get("Firewall interface")!=""&&!all.Any(a=>a.Kind=="firewalls"&&a.Id.ToString()==body.Get("Firewall")&&a.Body.Rows("Interfaces").Any(r=>r.Key==body.Get("Firewall interface"))))return "Choose an interface on the selected firewall.";
        }
        if(kind=="firewalls"&&id>0&&all.Any(a=>a.Kind=="routers"&&a.Body.Get("Firewall")==id.ToString()&&a.Body.Get("Firewall interface")!=""&&!body.Rows("Interfaces").Any(r=>r.Key==a.Body.Get("Firewall interface"))))return "Unlink this interface from its router before removing it.";
        if(kind=="switches"){
            var total=body.Get("Total ports");
            if(total==""&&body.Rows("Ports").Any())return "Keep Total ports while ports are documented.";
            if(total!=""&&(!int.TryParse(total,out var count)||count<1||count>1024))return "Enter between 1 and 1024 ports.";
            var seen=new HashSet<int>();
            foreach(var port in body.Rows("Ports")){
                if(!int.TryParse(port.Get("Port number"),out var n)||n<1||n>(total==""?1024:int.Parse(total))||!seen.Add(n))
                    return "Check port numbers and total capacity.";
                var target=port.Get("Connected device");
                if(target!=""&&!servers.Any(x=>"server-"+x.Id==target)&&!all.Any(x=>x.Id!=id&&Power.Target(kind,x.Kind)&&"asset-"+x.Id==target))
                    return "Check the device on port "+n+".";
                if((target!=""||port.Get("Manual device")!="")&&port.Get("Status") is ("Available" or "Reserved"))
                    return "Clear the device or change the status on port "+n+".";
            }
        }
        if(kind=="licenses"&&body.Get("Purchase type")=="One-time"&&(body.Get("Renewal date")!=""||body.Get("Expiry date")!=""))return "Clear subscription dates for a one-time purchase.";
        if(kind is "plans" or "licenses"&&body.Get("Seats")!=""&&(!int.TryParse(body.Get("Seats"),out var seats)||seats<1))return "Enter a positive number of seats.";
        if(kind=="recorders"&&Cctv.Validate(body) is string problem)return problem;
        var server=servers.Find(x=>x.Id.ToString()==body.Get(kind=="controllers"?"Host server":"UNIS server"));
        foreach(var (section,rows) in body)
        foreach(var row in rows)
        foreach(var (key,type) in Specs(kind,section)){
            var val=row.Get(key);if(val=="")continue;
            if(type.StartsWith('@')&&!body.Rows(type[1..]).Any(x=>x.Key==val))return "Check "+key+" links.";
            if(type=="server"&&server==null)return "Choose a saved server.";
            if(type=="application"&&(server==null||!server.Data.Rows("Applications").Any(x=>x.Key==val)))return "Check server application.";
            if(type=="account"&&(server==null||!server.Data.Rows("Accounts").Any(x=>x.Key==val&&(body.Get("Server application")==""||x.Get("Assigned to")==body.Get("Server application")))) )return "Check server account.";
            var target=type.TrimStart('*');
            if(!Schema.ContainsKey(target))continue;
            foreach(var v in val.Split(',')){
                var linked=all.Find(x=>x.Id.ToString()==v&&x.Kind==target);
                if(linked==null)return "Check "+key+" link.";
                if(type.StartsWith('*')&&body.Get("Site")!=""&&linked.Body.Get("Site")!=""&&body.Get("Site")!=linked.Body.Get("Site"))return "Choose "+key+" from the same site.";
            }
        }
        if(kind=="controllers"&&body.Get("Server account")!=""&&(body.Get("Username")!=""||body.Get("Password")!=""))return "Clear local credentials before selecting a linked server account.";
        if(kind=="aps"&&body.Get("Management")=="Standalone"&&new[]{"Site","SSIDs","Admin accounts"}.Any(x=>body.Get(x)!=""))return "Unlink site and shared settings before choosing Standalone.";
        if(kind is "credentials" or "ssids"&&body.Get("Site")!=""&&all.Any(x=>x.Kind=="aps"&&x.Body.Get("Site")!=""&&x.Body.Get("Site")!=body.Get("Site")&&x.Body.Get(kind=="credentials"?"Admin accounts":"SSIDs").Split(',').Contains(id.ToString())))return "Unlink incompatible APs before changing site.";
        return null;
    }
    [Authorize(Roles="Admin"),HttpPost("save"),RequestSizeLimit(2000000)]
    public IActionResult Save(string kind,int id,int version,string payload){
        if(!Schema.ContainsKey(kind)||id<0||!ModelState.IsValid||string.IsNullOrEmpty(payload))return BadRequest("Invalid request.");
        Inventory body;
        try{body=Inventory.Load(payload);}catch(JsonException){return BadRequest("Invalid data.");}
        using var db=store.Open();using var gate=new RecordGate(db);
        var all=Read(db);var old=all.Find(x=>x.Id==id&&x.Kind==kind);
        if(id>0&&(old==null||old.Archived||old.Version!=version))return Conflict();
        if(body==null)return BadRequest();if(kind=="computers")body["Source history"]=old?.Body.Rows("Source history").ToList()??[];
        var error=Check(kind,id,body,all,Inventory.Read(db));
        if(error!=null)return BadRequest(error);
        foreach(var (section,rows) in body)
        foreach(var row in rows)
        foreach(var (key,type) in Specs(kind,section).Where(x=>x.Type=="secret")){
            var val=row.Get(key);
            if(val=="keep"){
                var prev=old?.Body.Rows(section).FirstOrDefault(r=>r.Key==row.Key)?.Get(key);
                if(string.IsNullOrEmpty(prev))return Conflict();
                row.Values[key]=prev;
            }else if(val.StartsWith("new:")&&val.Length>4)row.Values[key]=Seal(kind,row.Key,key).Protect(val[4..]);
            else if(val=="")row.Values.Remove(key);
            else return BadRequest("Check protected values.");
        }
        if(old!=null){
            using var r=Cmd(db,"SELECT row_id FROM imgr_asset_files WHERE asset_id=@p0",id).ExecuteReader();
            while(r.Read())if(!body.Values.SelectMany(rows=>rows).Any(row=>row.Key==r.GetString(0)))return BadRequest("Cannot remove rows with attachments.");
        }
        var json=JsonSerializer.Serialize(body);
        using var write=new VerifiedSave(db,Me);
        var revision=write.Record(ref id,version,json,kind);
        if(revision==null)return Conflict();
        return Json(new{saved=true,id,version=revision});
    }
    [Authorize(Roles="Admin"),HttpPost("secret")]
    public IActionResult Secret(string kind,int id,string row,string field,string actionName){
        using var db=store.Open();
        var a=Read(db).Find(x=>x.Kind==kind&&x.Id==id&&!x.Archived);if(a==null)return NotFound();
        foreach(var (section,rows) in a.Body){
            if(!Specs(kind,section).Contains((field,"secret")))continue;
            var saved=rows.Find(x=>x.Key==row)?.Get(field);
            if(string.IsNullOrEmpty(saved))continue;
            Log(db,actionName=="copy"?"Asset copy requested":"Revealed asset secret",id);
            return Json(new{value=Seal(kind,row,field).Unprotect(saved)});
        }
        return NotFound();
    }
    [Authorize(Roles="Admin"),HttpPost("upload"),RequestSizeLimit(5600000)]
    public IActionResult Upload(string kind,int id,string row,IFormFile file){
        if(kind=="docs")return UploadDocument(id,row,file);
        if(file==null||file.Length is <=0 or >5242880||file.FileName.Length>180||!new[]{".pdf",".jpg",".jpeg",".png"}.Contains(Path.GetExtension(file.FileName).ToLowerInvariant()))return BadRequest("Use PDF, JPG or PNG up to 5 MB.");
        using var db=store.Open();using var gate=new RecordGate(db);
        if(!Read(db).Any(a=>a.Kind==kind&&a.Id==id&&!a.Archived&&a.Body.Rows("Maintenance").Concat(a.Body.Rows("Assignment History")).Any(r=>r.Key==row)))return BadRequest("Save maintenance first.");
        using var stream=new MemoryStream();file.CopyTo(stream);
        Cmd(db,"INSERT INTO imgr_asset_files(asset_id,row_id,file_name,content) VALUES(@p0,@p1,@p2,@p3)",id,row,Path.GetFileName(file.FileName),Seal(kind,row,"attachment").Protect(stream.ToArray())).ExecuteNonQuery();
        Log(db,"Attached asset file",id);return Ok();
    }
    IActionResult UploadDocument(int id,string row,IFormFile file){
        if(!ModelState.IsValid||file==null||file.Length is <=0 or >5242880||!DocumentFiles.ValidName(file.FileName))return BadRequest("Choose a PDF, DOCX, PNG or JPEG up to 5 MB with a simple filename.");
        using var stream=new MemoryStream();file.CopyTo(stream);
        var bytes=stream.ToArray();
        if(!DocumentFiles.Matches(file.FileName,bytes))return BadRequest("Check the file format. Macro-enabled documents are not supported.");
        using var db=store.Open();using var gate=new RecordGate(db);
        if(!Read(db).Any(a=>a.Kind=="docs"&&a.Id==id&&!a.Archived&&a.Body.Rows("Overview").Any(r=>r.Key==row)))return BadRequest("Save the document first.");
        var encrypted=Seal("docs",row,"attachment").Protect(bytes);
        using var tx=db.BeginTransaction();
        using var add=Cmd(db,"INSERT INTO imgr_asset_files(asset_id,row_id,file_name,content) VALUES(@p0,@p1,@p2,@p3)",id,row,file.FileName,encrypted);
        add.Transaction=tx;add.ExecuteNonQuery();
        using var read=Cmd(db,"SELECT content FROM imgr_asset_files WHERE id=@p0 AND asset_id=@p1",add.LastInsertedId,id);
        read.Transaction=tx;
        if(read.ExecuteScalar() is not byte[] copy||!copy.SequenceEqual(encrypted))return StatusCode(500);
        using var log=Cmd(db,"INSERT INTO imgr_events(actor,action_name,subject_id) VALUES(@p0,'Attached document file',@p1)",Me,id);
        log.Transaction=tx;log.ExecuteNonQuery();tx.Commit();return Ok();
    }
    [Authorize(Roles="Admin"),HttpGet("file/{id:int}")]
    public IActionResult Download(string kind,int id){
        using var db=store.Open();
        using var r=Cmd(db,"SELECT f.row_id,f.file_name,f.content,f.asset_id FROM imgr_asset_files f JOIN imgr_assets a ON f.asset_id=a.id WHERE f.id=@p0 AND a.kind=@p1",id,kind).ExecuteReader();
        if(!r.Read())return NotFound();
        var bytes=Seal(kind,r.GetString(0),"attachment").Unprotect((byte[])r[2]);var name=r.GetString(1);var aid=r.GetInt32(3);r.Close();
        Log(db,"Downloaded asset file",aid);return File(bytes,"application/octet-stream",name);
    }
}
