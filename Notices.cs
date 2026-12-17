using System;
using System.Linq;
using System.Xml.Linq;
using System.Collections.Generic;
using System.IO;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;
using System.Text;
using System.Security.Cryptography;

partial class App {
 readonly Button bell=new Button();
 readonly List<XElement> inbox=new List<XElement>();
 readonly HashSet<string> seen=new HashSet<string>();
 readonly string seenFile=pathHistory+".notifications.xml";
 readonly ToolTip bellTip=new ToolTip();
 static XElement PrivateHistory(XElement state){
  var copy=new XElement(state);
  foreach(var link in copy.Elements("link").Where(l=>l.HasElements)){
   var entries=new XElement("events",link.Elements());
   var plain=Encoding.UTF8.GetBytes(entries.ToString(SaveOptions.DisableFormatting));
   var bytes=ProtectedData.Protect(plain,null,DataProtectionScope.CurrentUser);
   link.ReplaceNodes(new XElement("private",Convert.ToBase64String(bytes)));
  }
  return copy;
 }
 static void ReadPrivateHistory(XElement state){
  foreach(var block in state.Elements("link").Elements("private").ToList()){
   var bytes=ProtectedData.Unprotect(Convert.FromBase64String(block.Value),null,DataProtectionScope.CurrentUser);
   block.ReplaceWith(XElement.Parse(Encoding.UTF8.GetString(bytes)).Elements().ToList());
  }
 }
 static string FieldName(int index){
  if(index==0)return "STIR";
  if(index==1)return "Tashkilot nomi";
  return (1+(index-2)/3)+"-foydalanuvchi · "+new[]{"Ism","Telefon","Lavozim"}[(index-2)%3];
 }
 static string DisplayValue(string value){return String.IsNullOrWhiteSpace(value)?"—":value;}
 static XElement DescribeChange(string id,string actor,string[] before,string[] after,string oldType,string newType){
  var lines=new List<string>();
  Action<string,string,string> field=(label,old,value)=>{
   if(old==value)return;
   lines.Add(label+"   "+(before==null?"":DisplayValue(old)+" → ")+DisplayValue(value));
  };
  for(int i=0;i<Math.Max(before==null?0:before.Length,after.Length);i++){
   if(i==1&&before==null)continue;
   field(FieldName(i),before!=null&&i<before.Length?before[i]:"",i<after.Length?after[i]:"");
  }
  field("Tashkilot turi",oldType,newType);
  string action=before==null?"Yangi tashkilot":"Tahrir";
  return new XElement("change",new XAttribute("id",id),new XAttribute("at",DateTime.UtcNow.Ticks),
   new XAttribute("who",actor),new XAttribute("title",action+"  ·  "+after[1]),
   String.Join(Environment.NewLine,lines));
 }
 static void ImportChanges(XElement link,XElement payload,string rev,string[] old,string[] values,string oldType,string kind){
  var known=new HashSet<string>(link.Elements().Select(e=>(string)e.Attribute("id")));
  string current=(string)link.Attribute("rev");
  var events=payload.Elements("change").Where(e=>e.Attribute("id")!=null&&e.Attribute("who")!=null&&e.Attribute("title")!=null)
    .Reverse().Take(20).Reverse().Select(e=>new XElement(e)).ToList();
  if(events.Count==0||(string)events.Last().Attribute("id")!=rev){
   var fallback=DescribeChange(rev,"Muallif noma’lum",old,values,oldType,kind);
   if(old!=null&&fallback.Value=="")return;
   events.Add(fallback);
  }
  int start=events.FindLastIndex(e=>(string)e.Attribute("id")==current)+1;
  foreach(var e in events.Skip(start)){
   if(!known.Add((string)e.Attribute("id")))continue;
   var notice=new XElement(e);notice.Name="notice";link.Add(notice);
  }
  link.Elements("change").Remove();
  link.Add(events);
 }
 int UnreadCount{get{return inbox.Count(n=>!seen.Contains((string)n.Attribute("id")));}}
 static long Stamp(XElement n){
  long value;
  return long.TryParse((string)n.Attribute("at"),out value)&&value>0&&value<DateTime.MaxValue.Ticks?value:0;
 }
 void SetupBell(){
  bell.SetBounds(205,29,33,28);bell.FlatStyle=FlatStyle.Flat;bell.FlatAppearance.BorderSize=0;
  bell.Cursor=Cursors.Hand;bell.AccessibleRole=AccessibleRole.PushButton;
  bell.Paint+=PaintBell;bell.Click+=OpenInbox;
  Controls.Add(bell);Disposed+=delegate{bellTip.Dispose();};
  if(File.Exists(seenFile)){
   try{foreach(var item in XElement.Load(seenFile).Elements("id"))seen.Add(item.Value);}
   catch(System.Xml.XmlException){}
  }
 }
 void RefreshNotices(){
  inbox.Clear();
  using(var reader=new StreamReader(typeof(App).Assembly.GetManifestResourceStream("notes"),Encoding.UTF8)){
   string line;
   while((line=reader.ReadLine())!=null){
    int split=line.IndexOf('|');
    if(split<1)continue;
    string v=line.Substring(0,split);
    if(v!=Release.Number&&!seen.Contains("release-"+v))continue;
    inbox.Add(new XElement("notice",new XAttribute("id","release-"+v),new XAttribute("title","Tashkilotlar Plus  ·  "+v),
      new XAttribute("who","Dastur yangilandi"),line.Substring(split+1).Replace(" / ",Environment.NewLine)));
   }
  }
  inbox.Reverse();
  if(canDelete)inbox.AddRange(syncState.Elements("link").Elements("notice").OrderByDescending(Stamp));
  UpdateBadge();
 }
 void UpdateBadge(){
  bell.AccessibleName="Bildirishnomalar · "+UnreadCount+" ta o‘qilmagan";
  bellTip.SetToolTip(bell,bell.AccessibleName);bell.Invalidate();
 }
 void PaintBell(object sender,PaintEventArgs args){
  var g=args.Graphics;g.SmoothingMode=SmoothingMode.AntiAlias;
  g.ScaleTransform(.5f,.5f);
  using(var pen=new Pen(ink,2.6f))
  using(var p=new GraphicsPath()){
   pen.StartCap=pen.EndCap=LineCap.Round;pen.LineJoin=LineJoin.Round;
   p.AddBezier(13,36,19,30,13,16,26,16);
   p.AddBezier(26,16,39,16,33,30,39,36);
   p.CloseFigure();g.DrawPath(pen,p);g.DrawLine(pen,26,13,26,16);g.DrawArc(pen,22,36,8,6,15,150);
  }
  g.ResetTransform();
  int count=UnreadCount;
  if(count==0)return;
  var area=new Rectangle(count<10?17:13,1,count<10?13:20,13);
  using(var red=new SolidBrush(Color.FromArgb(214,32,54)))
  using(var font=new Font("Segoe UI",9,FontStyle.Bold,GraphicsUnit.Pixel)){
   g.FillEllipse(red,area);
   TextRenderer.DrawText(g,count>99?"99+":count.ToString(),font,area,Color.White,
    TextFormatFlags.HorizontalCenter|TextFormatFlags.VerticalCenter|TextFormatFlags.NoPadding|TextFormatFlags.SingleLine);
  }
 }
 void MarkRead(){
  var all=new HashSet<string>(seen);
  foreach(var n in inbox)all.Add((string)n.Attribute("id"));
  Directory.CreateDirectory(Path.GetDirectoryName(seenFile));
  var temp=seenFile+"."+Guid.NewGuid()+".tmp";
  try{
   new XElement("read",all.Select(id=>new XElement("id",id))).Save(temp);
   if(File.Exists(seenFile))File.Replace(temp,seenFile,null);else File.Move(temp,seenFile);
  }finally{if(File.Exists(temp))File.Delete(temp);}
  seen.UnionWith(all);UpdateBadge();
 }
 void OpenInbox(object sender,EventArgs args){
  using(var d=new Form{Text="Bildirishnomalar",StartPosition=FormStartPosition.CenterParent,ClientSize=new Size(750,510),
   MinimumSize=new Size(540,350),BackColor=BackColor,Font=Font,MinimizeBox=false}){
   var heading=new Label{Text="Bildirishnomalar   ·   "+inbox.Count,Left=18,Top=14,Width=470,Height=38,ForeColor=ink,Font=titleFont};
   var list=new RichTextBox{Left=18,Top=62,Width=714,Height=427,ReadOnly=true,BorderStyle=BorderStyle.None,
    BackColor=surface,ForeColor=ink,DetectUrls=false,ScrollBars=RichTextBoxScrollBars.Vertical,
    Anchor=AnchorStyles.Top|AnchorStyles.Left|AnchorStyles.Right|AnchorStyles.Bottom};
   d.Controls.AddRange(new Control[]{heading,list});
   Action<string,Font,Color> append=(text,font,color)=>{
    list.SelectionStart=list.TextLength;list.SelectionFont=font;list.SelectionColor=color;
    list.AppendText(text+Environment.NewLine);
   };
   if(inbox.Count==0)append("Hozircha bildirishnomalar yo‘q.",Font,ink);
   foreach(var n in inbox.OrderBy(n=>seen.Contains((string)n.Attribute("id")))){
    long ticks=Stamp(n);
    string time=ticks==0?"":"   ·   "+new DateTime(ticks,DateTimeKind.Utc).ToLocalTime().ToString("dd.MM.yyyy  HH:mm");
    append("  "+(!seen.Contains((string)n.Attribute("id"))?"●  ":"")+(string)n.Attribute("who")+time,keyFont,accent);
    append("  "+(string)n.Attribute("title"),keyFont,ink);
    append("  "+n.Value.Replace("\n","\n  ")+"\n",Font,ink);
   }
   list.Select(0,0);list.ScrollToCaret();
   d.Shown+=delegate{if(UnreadCount>0)try{MarkRead();}catch(Exception){heading.Text="O‘qilganlik belgisi saqlanmadi";}};
   d.ShowDialog(this);
  }
 }
}
