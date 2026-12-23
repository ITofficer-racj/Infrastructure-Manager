using System.IO.Compression;
using System.Xml.Linq;
using System.Globalization;

public static class ReportBook {
    public static byte[] Write(ReportView report){
        using var buffer=new MemoryStream();
        using(var zip=new ZipArchive(buffer,ZipArchiveMode.Create,true)){
            void Part(string path,XElement xml){
                using var stream=zip.CreateEntry(path).Open();
                xml.Save(stream,SaveOptions.DisableFormatting);
            }
            XNamespace x="http://schemas.openxmlformats.org/spreadsheetml/2006/main",
                t="http://schemas.openxmlformats.org/package/2006/content-types",
                p="http://schemas.openxmlformats.org/package/2006/relationships",
                r="http://schemas.openxmlformats.org/officeDocument/2006/relationships";
            XElement Rel(string kind,string target)=>new(p+"Relationships",new XElement(p+"Relationship",new XAttribute("Id","rId1"),new XAttribute("Type",r.NamespaceName+"/"+kind),new XAttribute("Target",target)));
            XElement Type(string file,string type)=>new(t+"Override",new XAttribute("PartName","/"+file),new XAttribute("ContentType","application/vnd.openxmlformats-officedocument.spreadsheetml."+type+"+xml"));
            Part("[Content_Types].xml",new XElement(t+"Types",new XElement(t+"Default",new XAttribute("Extension","rels"),new XAttribute("ContentType","application/vnd.openxmlformats-package.relationships+xml")),Type("xl/workbook.xml","sheet.main"),Type("xl/worksheets/sheet1.xml","worksheet")));
            Part("_rels/.rels",Rel("officeDocument","xl/workbook.xml"));
            Part("xl/_rels/workbook.xml.rels",Rel("worksheet","worksheets/sheet1.xml"));
            Part("xl/workbook.xml",new XElement(x+"workbook",new XElement(x+"sheets",new XElement(x+"sheet",new XAttribute("name",report.Title),new XAttribute("sheetId",1),new XAttribute(r+"id","rId1")))));
            XElement Cell(string value,bool numeric){
                if(numeric&&decimal.TryParse(value,NumberStyles.AllowDecimalPoint|NumberStyles.AllowLeadingSign,CultureInfo.InvariantCulture,out var amount))
                    return new(x+"c",new XElement(x+"v",amount.ToString(CultureInfo.InvariantCulture)));
                var text=new string(value.Where(c=>c>=32&&c<0xfffe||c is '\n' or '\t' or '\r').ToArray());
                return new(x+"c",new XAttribute("t","inlineStr"),new XElement(x+"is",new XElement(x+"t",new XAttribute(XNamespace.Xml+"space","preserve"),text)));
            }
            var data=new XElement(x+"sheetData",new XElement(x+"row",report.Columns.Select(h=>Cell(h,false))));
            foreach(var row in report.Rows)data.Add(new XElement(x+"row",row.Select((v,i)=>Cell(v,report.Columns[i]=="Cost"))));
            if(report.Summary!="")data.Add(new XElement(x+"row",Cell(report.Summary,false)));
            Part("xl/worksheets/sheet1.xml",new XElement(x+"worksheet",
                new XElement(x+"sheetViews",new XElement(x+"sheetView",new XAttribute("workbookViewId",0),new XElement(x+"pane",new XAttribute("ySplit",1),new XAttribute("topLeftCell","A2"),new XAttribute("state","frozen")))),
                new XElement(x+"cols",new XElement(x+"col",new XAttribute("min",1),new XAttribute("max",report.Columns.Length),new XAttribute("width",26),new XAttribute("customWidth",1))),data,
                new XElement(x+"autoFilter",new XAttribute("ref",$"A1:{(char)(64+report.Columns.Length)}{report.Rows.Count+1}"))));
        }
        return buffer.ToArray();
    }
}
