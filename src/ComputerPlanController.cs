using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using System.Text.Json;
using System.Text.Json.Nodes;
using static Store;

public record PcPlan(int Id,string Pc,string Department,string Employee,string Status,string Date,string Condition,int Repairs,decimal Cost,bool Review);
[Authorize(Roles="Admin,Report")]
public class ComputerPlanController(Store store):Controller {
    public const string PM="Preventive Maintenance";
    [HttpGet("/computers/plan")]
    public IActionResult Index(int year=0,string? dept=null,string? status=null,bool review=false){
        if(year==0)year=HomeController.Today.Year;
        if(year<1900||year>9999)return BadRequest();
        using var db=store.Open();
        var rows=new List<PcPlan>();
        foreach(var a in Asset.Read(db).Where(x=>x.Kind=="computers"&&!x.Archived)){
            var d=a.Body;
            var pm=d.Rows(PM).FirstOrDefault(x=>x.Get("Year")==year.ToString());
            if(pm==null&&d.Get("Status")!="Active")continue;
            var fixes=d.Rows("Maintenance").Where(x=>x.Get("Maintenance date").StartsWith(year+"-")).ToList();
            bool needs=d.Rows("Email & Printers").Any(x=>x.Get("Email accounts")==""&&x.Get("Email source")!=""||x.Get("Printers")==""&&(x.Get("Printer source")!=""||x.Get("Printer IP")!=""));
            string state=pm?.Get("Status")??"Not planned";
            rows.Add(new(a.Id,a.Label,d.Get("Department"),d.Get("Employee name"),state==""?"Unconfirmed":state,pm?.Get("PM date")??"",pm?.Get("Condition")??"",fixes.Count,fixes.Sum(x=>decimal.TryParse(x.Get("Cost"),System.Globalization.NumberStyles.Number,System.Globalization.CultureInfo.InvariantCulture,out var cost)?cost:0),needs));
        }
        ViewBag.Year=year;ViewBag.Depts=rows.Select(x=>x.Department).Distinct().Order().ToArray();
        ViewBag.States=rows.Select(x=>x.Status).Distinct().Order().ToArray();
        return View("~/Views/Home/Plan.cshtml",rows.Where(x=>(!review||x.Review)&&(dept==null||x.Department==dept)&&(status==null||x.Status==status)).OrderByDescending(x=>x.Repairs).ThenBy(x=>x.Pc).ToList());
    }
    [Authorize(Roles="Admin"),HttpPost("/computers/plan")]
    public IActionResult Create(int year){
        if(year<1900||year>9999)return BadRequest();
        using var db=store.Open();using var gate=new RecordGate(db);
        var pcs=Asset.Read(db).Where(x=>x.Kind=="computers"&&!x.Archived&&x.Body.Get("Status")=="Active"&&!x.Body.Rows(PM).Any(y=>y.Get("Year")==year.ToString())).ToList();
        using var tx=db.BeginTransaction();
        MySqlConnector.MySqlCommand Q(string sql,params object[] values){var cmd=Cmd(db,sql,values);cmd.Transaction=tx;return cmd;}
        foreach(var pc in pcs){
            if(!pc.Body.ContainsKey(PM))pc.Body[PM]=[];pc.Body[PM].Add(new Item{Key=Guid.NewGuid().ToString("N"),Values={{"Year",year.ToString()},{"Status","Pending"}}});
            var json=JsonSerializer.Serialize(pc.Body);
            if(Q("UPDATE imgr_assets SET body=@p0,version_no=version_no+1,modified_by=@p1,modified_at=UTC_TIMESTAMP() WHERE id=@p2 AND version_no=@p3 AND archived=0",json,User.Identity!.Name!,pc.Id,pc.Version).ExecuteNonQuery()!=1)return Conflict();
            if(Q("SELECT body FROM imgr_assets WHERE id=@p0",pc.Id).ExecuteScalar() is not string stored||!JsonNode.DeepEquals(JsonNode.Parse(json),JsonNode.Parse(stored)))return Conflict();
            Q("INSERT INTO imgr_events(actor,action_name,subject_id) VALUES(@p0,@p1,@p2)",User.Identity.Name!,"Added PM "+year,pc.Id).ExecuteNonQuery();
        }
        tx.Commit();TempData["note"]="✓ Saved · "+pcs.Count+" new PM entries. Existing entries unchanged.";return Redirect("/computers/plan?year="+year);
    }
}
