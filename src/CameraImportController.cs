using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Mvc;
using System.IO.Compression;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Xml;
using System.Xml.Linq;
using System.Text.RegularExpressions;
using static Store;

[Authorize(Roles="Admin"),Route("assets/{kind:regex(^(cameras|recorders|mail)$)}/import")]
public class CameraImportController(Store store,IDataProtectionProvider protection):Controller {
    record EntryRow(int Row,string IP,string Mac,string[] Cells);
    static readonly string[] RecorderTitles=["IP Address","NVR Name","NVR Location","Brand","NVR Password","Online Key","Total HDD (TB)","Record Days","Device Type","Model","Serial Number","MAC Address","Firmware Version"];
    sealed class SheetError(string message):Exception(message);
    static readonly XNamespace X="http://schemas.openxmlformats.org/spreadsheetml/2006/main";
    static XDocument Read(ZipArchiveEntry entry){
        using var stream=entry.Open();
        using var reader=XmlReader.Create(stream,new XmlReaderSettings{DtdProcessing=DtdProcessing.Prohibit,XmlResolver=null,MaxCharactersInDocument=4000000});
        return XDocument.Load(reader,LoadOptions.PreserveWhitespace);
    }
    static string Text(XElement node){
        var s=string.Concat(node.Descendants(X+"t").Where(t=>t.Parent?.Name!=X+"rPh").Select(t=>t.Value));
        return Regex.Replace(s,@"_x([0-9A-Fa-f]{4})_",m=>((char)Convert.ToUInt16(m.Groups[1].Value,16)).ToString());
    }
    // Normalize labels only. Preserve every character in credentials.
    static string LabelKey(string value)=>new string(value.Normalize(System.Text.NormalizationForm.FormKC)
        .Where(char.IsLetterOrDigit).Select(char.ToUpperInvariant).ToArray());
    static string MacKey(string value)=>value.Trim().Replace(":","").Replace("-","").Replace(".","").ToUpperInvariant();
    static List<EntryRow> Parse(Stream bytes,bool recorder,bool mail){
        using var zip=new ZipArchive(bytes,ZipArchiveMode.Read,true);
        if(zip.Entries.Count>100||zip.Entries.Sum(e=>e.Length)>12000000||
           zip.Entries.Count(e=>e.FullName.StartsWith("xl/worksheets/sheet")&&e.FullName.EndsWith(".xml"))!=1)throw new InvalidDataException();
        var strings=zip.GetEntry("xl/sharedStrings.xml") is {} part?Read(part).Root!.Elements(X+"si").Select(Text).ToArray():Array.Empty<string>();
        var sheet=Read(zip.GetEntry("xl/worksheets/sheet1.xml")??throw new InvalidDataException());
        string[] titles=mail?["Department","Email Address","Password","Employee","Mobile Access","Status"]:recorder?RecorderTitles:["IP Address","Username","Password","MAC Address"];
        var result=new List<EntryRow>();
        HashSet<string> ips=[],macs=[];
        var serials=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        char end=(char)('B'+titles.Length-1);
        int last=0;bool header=false;
        string sheetName=mail?"Microsoft 365":recorder?"NVR / DVR":"Camera Inventory";
        foreach(var row in sheet.Root!.Element(X+"sheetData")!.Elements(X+"row")){
            int n=(int?)row.Attribute("r")??0;
            if(n<=last)throw new InvalidDataException();
            last=n;
            var values=Enumerable.Repeat("",titles.Length).ToArray();
            HashSet<string> cells=[];
            foreach(var cell in row.Elements(X+"c")){
                string address=(string?)cell.Attribute("r")??"";
                if(cell.Element(X+"f")!=null)throw new SheetError($"Row {n}: paste values only. Formulas are not allowed.");
                var raw=cell.Element(X+"v")?.Value??"";
                if(raw==""&&cell.Element(X+"is")==null)continue;
                if(n<5){
                    if(address is not ("B2" or "B3" or "C3"))throw new SheetError("Keep the first four rows unchanged.");
                    continue;
                }
                if(address.Length<2||address[1..]!=n.ToString()||address[0]<'B'||address[0]>end||!cells.Add(address))
                    throw new SheetError($"Row {n}: use only columns B to {end}.");
                var value=(string?)cell.Attribute("t") switch{
                    null or "n" when recorder && address[0] is ('H' or 'I')=>raw,
                    "str"=>raw,"s"=>strings[int.Parse(raw)],"inlineStr"=>Text(cell.Element(X+"is")!),
                    _=>throw new SheetError($"Row {n}: enter {titles[address[0]-'B']} as text to preserve all characters.")
                };
                if(value.Length>1024||n!=5&&value.Any(char.IsControl))
                    throw new SheetError($"Cell {address}: check length and line breaks.");
                values[address[0]-'B']=value;
            }
            if(n==5){
                var issues=new List<string>();
                for(int i=0;i<titles.Length;i++){
                    if(LabelKey(values[i])!=LabelKey(titles[i]))
                        issues.Add($"{(char)('B'+i)}5 expected {titles[i]}");
                }
                if(issues.Count>0)throw new SheetError($"{sheetName} header mismatch. "+string.Join(", ",issues)+". Restore the header row from the original workbook.");
                header=true;continue;
            }
            if(values.All(string.IsNullOrWhiteSpace))continue;
            if(!header)throw new SheetError($"{sheetName}: missing headings in B5:{end}5. Restore the header row from the original workbook.");
            if(result.Count>=1000)throw new SheetError($"Row {n}: more than 1,000 records. Split the workbook into two batches.");
            if(mail){
                if(n>1005)throw new SheetError($"Row {n}: use rows 6 to 1005.");
                for(int j=0;j<values.Length;j++)if(j!=2)values[j]=values[j].Trim();
                string address=values[1];
                if(!System.Net.Mail.MailAddress.TryCreate(address,out var parsed)||parsed.Address!=address||!parsed.Host.Contains('.'))
                    throw new SheetError($"Cell C{n}: check email address.");
                if(!ips.Add(address.ToUpperInvariant()))throw new SheetError($"Row {n}: duplicate email. Separate employees with semicolons in one row.");
                values[4]=values[4].ToLowerInvariant() switch{"yes"=>"Yes","no"=>"No",""=>"",_=>throw new SheetError($"Cell F{n}: use Yes or No.")};
                values[5]=values[5].ToLowerInvariant() switch{"active"=>"Active","disabled"=>"Disabled",""=>"",_=>throw new SheetError($"Cell G{n}: use Active or Disabled.")};
                result.Add(new(n,address,values[0],values));
                continue;
            }
            var ip=values[0]=Inventory.CleanAddress(values[0]);var macText=values[recorder?11:3]=Inventory.CleanAddress(values[recorder?11:3]);var mac=MacKey(macText);
            if(!System.Net.IPAddress.TryParse(ip,out var addr)||addr.AddressFamily!=System.Net.Sockets.AddressFamily.InterNetwork||addr.ToString()!=ip)
                throw new SheetError($"Cell B{n}: enter a valid IPv4 address or clear unused cells on row {n}.");
            if(!ips.Add(ip))throw new SheetError($"Row {n}: duplicate IP in this workbook.");
            if(macText.Trim()!=""){
                if(mac.Length!=12||!mac.All(Uri.IsHexDigit))throw new SheetError($"Row {n}: check MAC address.");
                if(!macs.Add(mac))throw new SheetError($"Row {n}: duplicate MAC in this workbook.");
                mac=string.Join(":",Enumerable.Range(0,6).Select(i=>mac.Substring(i*2,2)));
            }
            if(recorder){
                for(int j=0;j<values.Length;j++)if(j!=4&&j!=5)values[j]=values[j].Trim();
                values[8]=values[8].ToUpperInvariant();
                if(values[8] is not ("" or "NVR" or "DVR"))throw new SheetError($"Row {n}: device type must be NVR or DVR.");
                if(values[10]!=""&&!serials.Add(values[10]))throw new SheetError($"Row {n}: duplicate serial number.");
                var error=Cctv.Validate(RecorderBody(values,new Item()));
                if(error!=null)throw new SheetError($"Row {n}: {error}");
            }
            result.Add(new(n,ip,mac,values));
        }
        if(result.Count==0)throw new SheetError("No records found. Enter data below the headings in row 5.");
        return result;
    }
    static Inventory RecorderBody(string[] v,Item row){
        var body=new Inventory{["Overview"]=[row],["Maintenance"]=[],["Users & permissions"]=[],["Channels"]=[],["HDD & storage"]=[]};
        foreach(var (key,i) in new[]{("Device name",1),("Location",2),("Brand",3),("Total HDD (TB)",6),("Recording days",7),("Device type",8),("Model",9),("Serial number",10),("Firmware version",12)})
            if(v[i]!="")row.Values[key]=v[i];
        return body;
    }
    [HttpPost,RequestSizeLimit(2097152)]
    public async Task<IActionResult> Import([FromRoute]string kind,[FromQuery]bool save=false,[FromQuery]string plan=""){
        if(Request.ContentType!="application/octet-stream")return BadRequest();
        using var buffer=new MemoryStream();
        await Request.Body.CopyToAsync(buffer,HttpContext.RequestAborted);
        buffer.Position=0;
        bool recorder=kind=="recorders",mail=kind=="mail";
        List<EntryRow> rows;
        try{rows=Parse(buffer,recorder,mail);}
        catch(SheetError error){return BadRequest(new{error=error.Message});}
        catch(Exception){return BadRequest(new{error="Use a valid single-sheet .xlsx template without file encryption."});}
        using var db=store.Open();using var gate=new RecordGate(db);
        var all=Asset.Read(db);
        if(mail&&plan!=""&&!all.Any(a=>a.Kind=="plans"&&!a.Archived&&a.Id.ToString()==plan))return BadRequest(new{error="Refresh and select an active subscription."});
        var existing=all.Where(a=>a.Kind==kind).ToList();
        var ips=existing.Select(a=>a.Body.Get("IP address").Trim()).ToHashSet();
        var macs=existing.Select(a=>MacKey(a.Body.Get("MAC address"))).ToHashSet();
        var serials=existing.Select(a=>a.Body.Get("Serial number").Trim()).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var emails=existing.Select(a=>a.Body.Get("Email address").Trim()).ToHashSet(StringComparer.OrdinalIgnoreCase);
        string Skip(EntryRow r)=>mail?(emails.Contains(r.IP)?"Email exists":""):ips.Contains(r.IP)?"IP exists":r.Mac!=""&&macs.Contains(MacKey(r.Mac))?"MAC exists":
            recorder&&r.Cells[10]!=""&&serials.Contains(r.Cells[10])?"Serial exists":"";
        var pending=rows.Where(r=>Skip(r)=="").ToList();
        string selection=string.Join(",",pending.Select(r=>r.Row));
        if(!save)return Json(new{selection,rows=rows.Select(r=>new{row=r.Row,ip=r.IP,mac=r.Mac,employee=mail?r.Cells[3]:"",mobile=mail?r.Cells[4]:"",status=mail?r.Cells[5]:"",hasPassword=r.Cells[recorder?4:2]!="",hasKey=recorder&&r.Cells[5]!="",model=recorder?r.Cells[9]:"",skip=Skip(r)})});
        if(pending.Count==0||Request.Headers["X-Camera-Rows"].ToString()!=selection)return Conflict();
        using var tx=db.BeginTransaction();
        MySqlConnector.MySqlCommand Q(string sql,params object[] args){
            var command=Cmd(db,sql,args);command.Transaction=tx;return command;
        }
        foreach(var camera in pending){
            HttpContext.RequestAborted.ThrowIfCancellationRequested();
            var row=new Item{Key=Guid.NewGuid().ToString("N")};
            row.Values["IP address"]=camera.IP;
            row.Values["MAC address"]=camera.Mac;
            var v=camera.Cells;
            void Secret(string field,string value){
                if(value!="")row.Values[field]=protection.CreateProtector("IMGR.Asset.v1",kind,row.Key,field).Protect(value);
            }
            Inventory body;
            if(mail){
                var staff=v[3].Split([';', '؛'],StringSplitOptions.TrimEntries|StringSplitOptions.RemoveEmptyEntries).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
                row.Values.Clear();
                row.Values["Email address"]=row.Values["Username"]=v[1];
                row.Values["Department"]=v[0];
                row.Values["Mobile access"]=v[4];
                row.Values["Status"]=v[5];
                row.Values["Provider"]="Microsoft 365";
                row.Values["Subscription"]=plan;
                if(staff.Length>1)row.Values["Mailbox type"]="Shared";
                Secret("Password",v[2]);
                body=new Inventory{["Overview"]=[row],["Employees"]=staff.Select(name=>{
                    var person=new Item{Key=Guid.NewGuid().ToString("N")};
                    person.Values["Employee name"]=name;
                    return person;
                }).ToList()};
            }else if(recorder){
                body=RecorderBody(v,row);
                Secret("Admin password",v[4]);Secret("Online key",v[5]);
            }else{
                body=new Inventory{["Overview"]=[row],["Maintenance"]=[]};
                row.Values["Username"]=v[1];Secret("Password",v[2]);
            }
            var json=JsonSerializer.Serialize(body);
            using var insert=Q("INSERT INTO imgr_assets(kind,body,modified_by) VALUES(@p2,@p0,@p1)",json,User.Identity!.Name!,kind);
            if(insert.ExecuteNonQuery()!=1)return Conflict();
            int id=checked((int)insert.LastInsertedId);
            using var read=Q("SELECT body FROM imgr_assets WHERE kind=@p1 AND id=@p0",id,kind);
            if(read.ExecuteScalar() is not string stored||!JsonNode.DeepEquals(JsonNode.Parse(json),JsonNode.Parse(stored)))return Conflict();
            using var audit=Q("INSERT INTO imgr_events(actor,action_name,subject_id) VALUES(@p0,@p2,@p1)",User.Identity.Name!,id,mail?"Imported email":recorder?"Imported recorder":"Imported camera");
            if(audit.ExecuteNonQuery()!=1)return Conflict();
        }
        tx.Commit();
        return Json(new{saved=true,count=pending.Count});
    }
}
