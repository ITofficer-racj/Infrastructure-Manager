using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.DataProtection;
using MySqlConnector;

var init=args.Contains("--init");
var root=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),"InfraManager");
var file=Path.Combine(root,"database.bin");
if(args.Length>0 && args[0].StartsWith("--imgr-")){Environment.ExitCode=Recovery.Run(args,root);return;}
string password;
uint port=3306;
if (OperatingSystem.IsWindows()){
    if(init && !File.Exists(file)){
        Console.Write("MySQL application password: ");
        password=Store.Secret();
        if(password.Length==0) return;
    } else password=Encoding.UTF8.GetString(ProtectedData.Unprotect(File.ReadAllBytes(file),null,DataProtectionScope.LocalMachine));
} else {
    if(Environment.GetEnvironmentVariable("IMGR_TEST")!="1") throw new Exception("Windows deployment required.");
    password=Environment.GetEnvironmentVariable("IMGR_DB")!;
    port=33306;
}
var store=new Store(new MySqlConnectionStringBuilder{Server="127.0.0.1",Port=port,Database="infra_manager",UserID="infra_app",Password=password,SslMode=MySqlSslMode.Required,ConnectionTimeout=5}.ConnectionString);
if(init){
    using var db=store.Open();
    var count=Store.Cmd(db,"SELECT COUNT(*) FROM imgr_users").ExecuteScalar();
    if(Convert.ToInt32(count)!=0){Console.WriteLine("Setup closed. Users already exist.");return;}
    Console.Write("First admin username: ");
    var login=Console.ReadLine()??"";
    Console.Write("New admin password (14-128 characters): ");
    var pass=Store.Secret();
    Console.Write("Confirm password: ");
    if(Store.Secret()!=pass || !Store.Valid(login,pass)){Console.WriteLine("Check username, password length and confirmation.");return;}
    if(OperatingSystem.IsWindows()&&!File.Exists(file))
        File.WriteAllBytes(file,ProtectedData.Protect(Encoding.UTF8.GetBytes(password),null,DataProtectionScope.LocalMachine));
    Store.Cmd(db,"INSERT INTO imgr_users(id,login,hash_value,role_name) VALUES(1,@p0,@p1,'Admin')",login,Store.Hash(login,pass)).ExecuteNonQuery();
    Console.WriteLine("Admin created. Setup closed.");return;
}
var builder=WebApplication.CreateBuilder(args);
builder.Services.AddSingleton(store);
builder.Services.AddMemoryCache();
if(OperatingSystem.IsWindows())builder.Services.AddDataProtection().SetApplicationName("InfraManager.Web").PersistKeysToFileSystem(new DirectoryInfo(Path.Combine(root,"keys"))).ProtectKeysWithDpapi(true);
builder.Services.AddControllersWithViews(o=>o.Filters.Add(new AutoValidateAntiforgeryTokenAttribute()));
builder.Services.AddAuthentication("imgr").AddCookie("imgr",o=>{
    o.Cookie.Name="__Host-InfraSession";o.Cookie.SecurePolicy=CookieSecurePolicy.Always;o.Cookie.SameSite=SameSiteMode.Strict;
    o.LoginPath="/login";o.ExpireTimeSpan=TimeSpan.FromMinutes(20);o.SlidingExpiration=true;
    o.Events.OnRedirectToAccessDenied=c=>{c.Response.StatusCode=403;return Task.CompletedTask;};
    o.Events.OnValidatePrincipal=c=>{
        var u=c.Principal!;
        using var db=store.Open();
        if(Store.Cmd(db,"SELECT 1 FROM imgr_users WHERE login=@p0 AND archived=0 AND active=1 AND stamp=@p1 AND role_name=@p2 AND id=@p3",u.Identity!.Name!,u.FindFirst("stamp")!.Value,u.IsInRole("Admin")?"Admin":"Report",u.FindFirst("uid")?.Value??"0").ExecuteScalar()==null)c.RejectPrincipal();
        return Task.CompletedTask;
    };
});
var app=builder.Build();
app.UseExceptionHandler(e=>e.Run(async c=>{c.Response.StatusCode=500;await c.Response.WriteAsync("Request failed. Check the service and database.");}));
app.Use(async(c,next)=>{
    if(!c.Request.IsHttps){c.Response.StatusCode=403;return;}
    c.Response.Headers["Cache-Control"]="no-store";
    c.Response.Headers["Content-Security-Policy"]="default-src 'self'; frame-ancestors 'none'; base-uri 'none'; form-action 'self'";
    c.Response.Headers["X-Content-Type-Options"]="nosniff";
    await next();
});
app.UseStaticFiles();app.UseRouting();
// Do not let a write authorized against pre-restore accounts run after the cutover.
var writes=new SemaphoreSlim(1,1);
app.Use(async (ctx,next)=>{
    if(!HttpMethods.IsPost(ctx.Request.Method)){await next();return;}
    await writes.WaitAsync(ctx.RequestAborted);
    try{await next();}finally{writes.Release();}
});
app.UseAuthentication();app.UseAuthorization();app.MapControllers();app.Run();

public class Store(string connection){
    public MySqlConnection Open(){var db=new MySqlConnection(connection);db.Open();return db;}
    public static MySqlCommand Cmd(MySqlConnection db,string sql,params object[] args){
        var cmd=db.CreateCommand();cmd.CommandText=sql;
        for(int i=0;i<args.Length;i++)cmd.Parameters.AddWithValue("@p"+i,args[i]);
        return cmd;
    }
    public static string Secret(){
        if(Console.IsInputRedirected)return Console.ReadLine()??"";
        var s=new StringBuilder();
        while(true){var k=Console.ReadKey(true);if(k.Key==ConsoleKey.Enter)break;
            if(k.Key==ConsoleKey.Backspace){if(s.Length>0)s.Length--;}else if(!char.IsControl(k.KeyChar))s.Append(k.KeyChar);}
        Console.WriteLine();return s.ToString();
    }
    public static bool NameOK(string name)=>System.Text.RegularExpressions.Regex.IsMatch(name,@"\A[A-Za-z0-9._-]{3,64}\z");
    public static bool Valid(string name,string pass)=>NameOK(name)&&pass.Length is >=14 and <=128&&!string.IsNullOrWhiteSpace(pass);
    public static readonly Microsoft.AspNetCore.Identity.PasswordHasher<string> Hasher=new(Microsoft.Extensions.Options.Options.Create(new Microsoft.AspNetCore.Identity.PasswordHasherOptions{IterationCount=220000}));
    public static string Hash(string name,string pass)=>Hasher.HashPassword(name,pass);
}
