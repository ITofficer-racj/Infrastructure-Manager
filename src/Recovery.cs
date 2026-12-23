using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Xml.Linq;
using System.Globalization;
using Microsoft.AspNetCore.DataProtection.XmlEncryption;
using Microsoft.Extensions.Logging.Abstractions;
using MySqlConnector;
using static Store;

// The worker owns the vault. IIS may read specific encrypted archives, never the recovery password.
public static partial class Recovery {
    public const string Vault=@"C:\InfraManager-Backups";
    public static string Status=>Path.Combine(ConfigRoot,"backup-status");
    static readonly string[] Tables=["imgr_users","imgr_renewals","imgr_servers","imgr_server_files","imgr_assets","imgr_asset_files","imgr_events"];
    static string Ask(string name){Console.Write(name+": ");return Secret();}
    static void Check(bool ok){if(!ok)throw new InvalidDataException();}
    sealed class Frames:IDisposable {
        readonly Stream io;
        readonly AesGcm cipher;
        long index;
        public Frames(Stream file,string pass,bool write){
            io=file;
            byte[] salt=new byte[32];
            if(write){RandomNumberGenerator.Fill(salt);io.Write(salt);}else io.ReadExactly(salt);
            byte[] key=Rfc2898DeriveBytes.Pbkdf2(pass,salt,600000,HashAlgorithmName.SHA256,32);
            cipher=new AesGcm(key,16);CryptographicOperations.ZeroMemory(key);
        }
        byte[] Next(){
            byte[] nonce=new byte[12];
            System.Buffers.Binary.BinaryPrimitives.WriteInt64BigEndian(nonce.AsSpan(4),checked(++index));
            return nonce;
        }
        public void Put(string[]? record){
            var plain=JsonSerializer.SerializeToUtf8Bytes(record);
            Check(plain.Length<=64000000);
            byte[] encrypted=new byte[plain.Length],tag=new byte[16];
            cipher.Encrypt(Next(),plain,encrypted,tag);
            io.Write(BitConverter.GetBytes(plain.Length));io.Write(tag);io.Write(encrypted);
        }
        public string[]? Get(){
            byte[] size=new byte[4],tag=new byte[16];io.ReadExactly(size);
            int n=BitConverter.ToInt32(size);Check(n is >0 and <=64000000);
            byte[] encrypted=new byte[n],plain=new byte[n];io.ReadExactly(tag);io.ReadExactly(encrypted);
            cipher.Decrypt(Next(),encrypted,tag,plain);
            return JsonSerializer.Deserialize<string[]>(plain);
        }
        public void Dispose()=>cipher.Dispose();
    }
    static string ConvertKey(string xml,bool export){
        var root=XElement.Parse(xml,LoadOptions.PreserveWhitespace);
        Check(root.Name.LocalName is "key" or "revocation");
        if(OperatingSystem.IsWindows()&&root.Name.LocalName=="key"){
            var outer=root.Descendants().Single(x=>x.Name.LocalName=="encryptedSecret");
            var inner=outer.Elements().Single();
            if(export){
                var clear=new DpapiXmlDecryptor().Decrypt(inner);
                inner.ReplaceWith(new XElement("portable",Convert.ToBase64String(Encoding.UTF8.GetBytes(clear.ToString(SaveOptions.DisableFormatting)))));
            }else{
                Check(inner.Name=="portable");
                var clear=XElement.Parse(Encoding.UTF8.GetString(Convert.FromBase64String(inner.Value)),LoadOptions.PreserveWhitespace);
                var wrapped=new DpapiXmlEncryptor(true,NullLoggerFactory.Instance).Encrypt(clear);
                Check(XNode.DeepEquals(clear,new DpapiXmlDecryptor().Decrypt(wrapped.EncryptedElement)));
                inner.ReplaceWith(wrapped.EncryptedElement);
            }
        }
        return root.ToString(SaveOptions.DisableFormatting);
    }
    static string[] Columns(MySqlDataReader r)=>Enumerable.Range(0,r.FieldCount).Select(r.GetName).ToArray();
    static void Snapshot(MySqlConnection db,string keys,string path,string pass,MySqlTransaction? live=null){
        using var file=new FileStream(path,FileMode.CreateNew,FileAccess.Write,FileShare.None);
        using var f=new Frames(file,pass,true);
        f.Put(["IMGR18",DateTime.UtcNow.ToString("O")]);
        using var owned=live==null?db.BeginTransaction(System.Data.IsolationLevel.RepeatableRead):null;
        var tx=live??owned!;
        foreach(var t in Tables){
            using var cmd=new MySqlCommand($"SELECT * FROM {t} ORDER BY id"+(live==null?"":" FOR UPDATE"),db,tx);
            using var reader=cmd.ExecuteReader();
            var cols=Columns(reader);f.Put([t,..cols]);
            while(reader.Read()){
                string[] data=new string[cols.Length];
                for(int i=0;i<data.Length;i++)data[i]=reader.GetValue(i) switch{
                    DBNull=>null!,byte[] b=>Convert.ToBase64String(b),DateTime dt=>dt.ToString("yyyy-MM-dd HH:mm:ss",CultureInfo.InvariantCulture),
                    bool b=>b?"1":"0",var v=>Convert.ToString(v,CultureInfo.InvariantCulture)!
                };
                f.Put(data);
            }
            f.Put(null);
        }
        owned?.Commit();
        int count=0;
        foreach(var key in Directory.GetFiles(keys,"*.xml")){
            if(Path.GetFileName(key).StartsWith("key-"))count++;
            f.Put([Path.GetFileName(key),ConvertKey(File.ReadAllText(key),true)]);
        }
        Check(count>0);f.Put(null);f.Put(["END"]);file.Flush(true);
    }
    static void ReadArchive(string path,string pass,MySqlConnection? db=null,string? keys=null,MySqlTransaction? live=null){
        using var file=File.OpenRead(path);
        using var f=new Frames(file,pass,false);
        Check(f.Get() is ["IMGR18",_]);
        using var owned=live==null?db?.BeginTransaction():null;
        var tx=live??owned;
        if(live!=null){
            foreach(var name in Tables.Reverse().Where(x=>x!="imgr_events")){
                using var clear=new MySqlCommand($"DELETE FROM {name}",db,tx);
                clear.ExecuteNonQuery();
            }
        }
        foreach(var t in Tables){
            var header=f.Get()!;Check(header[0]==t);var cols=header[1..];
            bool skip=live!=null&&t=="imgr_events";
            using var insert=db==null||skip?null:new MySqlCommand("",db,tx);
            if(db!=null&&!skip){
                using var check=new MySqlCommand($"SELECT * FROM {t} LIMIT 1",db,tx);
                using var reader=check.ExecuteReader();
                Check(!reader.Read()&&cols.SequenceEqual(Columns(reader)));
                insert!.CommandText=$"INSERT INTO {t} ("+string.Join(",",cols.Select(x=>"`"+x+"`"))+") VALUES ("+string.Join(",",cols.Select((_,i)=>"@p"+i))+")";
            }
            int count=0;
            while(f.Get() is {} row){
                Check(row.Length==cols.Length);
                if(insert==null)continue;
                insert.Parameters.Clear();
                for(int i=0;i<row.Length;i++){
                    object val=row[i] is null?DBNull.Value:cols[i]=="content"?Convert.FromBase64String(row[i]):row[i];
                    if(t=="imgr_users"&&cols[i]=="stamp")val=RandomNumberGenerator.GetInt32(1000000,int.MaxValue-1000000);
                    insert.Parameters.AddWithValue("@p"+i,val);
                }
                Check(insert.ExecuteNonQuery()==1);count++;
            }
            if(live!=null&&!skip){
                using var verify=new MySqlCommand($"SELECT COUNT(*) FROM {t}",db,tx);
                Check(Convert.ToInt64(verify.ExecuteScalar())==count);
            }
        }
        var keyFiles=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
        while(f.Get() is {} record){
            Check(record.Length==2&&System.Text.RegularExpressions.Regex.IsMatch(record[0],@"^(key|revocation)-[a-zA-Z0-9_.-]+\.xml$"));
            keyFiles.Add(record[0],ConvertKey(record[1],false));
        }
        Check(keyFiles.Keys.Any(x=>x.StartsWith("key-"))&&f.Get() is ["END"]&&file.Position==file.Length);
        if(db==null)return;
        foreach(var pair in keyFiles){
            string dst=Path.Combine(keys!,pair.Key);
            if(live!=null)Check(File.Exists(dst));
            if(File.Exists(dst))Check(ConvertKey(File.ReadAllText(dst),true)==ConvertKey(pair.Value,true));
            else {using var outFile=new FileStream(dst,FileMode.CreateNew);outFile.Write(Encoding.UTF8.GetBytes(pair.Value));}
        }
        if(live!=null){
            using var admin=new MySqlCommand("SELECT 1 FROM imgr_users WHERE role_name='Admin' AND active=1 AND archived=0 AND (locked_until IS NULL OR locked_until<=UTC_TIMESTAMP()) LIMIT 1",db,tx);
            Check(admin.ExecuteScalar()!=null);
            return;
        }
        using var audit=new MySqlCommand("INSERT INTO imgr_events(actor,action_name) VALUES('Recovery','Backup restored')",db,tx);
        audit.ExecuteNonQuery();tx!.Commit();
    }
    static byte[] Local(byte[] input,bool seal){
        if(!OperatingSystem.IsWindows()){
            Check(Environment.GetEnvironmentVariable("IMGR_TEST")=="1");return input;
        }
        return seal?ProtectedData.Protect(input,null,DataProtectionScope.LocalMachine):ProtectedData.Unprotect(input,null,DataProtectionScope.LocalMachine);
    }
    public static int Run(string[] args,string root){
        bool test=!OperatingSystem.IsWindows()&&Environment.GetEnvironmentVariable("IMGR_TEST")=="1";
        string vault=test?Path.Combine(Path.GetTempPath(),"imgr18"):Vault;
        if(test)root=Path.Combine(vault,"config");
        string status=test?Path.Combine(root,"backup-status"):Status;
        string keys=Path.Combine(root,"keys"),secret=Path.Combine(vault,"recovery.bin"),mode=args[0];
        string stage="opening configuration";
        bool worker=mode is "--imgr-tick" or "--imgr-now" or "--imgr-access";
        void Mark(string name,string value){
            var p=Path.Combine(status,name);File.WriteAllText(p+".tmp",value);File.Move(p+".tmp",p,true);
        }
        try{
            if(mode=="--imgr-setup"){
                stage="creating recovery password (minimum 20 characters, matching confirmation, new installation only)";
                var word=Ask("New backup recovery password");Check(word.Length>=20&&!string.IsNullOrWhiteSpace(word)&&word==Ask("Confirm recovery password"));
                using var dst=new FileStream(secret,FileMode.CreateNew);dst.Write(Local(Encoding.UTF8.GetBytes(word),true));return 0;
            }
            if(mode=="--imgr-verify"){
                stage="checking recovery password and archive";
                ReadArchive(args[1],Ask("Recovery password"));Console.WriteLine("Archive authenticated and complete.");return 0;
            }
            Check(worker||mode=="--imgr-restore");
            using var gate=new FileStream(Path.Combine(vault,"worker.lock"),FileMode.OpenOrCreate,FileAccess.ReadWrite,FileShare.None);
            if(mode=="--imgr-access"){
                foreach(var archive in Directory.GetFiles(vault,"*.imgr"))GrantArchive(archive);
                return 0;
            }
            var dbFile=Path.Combine(root,"database.bin");
            bool provision=!worker&&!File.Exists(dbFile);
            string password=provision?Ask("Target MySQL application password"):Encoding.UTF8.GetString(Local(File.ReadAllBytes(dbFile),false));
            using var db=new Store(new MySqlConnectionStringBuilder{Server="127.0.0.1",Port=test?33306u:3306u,Database="infra_manager",UserID="infra_app",Password=password,SslMode=MySqlSslMode.Required,ConnectionTimeout=5}.ConnectionString).Open();
            if(!worker){
                stage="restoring (check password, schema, keys and empty target)";
                var pass=Ask("Recovery password");
                ReadArchive(args[1],pass);
                Console.WriteLine("Offline recovery into EMPTY infra_manager. Type RESTORE to proceed.");
                Check(Console.ReadLine()=="RESTORE");
                Directory.CreateDirectory(keys);
                if(provision){using var config=new FileStream(dbFile,FileMode.CreateNew);config.Write(Local(Encoding.UTF8.GetBytes(password),true));}
                ReadArchive(args[1],pass,db,keys);
                Console.WriteLine("Restored. Verify credentials and attachments before going live.");return 0;
            }
            var now=TimeZoneInfo.ConvertTimeBySystemTimeZoneId(DateTime.UtcNow,"UTC");
            var day=now.AddHours(-2).ToString("yyyyMMdd",CultureInfo.InvariantCulture);
            bool daily=!Directory.EnumerateFiles(vault,"Daily-"+day+"-*.imgr").Any();
            bool pending=Cmd(db,"SELECT action_name FROM imgr_events WHERE action_name IN ('Backup requested','Backup completed','Backup restored') ORDER BY id DESC LIMIT 1").ExecuteScalar() as string=="Backup requested";
            Mark("heartbeat","OK");
            if(mode=="--imgr-tick"&&!pending&&!daily)return 0;
            if(mode=="--imgr-tick"&&File.GetLastWriteTimeUtc(Path.Combine(status,"attempt"))>DateTime.UtcNow.AddMinutes(-10)&&File.Exists(Path.Combine(status,"failure")))return 0;
            Mark("attempt","Running");
            var recovery=Encoding.UTF8.GetString(Local(File.ReadAllBytes(secret),false));
            var name=(daily?"Daily-"+day:"Manual-"+now.ToString("yyyyMMdd"))+"-"+DateTime.UtcNow.ToString("yyyyMMddHHmmssfff")+".imgr";
            var path=Path.Combine(vault,name);
            stage="writing or verifying snapshot";
            try{
                Snapshot(db,keys,path+".partial",recovery);
                ReadArchive(path+".partial",recovery);
                File.Move(path+".partial",path);GrantArchive(path);
            }finally{File.Delete(path+".partial");}
            stage="recording success and rotating daily copies";
            Cmd(db,"INSERT INTO imgr_events(actor,action_name) VALUES('Scheduler','Backup completed')").ExecuteNonQuery();
            foreach(var old in Directory.GetFiles(vault,"Daily-*.imgr").Where(x=>System.Text.RegularExpressions.Regex.IsMatch(Path.GetFileName(x),@"^Daily-\d{8}-\d{17}\.imgr$")).OrderDescending().Skip(30))File.Delete(old);
            Mark("history",string.Join("\n",new DirectoryInfo(vault).GetFiles("*.imgr").OrderByDescending(x=>x.LastWriteTimeUtc).Select(x=>$"{x.Name}   ·   {x.Length:N0} bytes")));
            File.Delete(Path.Combine(status,"failure"));
            Console.WriteLine("Verified "+name);return 0;
        }catch(Exception e){
            string message="Failed while "+stage+" ("+e.GetType().Name+").";
            Console.Error.WriteLine(message);
            if(worker)try{Mark("failure",message);}catch{}
            return 1;
        }
    }
    public static string Warning(){
        try{
            var failure=Path.Combine(Status,"failure");
            if(File.Exists(failure))return File.ReadAllText(failure);
            if(File.GetLastWriteTimeUtc(Path.Combine(Status,"heartbeat"))<DateTime.UtcNow.AddMinutes(-10))return "Backup worker offline or not configured.";
            if(File.GetLastWriteTimeUtc(Path.Combine(Status,"history"))<DateTime.UtcNow.AddHours(-26))return "No recent verified backup.";
            return "";
        }catch{return "Backup status unavailable.";}
    }
}
