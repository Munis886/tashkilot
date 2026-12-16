using System;
using System.Drawing;
using System.Linq;
using System.IO;
using System.Net;
using System.Xml.Linq;
using System.Text;
using System.Security.Cryptography;
using System.Threading.Tasks;
using System.Windows.Forms;
using System.Web.Script.Serialization;
partial class App {
 class Profile {public string name{get;set;} public bool admin{get;set;} public string role{get;set;}}
 class Proposal {
  public string rev{get;set;} public string who{get;set;} public string[] values{get;set;}
  public string detail{get;set;} public string date{get;set;} public string kind{get;set;}
 }
 class EventInfo {public string rev{get;set;} public string who{get;set;} public string title{get;set;} public string detail{get;set;} public string at{get;set;}}
 class Packet {public string[] values{get;set;} public string kind{get;set;} public bool removed{get;set;} public EventInfo[] events{get;set;}}
 static JavaScriptSerializer json=new JavaScriptSerializer{MaxJsonLength=5000000};
 static string credential;
 bool canDelete,canEdit,accessBusy;
 Button requests;
 string roleLabel="Huquqlar tekshirilmoqda";
 static string GetCredential(){
  string path=UserFile+".token";
  if(File.Exists(path))return Encoding.UTF8.GetString(ProtectedData.Unprotect(File.ReadAllBytes(path),null,DataProtectionScope.CurrentUser));
  string legacy=UserFile+".id";
  string id=File.Exists(legacy)?File.ReadAllText(legacy).Trim():NewId();
  if(!System.Text.RegularExpressions.Regex.IsMatch(id,"^[a-f0-9]{32}$"))throw new InvalidDataException();
  byte[] bytes=ProtectedData.Protect(Encoding.UTF8.GetBytes(id),null,DataProtectionScope.CurrentUser);
  File.WriteAllBytes(path,bytes);
  return id;
 }
 static XElement FromPacket(string raw){
  var p=json.Deserialize<Packet>(Encoding.UTF8.GetString(Convert.FromBase64String(raw.Substring(1))));
  var xml=new XElement("org",new XAttribute("type",p.kind),new XAttribute("removed",p.removed),p.values.Select(x=>new XElement("v",x)));
  foreach(var ev in p.events)
   xml.Add(new XElement("change",new XAttribute("id",ev.rev),new XAttribute("at",DateTimeOffset.Parse(ev.at).UtcDateTime.Ticks),
    new XAttribute("who",ev.who),new XAttribute("title",ev.title),ev.detail));
  return xml;
 }
 async Task RefreshAccess(){
  if(testing||accessBusy||IsDisposed)return;
  accessBusy=true;
  try{
   using(var c=SyncClient()){
    var me=json.Deserialize<Profile>(await c.DownloadStringTaskAsync(endpoint+"?me=1&t="+DateTime.UtcNow.Ticks));
    if(IsDisposed)return;
    canDelete=me.admin;canEdit=me.admin||me.role=="normal"||me.role=="permanent";
    roleLabel=me.admin?"Administrator":me.role=="normal"?"Oddiy foydalanuvchi":me.role=="permanent"?"Doimiy ruxsat":"Faqat ko‘rish va nusxalash";
   }
  }catch(Exception){canEdit=canDelete=false;roleLabel="Oflayn · faqat ko‘rish va nusxalash";}
  finally{
   accessBusy=false;
   if(!IsDisposed){
    requests.Visible=canDelete;edit.Enabled=canEdit;
    SetWindowTitle();
   }
  }
 }
 string workbook;
 void SetWindowTitle(){
  Text="Tashkilotlar Plus  •  "+Release.Number+(userName==null?"":"  •  "+userName+"  •  "+roleLabel)+(shared?"":"  •  "+workbook);
 }
 static string RequestError(Exception error){
  var web=error as WebException;
  var response=web==null?null:web.Response as HttpWebResponse;
  if(response==null)return web==null?error.Message:"Internetni tekshiring va qayta urinib ko‘ring.";
  switch((int)response.StatusCode){
   case 403:return "Amalga ruxsat yo‘q. Huquqlaringizni administrator bilan tekshiring.";
   case 409:return "Yozuv o‘zgargan yoki so‘rov ko‘rib chiqilgan. Ro‘yxatni yangilang.";
   case 413:return "Ma’lumot hajmi juda katta.";
   case 400:return "Kiritilgan ma’lumotlarni tekshiring.";
   default:return "Server javob bermadi. Qayta urinib ko‘ring.";
  }
 }
 static async Task<string> SendJson(string suffix,object item){
  using(var c=SyncClient()){
   c.Headers[HttpRequestHeader.ContentType]="application/json";
   return await c.UploadStringTaskAsync(endpoint+suffix,"POST",json.Serialize(item));
  }
 }
 async Task<string> SubmitRecord(string[] old,string[] values,string kind){
  bool add=old[1]=="",remove=values==null;
  if(!canEdit||(remove&&!canDelete))throw new Exception("Bu amal uchun ruxsat yo‘q.");
  if(add&&data.Any(a=>a!=null&&(values[0]!=""?a[0]==values[0]:Norm(a[1])==Norm(values[1]))))throw new Exception("Tashkilot ro‘yxatda mavjud.");
  int index=add?data.Count:data.FindIndex(a=>a!=null&&a.SequenceEqual(old));
  if(index<0)throw new Exception("Tashkilot topilmadi.");
  var links=new XElement(syncState);
  QueueRow(links,index,values,kind);
  var link=links.Elements().First(x=>(int)x.Attribute("i")==index);
  var rev=NewId();
  var answer=await SendJson("?submit=1",new {id=(string)link.Attribute("id"),@base=(string)link.Attribute("rev"),rev,
   values=values??old,kind=kind??"",old=add?new string[0]:old,oldKind=add?"":OrgType(old),remove});
  if(answer=="pending")return answer;
  if(answer!="ok")throw new Exception("Saqlash tasdiqlanmadi.");
  SaveRecord(old,values,kind,rev,(string)link.Attribute("id"));
  return answer;
 }
 void ReviewRequests(object sender,EventArgs args){
  if(!canDelete)return;
  using(var d=new Form{Text="Tasdiqlash so‘rovlari",StartPosition=FormStartPosition.CenterParent,ClientSize=new Size(780,490),FormBorderStyle=FormBorderStyle.FixedDialog,MaximizeBox=false,Font=Font}){
   var list=new ListBox{Left=16,Top=18,Width=270,Height=389,HorizontalScrollbar=true};
   var details=new TextBox{Left=300,Top=18,Width=460,Height=380,ReadOnly=true,Multiline=true,ScrollBars=ScrollBars.Vertical};
   var approve=new Button{Text="Tasdiqlash",Left=600,Top=420,Width=160,Height=42,ForeColor=Color.White,BackColor=teal};
   var reject=new Button{Text="Rad etish",Left=430,Top=420,Width=150,Height=42,ForeColor=Color.White,BackColor=Color.Firebrick};
   var refresh=new Button{Text="Yangilash",Left=16,Top=420,Width=150,Height=42,BackColor=teal,ForeColor=Color.White};
   d.Controls.AddRange(new Control[]{list,details,approve,reject,refresh});StyleWindow(d);
   Proposal[] entries=new Proposal[0];
   list.SelectedIndexChanged+=delegate{
    int i=list.SelectedIndex;approve.Enabled=reject.Enabled=i>=0;
    if(i<0){details.Clear();return;}
    var p=entries[i];
    details.Text=p.who+"   ·   "+DateTimeOffset.Parse(p.date).LocalDateTime.ToString("dd.MM.yyyy HH:mm")+"\r\n"+p.values[1]+"\r\n\r\n"+
     p.detail.Replace("\n","\r\n")+"\r\n\r\nTaklif qilingan ma’lumotlar\r\n"+p.kind+"\r\n"+
     String.Join("\r\n",p.values.Select((v,j)=>FieldName(j)+"   "+DisplayValue(v)));
   };
   Func<Task> reload=async ()=>{
    approve.Enabled=reject.Enabled=refresh.Enabled=false;list.Items.Clear();details.Text="Yuklanmoqda…";
    try{
     using(var c=SyncClient())entries=json.Deserialize<Proposal[]>(await c.DownloadStringTaskAsync(endpoint+"?requests=1&t="+DateTime.UtcNow.Ticks));
     if(d.IsDisposed)return;
     foreach(var p in entries)list.Items.Add(p.who+" · "+p.values[1]);
     if(entries.Length>0)list.SelectedIndex=0;else details.Text="Tasdiqlash uchun so‘rov yo‘q.";
    }catch(Exception ex){if(!d.IsDisposed)details.Text=RequestError(ex);}
    finally{if(!d.IsDisposed)refresh.Enabled=true;}
   };
   EventHandler decide=async (obj,e)=>{
    if(list.SelectedIndex<0)return;
    var p=entries[list.SelectedIndex];bool accept=obj==approve;
    if(MessageBox.Show(d,p.values[1]+(accept?" tasdiqlansinmi?":" so‘rovi rad etilsinmi?"),"So‘rov",MessageBoxButtons.YesNo)!=DialogResult.Yes)return;
    d.Enabled=false;
    try{await SendJson("?requests=1",new{rev=p.rev,decision=accept?"approve":"reject"});}
    catch(Exception ex){MessageBox.Show(d,RequestError(ex));}
    finally{d.Enabled=true;}
    await reload();
   };
   approve.Click+=decide;reject.Click+=decide;
   refresh.Click+=async delegate{await reload();};d.Shown+=async delegate{await reload();};
   d.ShowDialog(this);
  }
 }
}
