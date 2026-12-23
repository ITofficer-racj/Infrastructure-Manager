using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Identity;
using MySqlConnector;
using static Store;

// Keep link validation, uploads and removal mutually exclusive across IIS workers.
public sealed class RecordGate:IDisposable {
    readonly MySqlConnection db;
    public RecordGate(MySqlConnection db){
        this.db=db;
        if(Convert.ToInt32(Cmd(db,"SELECT GET_LOCK('infra_manager.records',10)").ExecuteScalar())!=1)
            throw new InvalidOperationException("Busy inventory");
    }
    public void Dispose()=>Cmd(db,"SELECT RELEASE_LOCK('infra_manager.records')").ExecuteScalar();
}
public record Activity(long Id,string Actor,string ActionName,string Subject,string Time);
public record BinItem(string Type,int Id,int Version,string Kind,string Name,bool Removed){
    public string Key=>Type+"-"+Id;
    public string Ticket=>Key+"-"+Version;
    public string Category=>Type switch{"server"=>"Servers","user"=>"Users","reminder"=>"Manual reminders",_=>Asset.Titles[Kind]};
    public bool Historical;public string By="",When="";
    public List<string> Links=new();
    public string Caption=>Category+" #"+Id+" · "+Name;
}
[Authorize(Roles="Admin"),ResponseCache(NoStore=true,Location=ResponseCacheLocation.None)]
public class RecycleController(Store store):Controller{
    string Me=>User.Identity!.Name!;
    static readonly Dictionary<string,string> Tables=new(){
        ["asset"]="imgr_assets",["server"]="imgr_servers",["user"]="imgr_users",["reminder"]="imgr_renewals"
    };
    static List<BinItem> Load(MySqlConnection db){
        var rows=new List<BinItem>();
        foreach(var s in Inventory.Read(db)){
            var item=new BinItem("server",s.Id,s.Version,"server",s.Label,s.Archived);
            rows.Add(item);
            foreach(var (section,items) in s.Data)
            foreach(var field in Inventory.Definitions(section).Where(x=>x.Kind=="host"))
            foreach(var row in items)
                if(row.Get(field.Name)!="")item.Links.Add("server-"+row.Get(field.Name));
        }
        foreach(var a in Asset.Read(db)){
            var label=string.Join(" · ",new[]{a.Label,a.Body.Get("IP address"),a.Body.Get("Department"),a.Body.Get("Location"),a.Body.Get("Employee name")}.Where(v=>v!="").Distinct());
            var item=new BinItem("asset",a.Id,a.Version,a.Kind,label,a.Archived){Historical=a.Kind=="computers"&&a.Archived&&a.Body.Get("Status")=="Archived"};
            rows.Add(item);
            foreach(var (section,items) in a.Body)
            foreach(var (field,type) in Asset.Specs(a.Kind,section))
            foreach(var row in items){
                var value=row.Get(field);
                if(value=="")continue;
                if(type=="endpoint")item.Links.Add(value);
                else if(type=="server")item.Links.Add("server-"+value);
                else if(Asset.Schema.ContainsKey(type.TrimStart('*')))
                    item.Links.AddRange(value.Split(',').Select(v=>"asset-"+v));
            }
        }
        using(var r=Cmd(db,"SELECT id,stamp,login,archived FROM imgr_users").ExecuteReader())
            while(r.Read())rows.Add(new("user",r.GetInt32(0),r.GetInt32(1),"user",r.GetString(2),r.GetBoolean(3)));
        using(var r=Cmd(db,"SELECT id,version_no,title,archived FROM imgr_renewals").ExecuteReader())
            while(r.Read())rows.Add(new("reminder",r.GetInt32(0),r.GetInt32(1),"reminder",r.GetString(2),r.GetBoolean(3)));
        var index=rows.ToDictionary(x=>x.Key);
        foreach(var (type,table) in Tables){
            using var r=Cmd(db,$"SELECT id,modified_by,modified_at FROM {table} WHERE archived=1").ExecuteReader();
            while(r.Read()){
                var row=index[type+"-"+r.GetInt32(0)];
                row.By=r.GetString(1);row.When=r.GetDateTime(2).ToString("yyyy-MM-dd HH:mm");
            }
        }
        return rows.Where(r=>!r.Historical).ToList();
    }
    [HttpGet("/activity")]
    public IActionResult ActivityLog(long? before){
        using var db=store.Open();
        using var r=Cmd(db,"SELECT id,actor,action_name,subject_id,at_utc FROM imgr_events WHERE id<@p0 ORDER BY id DESC LIMIT 101",before??long.MaxValue).ExecuteReader();
        var rows=new List<Activity>();
        while(r.Read())rows.Add(new(r.GetInt64(0),r.GetString(1),r.GetString(2),r.IsDBNull(3)?"—":r.GetInt32(3).ToString(),r.GetDateTime(4).ToString("yyyy-MM-dd HH:mm:ss")));
        return View("~/Views/Home/Activity.cshtml",rows);
    }
    [HttpGet("/manage"),HttpGet("/recycle")]
    public IActionResult List(string? pick,string? kind){
        using var db=store.Open();
        bool bin=Request.Path=="/recycle";
        ViewBag.Bin=bin;ViewBag.Pick=pick;
        var rows=Load(db).Where(x=>x.Removed==bin&&(kind==null||x.Kind==kind)&&
            (x.Type!="user"||x.Name!=Me)).OrderBy(x=>x.Category).ThenBy(x=>x.Name).ToList();
        return View("~/Views/Home/Recycle.cshtml",rows);
    }
    IActionResult Back(string message,bool bin){
        TempData["note"]=message;return Redirect(bin?"/recycle":"/manage");
    }
    [HttpPost("/recycle/change")]
    public IActionResult Change(string op,string? selection,bool confirmed,string? password){
        if(!ModelState.IsValid||op is not ("delete" or "restore" or "purge" or "empty"))return BadRequest();
        bool bin=op!="delete",purge=op is "purge" or "empty";
        using var db=store.Open();using var gate=new RecordGate(db);
        var all=Load(db);
        var wanted=(selection??"").Split(',',StringSplitOptions.RemoveEmptyEntries).ToHashSet();
        var batch=all.Where(x=>x.Removed==bin&&(op=="empty"&&!confirmed||wanted.Contains(x.Ticket))).ToList();
        if(batch.Count==0)return Back("Select at least one record.",bin);
        if((op!="empty"||confirmed)&&batch.Count!=wanted.Count)return Back("Selection changed. Review again.",bin);
        if(batch.Any(x=>x.Type=="user"&&x.Name==Me))return Forbid();
        var keys=batch.Select(x=>x.Key).ToHashSet();
        var outside=all.Where(x=>!keys.Contains(x.Key)).ToDictionary(x=>x.Key);
        var incoming=outside.Values.SelectMany(x=>x.Links.Where(keys.Contains).Distinct().Select(key=>(Source:x,Target:key))).ToList();
        var names=batch.ToDictionary(x=>x.Key,x=>x.Caption);
        var links=incoming.Select(p=>p.Source.Caption+" → "+names[p.Target])
            .Concat(batch.SelectMany(x=>x.Links.Where(outside.ContainsKey).Select(t=>x.Caption+" → "+outside[t].Caption))).Distinct().ToList();
        if(!confirmed||purge&&incoming.Count>0){
            ViewBag.Operation=op;ViewBag.Links=links;ViewBag.Blocked=purge&&incoming.Count>0;
            return View("~/Views/Home/Review.cshtml",batch);
        }
        using var tx=db.BeginTransaction();
        MySqlCommand Q(string sql,params object[] args){var c=Cmd(db,sql,args);c.Transaction=tx;return c;}
        var hash=Q("SELECT hash_value FROM imgr_users WHERE id=@p0 AND login=@p1 AND role_name='Admin' AND stamp=@p2 AND active=1 AND archived=0 AND (locked_until IS NULL OR locked_until<=UTC_TIMESTAMP()) FOR UPDATE",User.FindFirst("uid")!.Value,Me,User.FindFirst("stamp")!.Value).ExecuteScalar() as string;
        if(hash==null)return Forbid();
        if(purge){
            if(string.IsNullOrEmpty(password)||password.Length>128||Hasher.VerifyHashedPassword(Me,hash,password)==PasswordVerificationResult.Failed){
                Q("UPDATE imgr_users SET locked_until=IF(failures>=4,UTC_TIMESTAMP()+INTERVAL 15 MINUTE,NULL), failures=MOD(failures+1,5) WHERE login=@p0",Me).ExecuteNonQuery();
                Q("INSERT INTO imgr_events(actor,action_name) VALUES(@p0,'Purge verification failed')",Me).ExecuteNonQuery();
                tx.Commit();return Back("Password verification failed. Nothing deleted.",true);
            }
            Q("UPDATE imgr_users SET failures=0 WHERE login=@p0",Me).ExecuteNonQuery();
        }
        foreach(var x in batch){
            string table=Tables[x.Type],version=x.Type=="user"?"stamp":"version_no";
            if(purge&&x.Type is ("asset" or "server"))
                Q($"DELETE FROM imgr_{x.Type}_files WHERE {x.Type}_id=@p0",x.Id).ExecuteNonQuery();
            string sql=purge?$"DELETE FROM {table}":$"UPDATE {table} SET archived=@p3,{version}={version}+1,modified_by=@p4,modified_at=UTC_TIMESTAMP()";
            if(Q(sql+$" WHERE id=@p0 AND {version}=@p1 AND archived=@p2",x.Id,x.Version,bin,!bin,Me).ExecuteNonQuery()!=1)
                return Back("A record changed. Nothing was applied.",bin);
            string action=(purge?"Purged ":bin?"Restored ":"Deleted ")+x.Kind;
            Q("INSERT INTO imgr_events(actor,action_name,subject_id) VALUES(@p0,@p1,@p2)",Me,action,x.Id).ExecuteNonQuery();
        }
        tx.Commit();
        return Back((purge?"Permanently deleted":bin?"Restored":"Moved to Recycle Bin")+" · "+batch.Count,true);
    }
}
