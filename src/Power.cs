using System.Globalization;
public static class Power {
    public static bool Target(string kind,string other)=>other is "pbx" or "firewalls" or "routers" or "switches" or "cameras" or "aps" or "recorders" or "nas" or "fingerprint"
        || other=="ups" && kind is ("racks" or "switches")
        || other=="pdus" && kind is ("racks" or "switches" or "ups");
    static int Number(string value)=>int.TryParse(value,NumberStyles.None,CultureInfo.InvariantCulture,out var n)?n:-1;
    public static (int Units,int Holes) Usage(Inventory data){
        var units=new HashSet<int>();
        int holes=0;
        foreach(var r in data.Rows("Equipment")){
            bool byHole=r.Get("Start hole")!="";
            var start=Number(r.Get(byHole?"Start hole":"Start U"));
            if(start<1)continue;
            var height=Math.Max(1,Number(r.Get(byHole?"Hole count":"Height (U)")));
            int first=byHole?start-1:(start-1)*3, length=byHole?height:height*3;
            for(int i=first;i<first+length&&i<384;i++)units.Add(i/3);
            holes+=length;
        }
        return (units.Count,holes);
    }
    public static string? Check(string kind,int id,Inventory body,List<Asset> all,List<Server> servers){
        var rack=kind=="racks";
        var section=rack?"Equipment":kind=="ups"?"Connected devices":"Outlets";
        var capacity=body.Get(rack?"Rack size (U)":"Outlet count");
        var max=capacity==""?(rack?128:1024):Number(capacity);
        if(max<1||max>(rack?128:1024))return rack?"Rack size must be 1–128 U.":"Enter 1–1024 outlets.";
        if(body.Get("Battery count")!=""&&Number(body.Get("Battery count"))<1)return "Check battery count.";
        var taken=new HashSet<int>();
        foreach(var row in body.Rows(section)){
            var device=row.Get("Device");
            if(device!=""&&!servers.Any(x=>"server-"+x.Id==device)&&!all.Any(x=>x.Id!=id&&Target(kind,x.Kind)&&"asset-"+x.Id==device))
                return "Check the linked device.";
            var start=row.Get(rack?"Start U":"Outlet number");
            var height=row.Get("Height (U)");
            bool byHole=rack&&(row.Get("Start hole")!=""||row.Get("Hole count")!="");
            if(byHole){
                if(start!=""||height!="")return "Use either U or holes on each row.";
                start=row.Get("Start hole");height=row.Get("Hole count");
            }
            if(start==""&&height=="")continue;
            var n=Number(start);
            var h=height==""?1:Number(height);
            var limit=byHole?max*3:max;
            if(n<1||n>limit||h<1||h>limit-n+1)return !rack?"Check outlet number and capacity.":byHole?$"Enter a hole range within 1–{limit}.":$"Enter U positions within 1–{max}. For individual holes choose Holes.";
            if(rack&&!byHole){n=(n-1)*3+1;h*=3;}
            for(int i=n;i<n+h;i++)if(!taken.Add(i))return rack?$"Overlap at hole {i} (U{(i-1)/3+1}).":"Outlet "+i+" is already assigned.";
        }
        return null;
    }
}
