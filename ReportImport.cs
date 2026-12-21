using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Xml.Linq;
using System.Collections.Generic;
using System.Windows.Forms;
using System.Text.RegularExpressions;

partial class App {
 readonly Dictionary<string,List<string>> contracts=new Dictionary<string,List<string>>();
 string ContractsPath{get{return editsPath+".contracts";}}
 void LoadContracts(){
  contracts.Clear();
  if(!File.Exists(ContractsPath))return;
  foreach(var row in XElement.Load(ContractsPath).Elements("org"))
   contracts[(string)row.Attribute("id")]=row.Elements("number").Select(n=>n.Value).ToList();
 }
 void StoreContracts(string id,IEnumerable<string> numbers){
  List<string> prior;
  if(!contracts.TryGetValue(id,out prior))prior=new List<string>();
  var next=prior.Concat(numbers.Where(n=>n!="")).Distinct().ToList();
  if(prior.Count==next.Count)return;
  var root=new XElement("contracts",contracts.Where(k=>k.Key!=id).Select(k=>ContractRow(k.Key,k.Value)),ContractRow(id,next));
  Directory.CreateDirectory(Path.GetDirectoryName(ContractsPath));
  var tmp=ContractsPath+"."+Guid.NewGuid().ToString("N")+".tmp";
  try{
   root.Save(tmp);
   if(File.Exists(ContractsPath))File.Replace(tmp,ContractsPath,null);else File.Move(tmp,ContractsPath);
   contracts[id]=next;
  }finally{if(File.Exists(tmp))File.Delete(tmp);}
 }
 static XElement ContractRow(string id,List<string> values){
  return new XElement("org",new XAttribute("id",id),values.Select(v=>new XElement("number",v)));
 }
 static List<string[]> ReportRows(string file){
  var result=new List<string[]>();bool found=false;
  using(var stream=new FileStream(file,FileMode.Open,FileAccess.Read,FileShare.ReadWrite))
  using(var zip=new ZipArchive(stream)){
   var strings=Xml(zip,"sharedStrings");
   var values=strings==null?new string[0]:strings.Elements(ns+"si").Select(Str).ToArray();
   foreach(var sheet in zip.Entries.Where(e=>Regex.IsMatch(e.FullName,@"^xl/worksheets/sheet\d+\.xml$"))){
    string[] columns=null;
    using(var reader=sheet.Open())foreach(var row in XElement.Load(reader).Descendants(ns+"row")){
     var cells=new Dictionary<string,string>();
     foreach(var c in row.Elements(ns+"c")){
      string col=Regex.Replace((string)c.Attribute("r")??"",@"\d",""),t=(string)c.Attribute("t"),v=(string)c.Element(ns+"v")??"";
      cells[col]=(t=="s"?values[int.Parse(v)]:t=="inlineStr"?Str(c):v).Trim();
     }
     if(columns==null){
      string[] labels={"СТИР","Буюртмачи корхона","Телефон рақами","Шартнома рақами"};
      var keys=labels.Select(l=>cells.FirstOrDefault(x=>Norm(x.Value)==Norm(l)).Key).ToArray();
      if(keys.All(k=>k!=null)){columns=keys;found=true;}
     }else if(cells.Values.Any(v=>v!=""))result.Add(columns.Select(k=>cells.ContainsKey(k)?cells[k]:"").ToArray());
    }
   }
  }
  if(!found)throw new InvalidDataException("Hisobotda kerakli to‘rtta ustun topilmadi.");
  return result;
 }
 static bool TestReportRows(){
  string path=Path.Combine(Path.GetTempPath(),Guid.NewGuid()+".xlsx");
  try{
   using(var zip=ZipFile.Open(path,ZipArchiveMode.Create))
   using(var stream=zip.CreateEntry("xl/worksheets/sheet1.xml").Open()){
    Func<string,string,XElement> cell=(position,value)=>new XElement(ns+"c",
     new XAttribute("r",position),new XAttribute("t","inlineStr"),new XElement(ns+"is",new XElement(ns+"t",value)));
    new XElement(ns+"worksheet",new XElement(ns+"sheetData",
     new XElement(ns+"row",cell("A1","Буюртмачи корхона"),cell("B1","СТИР"),cell("C1","Шартнома рақами"),cell("D1","Телефон рақами")),
     new XElement(ns+"row",cell("A2","Sinov"),cell("B2","123456789"),cell("C2","T-01")))).Save(stream);
   }
   return ReportRows(path).Single().SequenceEqual(new[]{"123456789","Sinov","","T-01"});
  }finally{File.Delete(path);}
 }
 async void ImportReport(object sender,EventArgs args){
  if(!testing&&!canEdit){MessageBox.Show(this,"Tahrirlash huquqi kerak.");return;}
  using(var dialog=new OpenFileDialog{Filter="Excel hisoboti (*.xlsx)|*.xlsx",Title="Tashkilotlar hisobotini tanlang"}){
   if(dialog.ShowDialog(this)!=DialogResult.OK)return;
   int applied=0,pending=0,queued=0,skipped=0,unchanged=0;
   try{
    var rows=ReportRows(dialog.FileName);
    var groups=rows.Where(r=>Regex.IsMatch(r[0],@"^[0-9]{9}$")).GroupBy(r=>r[0]).ToList();
    skipped=rows.Count(r=>!Regex.IsMatch(r[0],@"^[0-9]{9}$"));
    if(MessageBox.Show(this,groups.Count+" ta STIR topildi. Yangi tashkilotlar qo‘shilsin va bo‘sh maydonlar to‘ldirilsinmi?","Exceldan import",MessageBoxButtons.YesNo)!=DialogResult.Yes)return;
    Enabled=false;
    foreach(var group in groups){
     var matchesById=data.Where(a=>a!=null&&a[0]==group.Key).ToList();
     if(matchesById.Count>1){skipped+=group.Count();continue;}
     var old=matchesById.FirstOrDefault()??new[]{"","","","",""};
     var next=(string[])old.Clone();next[0]=group.Key;
     if(String.IsNullOrWhiteSpace(next[1]))next[1]=group.Select(r=>r[1]).FirstOrDefault(v=>v!="")??"";
     if(next[1]==""){skipped+=group.Count();continue;}
     var phone=group.Select(r=>r[2]).FirstOrDefault(v=>v!=""&&ValidContact(1,v));
     if(phone!=null&&!Enumerable.Range(0,(next.Length-2)/3).Any(i=>PhoneDigits(next[3+3*i])==PhoneDigits(phone))){
      for(int i=3;i<next.Length;i+=3)if(String.IsNullOrWhiteSpace(next[i])){next[i]=phone;break;}
     }
     if(!old.SequenceEqual(next)){
      if(testing){SaveRecord(old,next,OrgType(next));applied++;}
      else{
       string status=await SubmitRecord(old,next,old[1]==""?OrgType(next):OrgType(old));
       if(status=="offline")queued++;else if(status=="pending")pending++;else applied++;
      }
     }else unchanged++;
     StoreContracts(group.Key,group.Select(r=>r[3]));
    }
    MessageBox.Show(this,String.Format("Saqlandi: {0}. Tasdiqlashda: {1}. Navbatda: {2}. Asosiy maydonlari o‘zgarmagan: {3}. O‘tkazilgan qatorlar: {4}.",applied,pending,queued,unchanged,skipped));
   }catch(Exception ex){MessageBox.Show(this,"Import to‘xtadi. Oldingi muvaffaqiyatli yozuvlar saqlandi. "+ex.Message);}
   finally{Enabled=true;Filter();}
  }
 }
}
