using System.IO.Compression;
using System.Xml;
using System.Xml.Linq;

public static class DocumentFiles {
    public static bool Linkable(string kind)=>kind is "computers" or "printers" or "switches" or "firewalls" or "routers" or "nas" or "recorders" or "cameras" or "aps" or "controllers" or "pbx" or "racks" or "ups" or "fingerprint";
    public static bool ValidName(string name)=>name.Length is >0 and <=180&&name==name.Trim()&&
        !name.Any(c=>char.IsControl(c)||"<>:/\\|?*\"".Contains(c)||char.GetUnicodeCategory(c)==System.Globalization.UnicodeCategory.Format)&&
        Path.GetExtension(name).ToLowerInvariant() is ".pdf" or ".png" or ".jpg" or ".jpeg" or ".docx";
    public static bool Matches(string name,byte[] data){
        switch(Path.GetExtension(name).ToLowerInvariant()){
            case ".pdf":return data.AsSpan().StartsWith("%PDF-"u8)&&data.AsSpan(Math.Max(0,data.Length-1024)).IndexOf("%%EOF"u8)>=0;
            case ".png":return data.Length>32&&data.AsSpan().StartsWith(new byte[]{137,80,78,71,13,10,26,10})&&data.AsSpan(12,4).SequenceEqual("IHDR"u8);
            case ".jpg":case ".jpeg":return data.Length>4&&data[0]==255&&data[1]==216&&data[2]==255&&data[^2]==255&&data[^1]==217;
            case ".docx":break;
            default:return false;
        }
        try{
            using var zip=new ZipArchive(new MemoryStream(data),ZipArchiveMode.Read);
            long left=48*1024*1024;var names=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach(var entry in zip.Entries){
                var n=entry.FullName;
                if(names.Count>=1200||!names.Add(n)||n.Contains("..")||n.Contains('\\')||n.StartsWith('/')||n.Contains("vbaProject",StringComparison.OrdinalIgnoreCase)||n.StartsWith("word/embeddings/",StringComparison.OrdinalIgnoreCase)||n.StartsWith("word/activeX/",StringComparison.OrdinalIgnoreCase)||entry.Length>left)return false;
                left-=entry.Length;
            }
            if(zip.GetEntry("word/document.xml") is not {Length:>0}||zip.GetEntry("[Content_Types].xml") is not {Length:>0 and <262144} manifest)return false;
            using var input=manifest.Open();
            using var reader=XmlReader.Create(input,new(){DtdProcessing=DtdProcessing.Prohibit,XmlResolver=null,MaxCharactersInDocument=262144});
            var xml=XDocument.Load(reader);
            return !xml.ToString().Contains("macroEnabled",StringComparison.OrdinalIgnoreCase)&&xml.Root!.Elements().Any(e=>(string?)e.Attribute("PartName")=="/word/document.xml"&&(string?)e.Attribute("ContentType")=="application/vnd.openxmlformats-officedocument.wordprocessingml.document.main+xml");
        }catch(Exception ex)when(ex is InvalidDataException or IOException or XmlException or ArgumentException or NotSupportedException){return false;}
    }
}
