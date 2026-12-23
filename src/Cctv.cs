using System.Globalization;

public static class Cctv {
    public static readonly string[] Rights=["Live","Playback","Export","PTZ"];
    static bool Whole(string text,out int value)=>int.TryParse(text,NumberStyles.None,CultureInfo.InvariantCulture,out value)&&value>0;
    public static string? Validate(Inventory body){
        var tb=body.Get("Total HDD (TB)");
        if(tb!=""&&(!decimal.TryParse(tb,NumberStyles.AllowDecimalPoint,CultureInfo.InvariantCulture,out var capacity)||capacity<=0))
            return "Enter a positive total HDD capacity in TB.";
        var total=body.Get("Total channels");
        if(total!=""&&!Whole(total,out _))return "Total channels must be a positive whole number.";
        if(body.Get("Recording days")!=""&&!Whole(body.Get("Recording days"),out _))return "Check recording days.";
        var numbers=new HashSet<int>();
        var keys=new HashSet<string>();
        foreach(var ch in body.Rows("Channels")){
            var number=ch.Get("Channel number");
            if(number!=""&&(!Whole(number,out int n)||!numbers.Add(n)||total!=""&&n>int.Parse(total)))
                return "Check channel numbers. Use unique positive numbers within recorder capacity.";
            if(ch.Get("Connection")=="Plug & Play"&&(ch.Get("Camera")!=""||ch.Get("Camera IP")!=""))
                return "Plug & Play channels do not use IP links.";
            if(ch.Get("Camera")!=""&&ch.Get("Camera IP")!="")return "Use the linked camera IP or a manual IP, not both.";
            keys.Add(ch.Key);
        }
        if(total!=""&&keys.Count>int.Parse(total))return "Channel count exceeds recorder capacity.";
        foreach(var drive in body.Rows("HDD & storage")){
            var qty=drive.Get("HDD quantity");var size=drive.Get("Capacity per drive (TB)");
            if(qty!=""&&!Whole(qty,out _))return "Check HDD quantity.";
            if(size!=""&&(!decimal.TryParse(size,NumberStyles.AllowDecimalPoint,CultureInfo.InvariantCulture,out var d)||d<=0))return "Enter a positive capacity in TB.";
        }
        foreach(var user in body.Rows("Users & permissions")){
            if(user.Get("Access") is not ("" or "Full" or "Custom"))return "Invalid access mode.";
            if(user.Get("Access")=="Full"&&Rights.Any(k=>user.Get(k)!="*"))return "Check full permissions.";
            foreach(var field in Rights){
                var grant=user.Get(field);
                if(grant==""||grant=="*")continue;
                if(grant.Split(',').Any(k=>!keys.Contains(k)))return "A permission refers to a removed channel.";
            }
        }
        return null;
    }
}
