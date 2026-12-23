using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using System.Globalization;

public record IpCount(string Name,string Cidr,int Used,int Duplicates,int Unrecorded);
public record Fleet(string Name,int Count,string Url);
public record Board(DateOnly Today,List<Entry> Alerts,List<Fleet> Devices,List<IpCount> Networks,int Year,int Done,int Total,int Open,decimal Cost,int Missing,string? Backup,string Warning);

[Authorize(Roles="Admin,Report")]
public class DashboardController(Store store):Controller {
    [HttpGet("/dashboard")]
    public IActionResult Index(int year=0){
        if(year==0)year=HomeController.Today.Year;
        if(year<1900||year>9999)return BadRequest();
        using var db=store.Open();
        var today=HomeController.Today;
        var servers=Inventory.Read(db).Where(x=>!x.Archived).ToList();
        var assets=Asset.Read(db).Where(x=>!x.Archived&&x.Kind!="pdus").ToList();
        var alerts=HomeController.Renewals(db,servers,assets).Where(x=>x.Due<=today.AddDays(30)).OrderBy(x=>x.Due).ToList();
        var devices=new List<Fleet>{new("Servers & VMs",servers.Count,"/servers")};
        foreach(var kind in new[]{"computers","printers","cameras","recorders","switches","aps","routers","firewalls","nas","ups","racks","fingerprint","pbx"})
            devices.Add(new(Asset.Titles[kind],assets.Count(x=>x.Kind==kind),"/assets/"+kind));
        devices.Add(new("IP phones",assets.Where(a=>a.Kind=="pbx").Sum(a=>a.Body.Rows("Phones").Count()),"/assets/pbx"));
        var pcs=assets.Where(x=>x.Kind=="computers").Select(x=>x.Body).ToList();
        var pm=pcs.Select(pc=>(pc,row:pc.Rows(ComputerPlanController.PM).FirstOrDefault(r=>r.Get("Year")==year.ToString())))
            .Where(x=>x.row!=null||x.pc.Get("Status")=="Active").ToList();
        int open=pcs.Sum(pc=>pc.Rows("Maintenance").Count(r=>r.Get("Status") is "Open" or "In Progress"));
        decimal cost=0;int missing=0;
        foreach(var repair in pcs.SelectMany(pc=>pc.Rows("Maintenance")).Where(r=>r.Get("Maintenance date").StartsWith(year+"-"))){
            if(decimal.TryParse(repair.Get("Cost"),NumberStyles.AllowDecimalPoint,CultureInfo.InvariantCulture,out var amount))cost+=amount;
            else missing++;
        }
        string? backup=null;string warning="";
        if(User.IsInRole("Admin")){
            warning=Recovery.Warning();
            try{
                var stamp=System.IO.File.GetLastWriteTimeUtc(Path.Combine(Recovery.Status,"history"));
                backup=stamp.Year<2000?"No backup history":TimeZoneInfo.ConvertTimeBySystemTimeZoneId(stamp,"UTC").ToString("dd MMM yyyy · HH:mm",CultureInfo.InvariantCulture);
            }catch{backup="Status unavailable";}
        }
        return View("~/Views/Home/Dashboard.cshtml",new Board(today,alerts,devices,IpController.Counts(db,servers,assets),year,pm.Count(x=>x.row?.Get("Status")=="Completed"),pm.Count,open,cost,missing,backup,warning));
    }
}
