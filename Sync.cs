using System;
using System.IO;
using System.Linq;
using System.Xml.Linq;
using System.Net;
using System.Text;
using System.Collections.Generic;
using System.Windows.Forms;
using System.Security.Cryptography;
using System.Threading.Tasks;
partial class App {
 bool shared;
 readonly Timer syncTimer=new Timer{Interval=60000};
 bool HasUpdates(string text){
  var known=syncState.Elements().ToDictionary(x=>(string)x.Attribute("id"));
  foreach(var raw in text.Split(new[]{'\n'},StringSplitOptions.RemoveEmptyEntries)){
   string[] pair=raw.Trim().Split('|');
   if(pair.Length<2)throw new InvalidDataException();
   XElement link;
   if(known.TryGetValue(pair[0],out link)){
    if(data[(int)link.Attribute("i")]==null||(string)link.Attribute("rev")==pair[1])continue;
   }else if(pair[0].StartsWith("b")){
    int i=int.Parse(pair[0].Substring(1));
    if(i<0||i>=baseCount||data[i]==null)continue;
   }
   return true;
  }
  return false;
 }
 bool CanRefreshData(){
  return !IsDisposed&&shared&&Enabled&&!submitting&&!Application.OpenForms.Cast<Form>().Any(form=>form.Modal);
 }
 async Task CheckData(){
  if(testing||!CanRefreshData())return;
  var snapshot=syncState;
  try{
   using(var c=SyncClient()){
    string text=await c.DownloadStringTaskAsync(endpoint+"?versions=1&t="+DateTime.UtcNow.Ticks);
    if(CanRefreshData()&&snapshot==syncState){
     if(HasUpdates(text)){
      text=await c.DownloadStringTaskAsync(endpoint+"?t="+DateTime.UtcNow.Ticks);
      if(!CanRefreshData()||snapshot!=syncState)return;
      Merge(text,null);
     }
    }
   }
  }catch(Exception){ /* Keep the last confirmed state when offline. */ }
 }
 int baseCount;
 XElement syncState=new XElement("sync");
 static string endpoint{get{return LanServer.Endpoint;}}
 static string NewId(){return Guid.NewGuid().ToString("N");}
 static byte[] Mac(byte[] key,byte[] body){
  using(var h=new HMACSHA256(key))return h.ComputeHash(body);
 }
 static byte[] Secret(string label){return Mac(Convert.FromBase64String(Release.Key),Encoding.UTF8.GetBytes(label));}
 static byte[] SyncTag(string id,string version,byte[] bytes){
  return Mac(Secret("sync-mac"),Encoding.UTF8.GetBytes(id+"|"+version+"|").Concat(bytes).ToArray());
 }
 static string Pack(string id,string version,string[] values,string kind,XElement link=null){
  var payload=new XElement("org",new XAttribute("type",kind),values.Select(v=>new XElement("v",v)));
  if(link!=null){
   int remaining=100000-Encoding.UTF8.GetByteCount(payload.ToString(SaveOptions.DisableFormatting));
   foreach(var change in link.Elements("change").Reverse().Take(20)){
    remaining-=Encoding.UTF8.GetByteCount(change.ToString(SaveOptions.DisableFormatting));
    if(remaining<0)break;
    payload.AddFirst(new XElement(change));
   }
  }
  var raw=Encoding.UTF8.GetBytes(payload.ToString(SaveOptions.DisableFormatting));
  using(var aes=Aes.Create()){
   aes.Key=Secret("sync-aes");
   using(var enc=aes.CreateEncryptor()){
    var body=aes.IV.Concat(enc.TransformFinalBlock(raw,0,raw.Length)).ToArray();
    return Convert.ToBase64String(body.Concat(SyncTag(id,version,body)).ToArray());
   }
  }
 }
 static XElement OpenBox(string[] parts){
  var bytes=Convert.FromBase64String(parts[2]);
  var body=bytes.Take(bytes.Length-32).ToArray();
  if(body.Length<32||!SyncTag(parts[0],parts[1],body).SequenceEqual(bytes.Skip(body.Length)))throw new InvalidDataException();
  using(var aes=Aes.Create()){
   aes.Key=Secret("sync-aes");aes.IV=body.Take(16).ToArray();
   using(var dec=aes.CreateDecryptor()){
    var raw=dec.TransformFinalBlock(body,16,body.Length-16);
    return XElement.Parse(Encoding.UTF8.GetString(raw));
   }
  }
 }
 static WebClient SyncClient(){
  ServicePointManager.SecurityProtocol=SecurityProtocolType.Tls12;
  var c=new WebClient{Encoding=Encoding.UTF8};
  c.Headers["Authorization"]="Bearer "+Convert.ToBase64String(Secret("sync-auth"));
  if(!String.IsNullOrEmpty(credential))c.Headers["X-Profile"]=credential;
  return c;
 }
 void QueueRow(XElement links,int i,string[] values,string kind){
  if(!shared)return;
  var link=links.Elements().FirstOrDefault(x=>(int)x.Attribute("i")==i);
  if(link==null){
   string id=i<baseCount?"b"+i:"n"+(values!=null&&values[0]!=""?Digest(Encoding.UTF8.GetBytes(values[0])).ToLowerInvariant():NewId());
   link=new XElement("link",new XAttribute("i",i),new XAttribute("id",id),new XAttribute("rev","0"));
   links.Add(link);
  }
  link.SetAttributeValue("pending",values==null?null:NewId());
  if(values!=null){
   var old=i<data.Count?data[i]:null;
   link.Add(DescribeChange((string)link.Attribute("pending"),userName??"Sinov",old,values,
    old==null?"":OrgType(old),kind??OrgType(values)));
   link.Elements("change").Reverse().Skip(20).ToList().Remove();
  }
 }
 bool Pending(){return syncState.Elements().Any(x=>x.Attribute("pending")!=null);}
 void PreserveDraft(XElement link,string[] values){
  if(values==null)return;
  string id=(string)link.Attribute("id");
  if(Drafts().Any(draft=>draft.id==id))return;
  StoreDraft(new Draft{id=id,@base=(string)link.Attribute("rev")??"0",rev=(string)link.Attribute("pending")??NewId(),
   old=values,values=values,kind=OrgType(values),oldKind=OrgType(values)},null);
 }
 void QueueLegacyEdits(){
  if(!Pending())return;
  var links=new XElement(syncState);
  foreach(var row in links.Elements().Where(x=>x.Attribute("pending")!=null)){
   PreserveDraft(row,data[(int)row.Attribute("i")]);
   row.SetAttributeValue("pending",null);
  }
  Persist(data,changed,types,links);
 }
 int Merge(string response,Func<string,DialogResult> resolve){
  var rows=new List<string[]>(data);
  var indices=new HashSet<int>(changed);
  var next=new Dictionary<string,string>(types);
  var links=new XElement(syncState);
  int historyIndex=-1;
  int count=0;
  foreach(string line in response.Split(new[]{'\n'},StringSplitOptions.RemoveEmptyEntries)){
   string[] parts=line.Trim().Split('|');
   string id=parts[0],rev=parts[1];
   var link=links.Elements().FirstOrDefault(x=>(string)x.Attribute("id")==id);
   if(link!=null&&(string)link.Attribute("rev")==rev)continue;
   var payload=parts[2].StartsWith("~")?FromPacket(parts[2]):OpenBox(parts);
   bool removed=(bool?)payload.Attribute("removed")==true;
   string[] values=payload.Elements("v").Select(v=>v.Value).ToArray();
   string kind=(string)payload.Attribute("type");
   if(values.Length<5||(values.Length-2)%3!=0||Norm(values[1])==""||kind==null)throw new InvalidDataException();
   int index;
   if(link!=null)index=(int)link.Attribute("i");
   else{
    index=id.StartsWith("b")?int.Parse(id.Substring(1)):rows.Count;
    if(id.StartsWith("b")&&(index<0||index>=baseCount))throw new InvalidDataException();
    link=new XElement("link",new XAttribute("i",index),new XAttribute("id",id));
   }
   if(index<rows.Count&&rows[index]==null)continue;
   if(!removed&&index<rows.Count&&(link.Attribute("pending")!=null||link.Attribute("rev")==null&&indices.Contains(index))){
    if(resolve==null)PreserveDraft(link,rows[index]);
    var result=resolve==null?DialogResult.Yes:resolve("Shu kompyuterda\n"+String.Join("  ",rows[index])+"\n\nUmumiy ro‘yxatda\n"+String.Join("  ",values)+"\n\nUmumiy nusxa qabul qilinsinmi?\nHa — qabul qilish. Yo‘q — mahalliy nusxani yuborish. Bekor qilish — hozircha o‘tkazib yuborish.");
    if(result==DialogResult.Cancel)continue;
    if(result==DialogResult.No){
     if(link.Parent==null)links.Add(link);
     string pending=NewId();
     link.Elements("change").Remove();
     link.Add(payload.Elements("change").Select(e=>new XElement(e)));
     link.Add(DescribeChange(pending,userName??"Sinov",values,rows[index],kind,OrgType(rows[index])));
     link.SetAttributeValue("rev",rev);link.SetAttributeValue("pending",pending);continue;
    }
   }
   if(link.Parent==null)links.Add(link);
   var previous=index<rows.Count?rows[index]:null;
   if(previous!=null)for(int j=0;j<rows.Count;j++){
    if(j==index||rows[j]==null||!rows[j].SequenceEqual(previous)||links.Elements().Any(x=>(int)x.Attribute("i")==j))continue;
    rows[j]=removed?null:values;indices.Add(j);
   }
   if(canDelete)ImportChanges(link,payload,rev,previous,values,previous==null?"":OrgType(previous),kind);
   if(index==rows.Count)rows.Add(removed?null:values);
   else{
    if(previous!=null&&history.Count>0&&history[0].SequenceEqual(previous))historyIndex=index;
    rows[index]=removed?null:values;
   }
   link.SetAttributeValue("rev",rev);link.SetAttributeValue("pending",null);
   if(!removed)next[TypeKey(values)]=kind;indices.Add(index);count++;
  }
  Persist(rows,indices,next,links);
  if(historyIndex>=0){
   history.Clear();
   if(rows[historyIndex]!=null)history.Add(rows[historyIndex]);
   SaveHistory();
  }
  Filter();return count;
 }
}


