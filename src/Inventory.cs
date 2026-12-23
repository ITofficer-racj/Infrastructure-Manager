using MySqlConnector;
using System.Text.Json;
using static Store;

public class Item {
    public string Key {get;set;} = "";
    public Dictionary<string,string> Values {get;set;}=new();
    public string Get(string field)=>Values.GetValueOrDefault(field)??"";
}
public class Inventory:Dictionary<string,List<Item>> {
    public const string Warranty="|Under warranty:check|Warranty expiry:date";
    public static readonly Dictionary<string,string> Fields=new(){
        ["Overview"]="Server name|Type:Physical,VM|Host:host|IP address|Operating system|Roles:roles|Local admin username|Local admin password:secret|Location|Cabinet|Notes:long"+Warranty,
        ["Hardware"]="Manufacturer|Model|Serial number|Service tag|CPU model|CPU quantity|CPU cores|Logical processors|vCPU|RAM (GB)|iDRAC IP|iDRAC username|iDRAC password:secret",
        ["Components"]="Component|Model|Serial number|Capacity|Notes:long"+Warranty,
        ["Disks"]="Disk name|Type|Capacity (GB)|Interface|RAID|Virtual disk path|Serial number|Notes:long"+Warranty,
        ["Network"]="Port or adapter|Speed|MAC address|IP address|Connected switch|Switch port|Virtual switch|Notes:long"+Warranty,
        ["Applications"]="Name|Version|Description|Port|Access URL|Installation path|Notes:long",
        ["SQL instances"]="Instance name|Engine|Version|Port|Notes:long",
        ["Databases"]="Database name|Instance:SQL instances|Size (GB)|Recovery model|Notes:long",
        ["IIS sites"]="Site name|Application name|Description|Physical path|Application pool|Framework|Framework version|Vendor|Access URL|Notes:long",
        ["Bindings"]="Name|Site:IIS sites|Hostname|IP address|Port|Protocol|Certificate|SSL expiry:date",
        ["Database links"]="Application or site:app|Database:database|Notes:long",
        ["Accounts"]="Account type|Assigned to:target|Username|Password:secret|Permission|Authentication type|Notes:long",
        ["Backup"]="Job name|Enabled:Yes,No|Software|Backup type|Schedule|Destination|Retention|Backup copy:Yes,No|Secondary destination|Notes:long",
        ["Replication"]="Enabled:Yes,No|Replica host:host|Replica VM name|Frequency:30 seconds,5 minutes,15 minutes|Recovery points|Authentication:Kerberos,Certificate|Port|Replica storage path|Extended replication:Yes,No|Extended host:host|Notes:long",
        ["Licenses"]="Product|Version|Edition|Type|Product key:secret|Application:app|Purchase date:date|Perpetual:check|License expiry:date|Support expiry:date|Quantity|Supplier|Cost|Notes:long",
        ["Shared licenses"]="License:license|Application:app|Notes:long",
        ["Maintenance"]="Fault|Maintenance date:date|Work performed:long|Replaced parts|Provider|Cost|Covered by warranty:check|Notes:long"
    };
    public static readonly HashSet<string> Single=["Overview","Hardware","Replication"];
    public static IEnumerable<(string Name,string Kind)> Definitions(string key)=>Fields[key].Split('|').Select(x=>(x.Split(':')[0],x.Split(':').ElementAtOrDefault(1)??""));
    public IEnumerable<Item> Rows(string key)=>this.GetValueOrDefault(key)??new List<Item>();
    public string Get(string field)=>Rows("Overview").FirstOrDefault()?.Get(field)??"";
    // Strip copy/paste direction and zero-width marks only in network identifiers.
    static readonly System.Text.RegularExpressions.Regex Invisible=new(@"[\u061C\u200B-\u200F\u202A-\u202E\u2060\u2066-\u2069\uFEFF]");
    public static string CleanAddress(string value)=>Invisible.Replace(value,"").Trim();
    static readonly HashSet<string> AddressFields=[
        "MAC address","LAN MAC address","WAN MAC address","IP address","Old IP address",
        "Camera IP","Controller IP","Management IP","Server IP","Printer IP","iDRAC IP",
        "LAN IP","LAN IP address 2","WAN IP","WAN IP address","DHCP start IP","DHCP end IP"
    ];
    public static Inventory Load(string json){
        var data=JsonSerializer.Deserialize<Inventory>(json);
        if(data is null)return null!;
        foreach(var rows in data.Values){
            if(rows is null)continue;
            foreach(var row in rows){
                if(row?.Values is not {} fields)continue;
                foreach(var (key,value) in fields)
                    if(value!=null&&AddressFields.Contains(key))fields[key]=CleanAddress(value);
            }
        }
        return data;
    }
    public static List<Server> Read(MySqlConnection db){
        using var c=Cmd(db,"SELECT id,version_no,body,archived FROM imgr_servers ORDER BY id");
        using var r=c.ExecuteReader();var list=new List<Server>();
        while(r.Read())list.Add(new(r.GetInt32(0),r.GetInt32(1),Load(r.GetString(2)),r.GetBoolean(3)));
        return list;
    }
    public static void Alerts(MySqlConnection db,List<Entry> items,List<Server>? snapshot=null){
        foreach(var s in (snapshot??Read(db)).Where(s=>!s.Archived))
        foreach(var pair in s.Data)
        foreach(var row in pair.Value)
        foreach(var field in new[]{"Warranty expiry","SSL expiry","License expiry","Support expiry"}){
            if(field=="Warranty expiry"&&row.Get("Under warranty")!="yes"||field=="License expiry"&&row.Get("Perpetual")=="yes")continue;
            if(!DateOnly.TryParseExact(row.Get(field),"yyyy-MM-dd",out var date))continue;
            var name=row.Get(Definitions(pair.Key).First().Name);
            items.Add(new(-s.Id,s.Label+(pair.Key=="Overview"?"":" · "+(name==""?pair.Key:name)),field,date,0));
        }
        items.Sort((a,b)=>a.Due.CompareTo(b.Due));
    }
}
public record Server(int Id,int Version,Inventory Data,bool Archived){
    public string Label=>Data.Get("Server name")==""?"Server #"+Id:Data.Get("Server name");
}
