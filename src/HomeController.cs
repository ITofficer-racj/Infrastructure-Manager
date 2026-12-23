using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using System.Security.Claims;
using MySqlConnector;
using static Store;

public record Entry(int Id,string Title,string Category,DateOnly Due,int Version,string? AssetKind=null);
public record Member(int Id,string Login,string Role,bool Active,string Last);
[Authorize]
public class HomeController(Store store):Controller {
    public static readonly string[] Types=["Software","Email","Hosting","Domain","Cloud","SSL","Warranty","Support","Other"];
    public static DateOnly Today=>DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeBySystemTimeZoneId(DateTime.UtcNow,"UTC"));
    string Me=>User.Identity!.Name!;
    IActionResult Back(string note,string path="/"){TempData["note"]=note;return Redirect(path);}


    [AllowAnonymous,HttpGet("/login")]
    public IActionResult Login()=>User.Identity!.IsAuthenticated?Redirect("/dashboard"):View();
    [AllowAnonymous,HttpPost("/login")]
    public async Task<IActionResult> Login(string? login,string? password){
        if(!NameOK(login??"")||password==null||password.Length>128)return Back("Check your credentials or try again later.","/login");
        using var db=store.Open();
        using var cmd=Cmd(db,"SELECT id,login,hash_value,role_name,stamp FROM imgr_users WHERE login=@p0 AND archived=0 AND active=1 AND (locked_until IS NULL OR locked_until<=UTC_TIMESTAMP())",login!);
        using var r=cmd.ExecuteReader();
        if(!r.Read())return Back("Check your credentials or try again later.","/login");
        int id=r.GetInt32(0),stamp=r.GetInt32(4);
        string name=r.GetString(1),hash=r.GetString(2),role=r.GetString(3);
        r.Close();
        if(Hasher.VerifyHashedPassword(name,hash,password)==Microsoft.AspNetCore.Identity.PasswordVerificationResult.Failed){
            Cmd(db,"UPDATE imgr_users SET locked_until=IF(failures>=4,UTC_TIMESTAMP()+INTERVAL 15 MINUTE,NULL), failures=MOD(failures+1,5) WHERE id=@p0 AND stamp=@p1 AND (locked_until IS NULL OR locked_until<=UTC_TIMESTAMP())",id,stamp).ExecuteNonQuery();
            Cmd(db,"INSERT INTO imgr_events(actor,action_name,subject_id) VALUES (@p0,'Login failed',@p1)",name,id).ExecuteNonQuery();
            return Back("Check your credentials or try again later.","/login");
        }
        if(Cmd(db,"UPDATE imgr_users SET failures=0,locked_until=NULL,last_login=UTC_TIMESTAMP() WHERE id=@p0 AND stamp=@p1 AND active=1 AND (locked_until IS NULL OR locked_until<=UTC_TIMESTAMP())",id,stamp).ExecuteNonQuery()!=1)return Redirect("/login");
        await HttpContext.SignInAsync("imgr",new ClaimsPrincipal(new ClaimsIdentity(new[]{new Claim(ClaimTypes.Name,name),new Claim(ClaimTypes.Role,role),new Claim("uid",id.ToString()),new Claim("stamp",stamp.ToString())},"imgr")));
        return Redirect("/dashboard");
    }
    [HttpPost("/logout")]
    public async Task<IActionResult> Logout(){await HttpContext.SignOutAsync("imgr");return Redirect("/login");}
    [HttpGet("/")]
    public IActionResult Index(){
        using var db=store.Open();
        return View(Renewals(db,Inventory.Read(db),Asset.Read(db)));
    }
    internal static List<Entry> Renewals(MySqlConnection db,List<Server> servers,List<Asset> assets){
        using var r=Cmd(db,"SELECT id,title,category,due,version_no FROM imgr_renewals WHERE archived=0 ORDER BY due,id").ExecuteReader();
        var items=new List<Entry>();
        while(r.Read())items.Add(new(r.GetInt32(0),r.GetString(1),r.GetString(2),DateOnly.FromDateTime(r.GetDateTime(3)),r.GetInt32(4)));
        r.Close(); Inventory.Alerts(db,items,servers); Asset.Alerts(db,items,assets);
        return items;
    }
    [Authorize(Roles="Admin"),HttpPost("/renewal")]
    public IActionResult Save(int id,int version,string? title,string? category,string? due){
        if(string.IsNullOrWhiteSpace(title)||title.Length>150||!Types.Contains(category)||!DateOnly.TryParseExact(due,"yyyy-MM-dd",out var d)||d.Year<1000||!ModelState.IsValid)return BadRequest("Check the name, type and date.");
        using var db=store.Open();
        using var write=new VerifiedSave(db,Me);
        var name=title.Trim();var date=d.ToDateTime(TimeOnly.MinValue);
        var adding=id==0;
        if(adding){
            using var c=write.Query("INSERT INTO imgr_renewals(title,category,due) VALUES (@p0,@p1,@p2)",name,category!,date);
            c.ExecuteNonQuery();id=(int)c.LastInsertedId;
        }else{
            using var c=write.Query("UPDATE imgr_renewals SET title=@p0,category=@p1,due=@p2,version_no=version_no+1 WHERE id=@p3 AND archived=0 AND version_no=@p4",name,category!,date,id,version);
            if(c.ExecuteNonQuery()!=1)return Conflict();
        }
        using(var r=write.Query("SELECT title,category,due FROM imgr_renewals WHERE id=@p0",id).ExecuteReader()){
            if(!r.Read()||r.GetString(0)!=name||r.GetString(1)!=category||r.GetDateTime(2)!=date)return StatusCode(500);
        }
        write.Commit(adding?"Added reminder":"Updated reminder",id);
        return Json(new{saved=true,id});
    }
    [Authorize(Roles="Admin"),HttpGet("/users")]
    public IActionResult Users(){
        using var db=store.Open();using var r=Cmd(db,"SELECT id,login,role_name,active,last_login FROM imgr_users WHERE archived=0 ORDER BY login").ExecuteReader();
        var users=new List<Member>();
        while(r.Read())users.Add(new(r.GetInt32(0),r.GetString(1),r.GetString(2),r.GetBoolean(3),r.IsDBNull(4)?"Never":r.GetDateTime(4).ToString("dd/MM/yyyy HH:mm")));
        return View(users);
    }
    [Authorize(Roles="Admin"),HttpPost("/users")]
    public IActionResult UserEdit(int id,string? login,string? role,string? password,bool active){
        if(!ModelState.IsValid || !NameOK(login??"") || role is not ("Admin" or "Report") || ((id==0||password!=null)&&!Valid(login!,password??"")))return BadRequest("Check username, role and password length.");
        using var db=store.Open();
        var hash=password==null?"":Hash(login!,password);
        var adding=id==0;
        using var write=new VerifiedSave(db,Me);
        try {
            if(adding){
                active=true;
                using var c=write.Query("INSERT INTO imgr_users(login,role_name,hash_value) VALUES(@p0,@p1,@p2)",login!,role,hash);
                c.ExecuteNonQuery();id=(int)c.LastInsertedId;
            }else{
                using var c=write.Query("UPDATE imgr_users SET role_name=@p0,active=@p1,hash_value=IF(@p2='',hash_value,@p2),stamp=stamp+1,failures=0,locked_until=NULL WHERE id=@p3 AND login=@p4 AND archived=0 AND login<>@p5",role,active,hash,id,login!,Me);
                if(c.ExecuteNonQuery()!=1)return BadRequest("Cannot update this account.");
            }
        }catch(MySqlException ex)when(ex.Number==1062){return BadRequest("Username already exists.");}
        using(var r=write.Query("SELECT login,role_name,active,hash_value FROM imgr_users WHERE id=@p0",id).ExecuteReader()){
            if(!r.Read()||r.GetString(0)!=login||r.GetString(1)!=role||r.GetBoolean(2)!=active||hash!=""&&r.GetString(3)!=hash)return StatusCode(500);
        }
        write.Commit(adding?"Created user":"Updated user",id);
        return Json(new{saved=true,id});
    }
}
