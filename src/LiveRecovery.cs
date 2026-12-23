using System.Security.AccessControl;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using MySqlConnector;
using static Store;

public static partial class Recovery {
    static bool Test=>!OperatingSystem.IsWindows()&&Environment.GetEnvironmentVariable("IMGR_TEST")=="1";
    static string WebVault=>Test?Path.Combine(Path.GetTempPath(),"imgr18"):Vault;
    static string ConfigRoot=>Test?Path.Combine(WebVault,"config"):Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),"InfraManager");
    static string Before=>Path.Combine(WebVault,"BeforeRestore");
    static string Keys=>Path.Combine(ConfigRoot,"keys");
    static void GrantArchive(string path){
        if(!OperatingSystem.IsWindows())return;
        var file=new FileInfo(path);
        Check(!file.Attributes.HasFlag(FileAttributes.ReparsePoint));
        var acl=file.GetAccessControl();
        acl.SetAccessRule(new FileSystemAccessRule(@"IIS APPPOOL\InfraManager",FileSystemRights.Read,AccessControlType.Allow));
        file.SetAccessControl(acl);
    }
    static bool ValidName(string s)=>Regex.IsMatch(s,@"\A(?:Daily|Manual|Before)-[0-9]{8}-[0-9]{17}\.imgr\z");
    public static string[] Archives(){
        var history=Path.Combine(Status,"history");
        var items=File.Exists(history)?File.ReadAllLines(history).Where(x=>ValidName(x.Split(' ')[0])):Enumerable.Empty<string>();
        var extra=Directory.Exists(Before)?new DirectoryInfo(Before).GetFiles("Before-*.imgr").Where(x=>ValidName(x.Name)).OrderByDescending(x=>x.Name).Select(x=>$"{x.Name}   ·   {x.Length:N0} bytes"):Enumerable.Empty<string>();
        return extra.Concat(items).ToArray();
    }
    static string Resolve(string name){
        Check(ValidName(name)&&Archives().Any(x=>x.Split(' ')[0]==name));
        string path=Path.Combine(name.StartsWith("Before-")?Before:WebVault,name);
        Check(!File.GetAttributes(path).HasFlag(FileAttributes.ReparsePoint));return path;
    }
    public static string Inspect(string name,string pass){
        string path=Resolve(name);
        using var pin=File.OpenRead(path);
        ReadArchive(path,pass);
        return Convert.ToHexString(SHA256.HashData(pin));
    }
    public static void Replace(MySqlConnection db,string actor,string name,string pass,string digest){
        string path=Resolve(name);
        using var pin=File.OpenRead(path);
        Check(Convert.ToHexString(SHA256.HashData(pin))==digest);
        ReadArchive(path,pass);
        Check(Directory.Exists(Before));
        Check(Convert.ToInt32(Cmd(db,"SELECT COUNT(*) FROM information_schema.TABLES WHERE TABLE_SCHEMA=DATABASE() AND ENGINE='InnoDB' AND TABLE_NAME IN ('imgr_users','imgr_renewals','imgr_events','imgr_servers','imgr_server_files','imgr_assets','imgr_asset_files')").ExecuteScalar())==Tables.Length);
        using var tx=db.BeginTransaction(System.Data.IsolationLevel.RepeatableRead);
        string safety=Path.Combine(Before,$"Before-{DateTime.UtcNow:yyyyMMdd}-{DateTime.UtcNow:yyyyMMddHHmmssfff}.imgr");
        try{
            Snapshot(db,Keys,safety+".partial",pass,tx);
            ReadArchive(safety+".partial",pass);
            File.Move(safety+".partial",safety);
        }finally{File.Delete(safety+".partial");}
        ReadArchive(path,pass,db,Keys,tx);
        using var log=new MySqlCommand("INSERT INTO imgr_events(actor,action_name) VALUES(@a,@file),(@a,'Backup restored')",db,tx);
        log.Parameters.AddWithValue("@a",actor);
        log.Parameters.AddWithValue("@file","Restore "+name);
        Check(log.ExecuteNonQuery()==2);
        tx.Commit();
    }
}
