using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Xml.Linq;
using System.Drawing;
using System.Collections.Generic;
using System.Windows.Forms;
using System.Text.RegularExpressions;
using System.Security.Cryptography;
using System.Net;
using System.Text;

partial class App:Form,IMessageFilter {
 static XNamespace ns="http://schemas.openxmlformats.org/spreadsheetml/2006/main";
 static XElement Xml(ZipArchive z,string path){
  var entry=z.GetEntry("xl/"+path+".xml");
  if(entry==null) return null;
  using(var stream=entry.Open()) return XElement.Load(stream);
 }
 static string Str(XElement el){return String.Concat(el.Descendants(ns+"t").Select(t=>t.Value));}
 static List<string[]> Read(Stream input){
  var list=new List<string[]>();
  using(var z=new ZipArchive(input)){
   var s=Xml(z,"sharedStrings");
   string[] strings=s==null?new string[0]:s.Elements(ns+"si").Select(Str).ToArray();
   foreach(var entry in z.Entries.Where(e=>Regex.IsMatch(e.FullName,@"^xl/worksheets/sheet\d+\.xml$"))){
    XElement sheet;
    using(var st=entry.Open())sheet=XElement.Load(st);
    int org=-1,inn=-1,person=-1,phone=-1,accountant=-1,accountPhone=-1;
    foreach(var row in sheet.Descendants(ns+"row")){
     var a=Enumerable.Repeat("",26).ToArray();
     foreach(var cell in row.Elements(ns+"c")){
      string pos=(string)cell.Attribute("r")??"";
      if(!Regex.IsMatch(pos,@"^[A-Z]\d+$"))continue;
      string t=(string)cell.Attribute("t"),v=(string)cell.Element(ns+"v")??"";
      decimal num;
      if((t==null||t=="n")&&decimal.TryParse(v,System.Globalization.NumberStyles.Float,System.Globalization.CultureInfo.InvariantCulture,out num))v=num.ToString("0");
      a[pos[0]-65]=(t=="s"?strings[int.Parse(v)]:t=="inlineStr"?Str(cell):v).Trim();
     }
     if(org<0){
      var h=a.Select(Norm).ToArray();
      org=Array.IndexOf(h,"tashkilotnomi");
      inn=Array.FindIndex(h,x=>x=="stir"||x=="inn");
      if(org<0||inn<0)break;
      phone=Array.FindIndex(h,x=>x.Contains("edo")&&x.Contains("telefon"));
      person=Array.FindIndex(h,x=>x.Contains("edo")&&!x.Contains("telefon"));
      if(person<0&&phone>=0)person=Array.IndexOf(h,"fish");
      accountant=Array.FindIndex(h,x=>x.StartsWith("buxgalter")&&x.Contains("fish"));
      accountPhone=Array.FindIndex(h,x=>x.StartsWith("bu")&&x.Contains("alter")&&x.Contains("telefon"));
      if(phone<0){
       person=Array.IndexOf(h,"mahallaraisifish");
       phone=Array.IndexOf(h,"mahallaraisitelefon");
      }
      continue;
     }
     if(a[org]=="")continue;
     var record=new List<string>{a[inn],a[org]};
     string[] people=(person<0?"":a[person]).Split('\n'),phones=(phone<0?"":a[phone]).Split('\n');
     if(people.Length==phones.Length){
      for(int i=0;i<people.Length;i++)record.AddRange(new[]{people[i].Trim(),phones[i].Trim(),""});
     }else record.AddRange(new[]{String.Join("\n",people),String.Join("\n",phones),""});
     string who=accountant<0?"":a[accountant],tel=accountPhone<0?"":a[accountPhone];
     if(who!=""||tel!=""){
      if(record[2]==""&&record[3]=="")record.RemoveRange(2,3);
      record.AddRange(new[]{who,tel,"Buxgalter"});
     }
     list.Add(record.ToArray());
    }
   }
  }
  if(list.Count==0)throw new Exception("Tashkilotlar topilmadi.");
  return list;
 }
 static string[] lat="a b v g d e yo j z i y k l m n o p r s t u f x ts ch sh sh _ i _ e yu ya o q g h".Split();
 static string Norm(string v){
  const string abc="абвгдеёжзийклмнопрстуфхцчшщъыьэюяўқғҳ";
  var b=new System.Text.StringBuilder();
  foreach(char c in v.ToLowerInvariant()){
   int i=abc.IndexOf(c);
   if(i>=0)b.Append(lat[i]);
   else if(c>='a'&&c<='z'||char.IsDigit(c))b.Append(c);
  }
  return b.ToString().Replace("_","").Replace("ye","e");
 }
 List<string[]> data;
 Dictionary<string,string> types=new Dictionary<string,string>();
 static string TypeKey(string[] a){return a[0]==""?"name:"+Norm(a[1]):"inn:"+a[0];}
 string OrgType(string[] a){
  string value;
  if(types.TryGetValue(TypeKey(a),out value))return value;
  string name=Norm(a[1]);
  if(name.EndsWith("mfy")||a[4]=="MFY raisi")return "Mahalla";
  if(name.Contains("oilaviypoliklinika"))return "Oilaviy poliklinika";
  if(name.Contains("maktabgachatalimtashkilot")||name.EndsWith("mtt"))return "MTT";
  if(name.EndsWith("maktabi")||name.EndsWith("maktab"))return "Maktab";
  return "";
 }
 TextBox[] q={new TextBox(),new TextBox(),new TextBox(),new TextBox()};
 Panel board=new DocumentPanel();
 List<string[]> matches=new List<string[]>();
 VScrollBar scroll=new VScrollBar{LargeChange=1,SmallChange=1};
 Button historyButton,erase,edit;
 string editsPath;
 HashSet<int> changed=new HashSet<int>();
 List<string[]> history=new List<string[]>();
 bool browsing;
 int savedIndex;
 int savedPage;
 static string pathHistory=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"Tashkilotlar","Tarix.xml");
 Font titleFont=new Font("Segoe UI",16,FontStyle.Bold), keyFont=new Font("Segoe UI",9,FontStyle.Bold),valueFont=new Font("Segoe UI",13,FontStyle.Regular);
 Label count=new Label();
 Color navy=Color.FromArgb(20,48,70), teal=Color.FromArgb(0,132,128);
 Label Caption(string value,int x,int y,int w,int h){
  var l=new Label{Text=value,Left=x,Top=y,Width=w,Height=h,TextAlign=ContentAlignment.MiddleLeft,ForeColor=navy};
  Controls.Add(l);return l;
 }
 Button ActionButton(string title,int x,int y,int w,EventHandler fn){
  var b=new Button{Text=title,Left=x,Top=y,Width=w,Height=38,BackColor=teal,ForeColor=Color.White,FlatStyle=FlatStyle.Flat,Cursor=Cursors.Hand,Font=new Font("Segoe UI",9.5f,FontStyle.Bold),UseVisualStyleBackColor=false};
  b.FlatAppearance.BorderSize=0;b.FlatAppearance.MouseOverBackColor=Color.FromArgb(0,137,127);b.FlatAppearance.MouseDownBackColor=Color.FromArgb(0,92,86);
  RoundButton(b);b.Click+=fn;Controls.Add(b);return b;
 }
 ComboBox mode=new ComboBox();
 Label status;
 string ConvertName(string v){
  if(mode.SelectedIndex<=0)return v;
  bool latin=mode.SelectedIndex==1;
  return Regex.Replace(v,latin?@"[А-Яа-яЁёҚқҲҳҒғЎў]+":@"[a-zA-Z][a-zA-Z'‘’ʻʼ`]*",m=>{
   string w=m.Value,l=w.ToLowerInvariant();
   bool caps=w.Count(char.IsUpper)>1&&!w.Any(char.IsLower);
   string r="";
   for(int i=0;i<w.Length;i++){
    bool upper=char.IsUpper(w[i]);
    string t=l[i].ToString();
    if(latin){
     int k="абвгдеёжзийклмнопрстуфхцчшщъыьэюяўқғҳ".IndexOf(l[i]);
     if(k>=0)t=lat[k];
     if(t=="_")t=l[i]=='ъ'?"’":"";
     if(l[i]=='ў')t="o‘";
     if(l[i]=='ғ')t="g‘";
     if(l[i]=='е'&&(i==0||"аеиоуўэяюёъь".Contains(l[i-1])))t="ye";
    }else{
     string pair=i+1<l.Length?l.Substring(i,2):"";
     int p=Array.IndexOf(new[]{"sh","ch","yo","yu","ya","ye","ts"},pair);
     if(pair=="yo"&&i+2<l.Length&&"'‘’ʻʼ`".Contains(l[i+2]))p=-1;
     if(p>=0){t="шчёюяец"[p].ToString();i++;}
     else if(pair.Length==2&&"og".Contains(l[i])&&"'‘’ʻʼ`".Contains(l[i+1])){t=l[i]=='o'?"ў":"ғ";i++;}
     else if(l[i]=='e'&&(i==0||"aeiou".Contains(l[i-1])))t="э";
     else if(char.IsLetter(l[i]))t="абсдефгҳижклмнопқрстуввхйз"[l[i]-'a'].ToString();
     else if(i+1<l.Length)t="ъ";
    }
    if(caps)t=t.ToUpperInvariant();
    else if(upper&&t.Length>0)t=char.ToUpperInvariant(t[0])+t.Substring(1);
    r+=t;
   }
   return r;
  });
 }
 bool dark;
 Color surface{get{return dark?Color.FromArgb(37,48,64):Color.White;}}
 Color ink{get{return dark?Color.WhiteSmoke:navy;}}
 Color accent{get{return dark?Color.FromArgb(101,224,208):teal;}}
 static string ThemePath{get{return pathHistory+".theme";}}
 void StyleWindow(Form form){
  form.BackColor=dark?Color.FromArgb(15,27,39):Color.FromArgb(241,247,248);
  Action<Control> font=c=>{if(c.Font.Size<10)c.Font=new Font("Segoe UI",10,c.Font.Style);};
  Action<Control> style=null;
  style=c=>{
   var label=c as Label;
   if(Object.Equals(c.Tag,"surface"))c.BackColor=surface;
   if(label!=null){label.ForeColor=Object.Equals(c.Tag,"brand")?Color.White:c==count?accent:ink;label.BackColor=Color.Transparent;}
   var input=c as TextBox;
   if(input!=null){input.BackColor=surface;input.ForeColor=ink;input.BorderStyle=Array.IndexOf(q,input)>=0?BorderStyle.None:BorderStyle.FixedSingle;font(input);}
   var combo=c as ComboBox;
   if(combo!=null){combo.BackColor=surface;combo.ForeColor=ink;combo.FlatStyle=FlatStyle.Flat;}
   var list=c as ListBox;
   if(list!=null){list.BackColor=surface;list.ForeColor=ink;list.BorderStyle=BorderStyle.FixedSingle;}
   var button=c as Button;
   if(button!=null){button.FlatStyle=FlatStyle.Flat;button.FlatAppearance.BorderSize=0;button.Cursor=Cursors.Hand;button.UseVisualStyleBackColor=false;button.Font=new Font("Segoe UI",9.5f,FontStyle.Bold);RoundButton(button);}
   var grid=c as DataGridView;
   if(grid!=null){grid.BackgroundColor=grid.DefaultCellStyle.BackColor=surface;grid.DefaultCellStyle.ForeColor=ink;grid.DefaultCellStyle.SelectionBackColor=dark?Color.FromArgb(53,83,103):Color.FromArgb(215,239,235);grid.DefaultCellStyle.SelectionForeColor=ink;grid.GridColor=dark?Color.FromArgb(63,75,91):Color.FromArgb(225,232,238);grid.EnableHeadersVisualStyles=false;grid.ColumnHeadersDefaultCellStyle.BackColor=dark?Color.FromArgb(28,42,59):navy;grid.ColumnHeadersDefaultCellStyle.ForeColor=Color.White;grid.BorderStyle=BorderStyle.None;grid.CellBorderStyle=DataGridViewCellBorderStyle.SingleHorizontal;}
   foreach(Control child in c.Controls)style(child);
  };
  style(form);
 }
 Panel FramedField(Control input,Panel parent){
  var frame=new DocumentPanel{BackColor=Color.Transparent,TabStop=false};
  parent.Controls.Add(frame);frame.Controls.Add(input);
  frame.Resize+=delegate{
   input.Width=Math.Max(16,frame.ClientSize.Width-20);
   input.Location=new Point(10,Math.Max(2,(frame.Height-input.Height)/2));
   frame.Invalidate(true);
  };
  frame.Paint+=(sender,e)=>{
   if(frame.Width<16||frame.Height<16)return;
   var bounds=new Rectangle(1,1,frame.Width-3,frame.Height-3);
   using(var path=new System.Drawing.Drawing2D.GraphicsPath()){
    int d=14;
    path.AddArc(bounds.Left,bounds.Top,d,d,180,90);
    path.AddArc(bounds.Right-d,bounds.Top,d,d,270,90);
    path.AddArc(bounds.Right-d,bounds.Bottom-d,d,d,0,90);
    path.AddArc(bounds.Left,bounds.Bottom-d,d,d,90,90);path.CloseFigure();
    e.Graphics.SmoothingMode=System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
    using(var fill=new SolidBrush(surface))e.Graphics.FillPath(fill,path);
    using(var pen=new Pen(frame.ContainsFocus?accent:(dark?Color.FromArgb(83,104,122):Color.FromArgb(178,200,206)),frame.ContainsFocus?2:1))e.Graphics.DrawPath(pen,path);
   }
  };
  input.Enter+=delegate{frame.Invalidate();};input.Leave+=delegate{frame.Invalidate();};
  frame.Click+=delegate{
   input.Focus();
   if(input==typeFilter)typeFilter.DroppedDown=true;
  };
  return frame;
 }
 void StyleOptions(ComboBox combo,bool markSelection=false){
  combo.DrawMode=DrawMode.OwnerDrawFixed;combo.ItemHeight=markSelection?32:25;
  int checkedIndex=-1;
  if(markSelection){
   combo.MaxDropDownItems=7;
   // The native list can move SelectedIndex while the pointer previews a row.
   // Keep the choice made before this opening until the user picks another.
   combo.DropDown+=delegate{checkedIndex=combo.SelectedIndex;};
   combo.SelectionChangeCommitted+=delegate{checkedIndex=combo.SelectedIndex;};
  }
  combo.DrawItem+=(sender,e)=>{
   if(e.Index<0)return;
   bool selected=(e.State&DrawItemState.Selected)!=0;
   if(markSelection){
    bool inList=(e.State&DrawItemState.ComboBoxEdit)==0;
    bool chosen=inList&&e.Index==checkedIndex;
    Color highlighted=dark?Color.FromArgb(44,65,80):Color.FromArgb(238,245,244);
    using(var fill=new SolidBrush(inList&&(selected||chosen)?highlighted:surface))e.Graphics.FillRectangle(fill,e.Bounds);
    var text=e.Bounds;text.X+=8;text.Width=Math.Max(1,text.Width-(inList?39:13));
    TextRenderer.DrawText(e.Graphics,combo.GetItemText(combo.Items[e.Index]),combo.Font,text,chosen?accent:ink,
     TextFormatFlags.VerticalCenter|TextFormatFlags.SingleLine|TextFormatFlags.EndEllipsis|TextFormatFlags.NoPrefix);
    if(chosen){
     int x=e.Bounds.Right-25,y=e.Bounds.Top+e.Bounds.Height/2;
     using(var pen=new Pen(accent,2)){
      var state=e.Graphics.Save();
      e.Graphics.SmoothingMode=System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
      e.Graphics.DrawLines(pen,new[]{new Point(x,y),new Point(x+4,y+4),new Point(x+13,y-5)});
      e.Graphics.Restore(state);
     }
    }
    if(inList&&selected)e.DrawFocusRectangle();
    return;
   }
   using(var fill=new SolidBrush(selected?teal:surface))e.Graphics.FillRectangle(fill,e.Bounds);
   var bounds=e.Bounds;bounds.X+=6;bounds.Width-=8;
   TextRenderer.DrawText(e.Graphics,combo.GetItemText(combo.Items[e.Index]),combo.Font,bounds,
    selected?Color.White:ink,TextFormatFlags.VerticalCenter|TextFormatFlags.SingleLine|TextFormatFlags.EndEllipsis|TextFormatFlags.NoPrefix);
  };
 }
 void ChooseTheme(bool night){
  try{
   Directory.CreateDirectory(Path.GetDirectoryName(ThemePath));
   File.WriteAllText(ThemePath,night?"dark":"light");
  }catch(Exception){MessageBox.Show(this,"Rejimni saqlab bo‘lmadi.");}
  dark=night;StyleWindow(this);RenderCards();
 }
 class TestTypeList:ComboBox{
  public void OpenList(){OnDropDown(EventArgs.Empty);}
  public void ConfirmChoice(){OnSelectionChangeCommitted(EventArgs.Empty);}
  public bool HasCheck(int index,Color checkColor){
   using(var bitmap=new Bitmap(140,32))
   using(var graphics=Graphics.FromImage(bitmap)){
    var state=index==SelectedIndex?DrawItemState.Selected:DrawItemState.None;
    OnDrawItem(new DrawItemEventArgs(graphics,Font,new Rectangle(0,0,140,32),index,state));
    for(int x=114;x<132;x++)for(int y=8;y<24;y++)
     if(bitmap.GetPixel(x,y).ToArgb()==checkColor.ToArgb())return true;
    return false;
   }
  }
 }
 void Settings(object sender,EventArgs args){
  var menu=new ContextMenuStrip{BackColor=surface,ForeColor=ink,ShowImageMargin=false,ShowCheckMargin=true};
  foreach(bool night in new[]{false,true}){
   bool choice=night;
   var item=new ToolStripMenuItem(night?"Tungi rejim":"Kunduzgi rejim"){Checked=night==dark,ForeColor=ink};
   item.Click+=delegate{ChooseTheme(choice);};
   menu.Items.Add(item);
  }
  menu.Items.Add(new ToolStripSeparator());
  var network=new ToolStripMenuItem("Mahalliy tarmoq serveri va web-admin"){ForeColor=ink};
  network.Click+=delegate{LocalNetworkSettings();};
  menu.Items.Add(network);
  menu.Closed+=delegate{BeginInvoke(new Action(menu.Dispose));};
  var button=(Button)sender;menu.Show(button,0,button.Height);
 }
 ComboBox typeFilter=new ComboBox{DropDownStyle=ComboBoxStyle.DropDownList};
 static readonly string[] standardTypes={"Tashkilot","Mahalla","MTT","Maktab","Oilaviy poliklinika","Boshqa"};
 string[] AllTypes(){
  return standardTypes.Concat(types.Values).Where(t=>t!="").Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
 }
 void RefreshTypes(){
  string previous=typeFilter.Text;
  typeFilter.BeginUpdate();typeFilter.Items.Clear();
  typeFilter.Items.AddRange(new[]{"Barcha turlar","Belgilanmagan"});
  typeFilter.Items.AddRange(AllTypes());
  typeFilter.SelectedIndex=Math.Max(0,typeFilter.Items.IndexOf(previous));
  typeFilter.EndUpdate();
 }
 bool MatchesType(string[] a){
  if(typeFilter.SelectedIndex<=0)return true;
  string kind=OrgType(a);
  return typeFilter.SelectedIndex==1?kind=="":String.Equals(kind,(string)typeFilter.SelectedItem,StringComparison.OrdinalIgnoreCase);
 }
 static readonly Icon BrandIcon=Icon.ExtractAssociatedIcon(Application.ExecutablePath);
 static PictureBox BrandMark(int x,int y){return new PictureBox{Bounds=new Rectangle(x,y,32,32),SizeMode=PictureBoxSizeMode.Zoom,Image=BrandIcon.ToBitmap()};}
 App(){
  Icon=BrandIcon;
  Text="Tashkilotlar Plus  •  "+Release.Number+(userName==null?"":"  •  "+userName);Font=new Font("Segoe UI",10);
  BackColor=Color.FromArgb(242,246,249);StartPosition=FormStartPosition.CenterScreen;
  MinimumSize=new Size(960,540);ClientSize=new Size(1160,690);
  var heading=Caption("Tashkilotlar",22,20,175,45);
  heading.Font=new Font("Segoe UI",20,FontStyle.Bold);
  SetupBell();
  var settings=ActionButton("Sozlamalar",285,26,140,Settings);
  int[] left={24,168,415,607}, widths={132,235,180,200};
  var typeLabel=Caption("Tashkilot turi",491,162,111,32);
  typeLabel.Font=new Font("Segoe UI",9,FontStyle.Regular);
  typeLabel.TextAlign=ContentAlignment.MiddleCenter;
  typeFilter.AccessibleName=typeLabel.Text;
  typeLabel.Click+=delegate{typeFilter.Focus();typeFilter.DroppedDown=true;};
  typeFilter.SetBounds(603,165,186,30);
  typeFilter.DropDownWidth=260;
  typeFilter.Font=new Font("Segoe UI",11);
  typeFilter.SelectionChangeCommitted+=delegate{Filter();};
  Controls.Add(typeFilter);
  var fieldLabels=new Label[q.Length];
  for(int i=0;i<q.Length;i++){
   fieldLabels[i]=Caption(new[]{"INN (STIR)","Tashkilot nomi","Foydalanuvchi nomi","Telefon raqami"}[i],left[i],92,widths[i],24);
   q[i].SetBounds(left[i],119,widths[i],30);q[i].Font=new Font("Segoe UI",12);
   Controls.Add(q[i]);q[i].TextChanged+=delegate{Filter();};
  }
  var clear=ActionButton("Tozalash",819,116,110,delegate{ClearFields();});
  count=Caption("",24,162,205,32);count.ForeColor=teal;
  var scriptLabel=Caption("krill/lotin",235,162,100,32);
  mode.SetBounds(340,165,140,30);mode.DropDownStyle=ComboBoxStyle.DropDownList;
  mode.Items.AddRange(new[]{"Asl nusxa","Lotin","Кирилл"});mode.SelectedIndex=0;
  Controls.Add(mode);mode.SelectedIndexChanged+=delegate{RenderCards();};
  status=Caption("",285,64,644,24);
  requests=ActionButton("So‘rovlar",600,26,150,ReviewRequests);
  requests.Visible=false;
  historyButton=ActionButton("Tarix",801,161,127,delegate{ToggleHistory();});
  edit=ActionButton("Tahrirlash",438,26,150,EditRecord);
  erase=ActionButton("Tarixni tozalash",438,26,150,delegate{
   if(MessageBox.Show("Tarixdagi yozuv o‘chirilsinmi?","Tarix",MessageBoxButtons.YesNo)==DialogResult.Yes){
    history.Clear();RenderCards();SaveHistory();
   }
  });
  updateButton=ActionButton("Yangilash",0,0,130,UpdateApp);
  updateButton.Visible=false;
  updateButton.Font=new Font("Segoe UI",9,FontStyle.Bold);
  captionHost.Controls.Add(updateButton);
  updateButton.Left=0;
  updateButton.BackColor=Color.FromArgb(25,103,226);
  updateButton.FlatAppearance.MouseOverBackColor=Color.FromArgb(40,125,244);
  updateButton.Height=26;
  RoundButton(updateButton);
  LocationChanged+=delegate{PositionUpdate();};
  SizeChanged+=delegate{PositionUpdate();};
  VisibleChanged+=delegate{PositionUpdate();};
  updateTimer.Tick+=delegate{CheckRelease();};
  syncTimer.Tick+=async delegate{await SyncCycle();};
  Shown+=async delegate{
   if(testing)return;
   edit.Enabled=false;
   try{edit.Enabled=canEdit=ReadProfile(LocalPrefix+".access")=="edit";}catch(IOException){}
   CheckRelease();updateTimer.Start();syncTimer.Start();
   await SyncCycle();
  };
  Disposed+=delegate{LanServer.Stop();syncTimer.Dispose();updateTimer.Dispose();captionHost.Dispose();};
  scroll.SetBounds(1126,207,21,462);
  scroll.Anchor=AnchorStyles.Right|AnchorStyles.Top|AnchorStyles.Bottom;
  Controls.Add(scroll);
  scroll.ValueChanged+=delegate{Scrolled();};
  board.Paint+=DrawPages;
  board.MouseClick+=ClickPage;
  board.MouseMove+=(sender,e)=>{int i;var cell=Hit(e.Location,out i);board.Cursor=cell!=null&&cell.Value!=""?Cursors.Hand:Cursors.Default;};
  ReadHistory();
  board.SetBounds(16,207,1104,462);
  board.Anchor=AnchorStyles.Top|AnchorStyles.Bottom|AnchorStyles.Left|AnchorStyles.Right;
  Controls.Add(board);
  try{dark=File.Exists(ThemePath)&&File.ReadAllText(ThemePath)=="dark";}catch(IOException){}
  var sidebar=new Panel{Dock=DockStyle.Left,Width=168,BackColor=Color.FromArgb(27,43,70)};
  Controls.Add(sidebar);
  var brand=new Label{Text="Tashkilotlar Plus",Bounds=new Rectangle(53,16,113,52),
   ForeColor=Color.White,Font=new Font("Segoe UI",13,FontStyle.Bold),Tag="brand"};
  sidebar.Controls.Add(brand);sidebar.Controls.Add(BrandMark(13,23));
  var import=ActionButton("+ Exceldan qo‘shish",0,0,144,ImportReport);
  Button[] navigation={historyButton,edit,erase,requests,settings,import};
  int[] rows={92,142,142,244,302,192};
  for(int i=0;i<navigation.Length;i++){
   var item=navigation[i];sidebar.Controls.Add(item);
   item.SetBounds(12,rows[i],144,40);item.TextAlign=ContentAlignment.MiddleLeft;
   item.Padding=new Padding(10,0,0,0);item.BackColor=Color.FromArgb(44,65,94);
   RoundButton(item);
  }
  var filters=new Panel{Tag="surface"};
  Controls.Add(filters);
  foreach(Control item in fieldLabels.Cast<Control>().Concat(q).Concat(new Control[]{clear,typeLabel,typeFilter,scriptLabel,mode}))
   filters.Controls.Add(item);
  StyleOptions(typeFilter,true);StyleOptions(mode);
  var searchFrames=q.Select(input=>FramedField(input,filters)).ToArray();
  var typeFrame=FramedField(typeFilter,filters);var modeFrame=FramedField(mode,filters);
  typeLabel.BringToFront();
  Action layout=delegate{
   int x=sidebar.Width+18,w=ClientSize.Width-x-18;
   heading.SetBounds(x,12,230,44);bell.SetBounds(ClientSize.Width-58,20,33,28);
   filters.SetBounds(x,68,w,135);
   int space=w-146, pos=14;
   int[] percent={17,34,27,22};
   for(int i=0;i<q.Length;i++){
    int width=space*percent[i]/100;
    fieldLabels[i].SetBounds(pos,10,width-10,23);
    searchFrames[i].SetBounds(pos,34,width-10,37);pos+=width;
   }
   clear.SetBounds(w-122,32,108,38);
   typeFrame.SetBounds(14,83,282,48);typeLabel.SetBounds(25,74,84,17);
   scriptLabel.SetBounds(320,84,98,30);modeFrame.SetBounds(422,80,132,40);
   count.SetBounds(x,208,210,32);status.SetBounds(x+218,208,w-218,32);
   board.SetBounds(x,246,w-23,Math.Max(100,ClientSize.Height-260));
   scroll.SetBounds(x+w-19,246,19,board.Height);
  };
  board.Anchor=scroll.Anchor=AnchorStyles.Top|AnchorStyles.Left;
  layout();ClientSizeChanged+=delegate{layout();};
  StyleWindow(this);LoadData(null);
  board.SizeChanged+=delegate{RenderCards();};
  Shown+=delegate{Application.AddMessageFilter(this);q[0].Focus();};
  FormClosed+=delegate{Application.RemoveMessageFilter(this);};
 }
 void ClearFields(){browsing=false;typeFilter.SelectedIndex=0;foreach(var t in q)t.Clear();Filter();q[0].Focus();}
 void LoadData(string path){
  List<string[]> loaded;
  string file;
  using(Stream stream=path==null?typeof(App).Assembly.GetManifestResourceStream("data"):File.Open(path,FileMode.Open,FileAccess.Read,FileShare.ReadWrite))
  using(var hash=System.Security.Cryptography.SHA256.Create()){
   file=pathHistory+"."+BitConverter.ToString(hash.ComputeHash(stream))+".xml";
   stream.Position=0;
   loaded=Read(stream);
  }
  // Keep existing indices stable for saved edits.
  var chairs=new Dictionary<int,string[]>();

  if(path==null){
   using(var stream=typeof(App).Assembly.GetManifestResourceStream("mahalla")){
    foreach(var row in XElement.Load(stream).Elements("row")){
     var record=new[]{(string)row.Attribute("C"),(string)row.Attribute("B"),
      (string)row.Attribute("D"),(string)row.Attribute("E"),"MFY raisi"};
     int index=loaded.FindIndex(a=>a[0]==record[0]);
     if(index<0)loaded.Add(record);
     else{
      chairs[index]=record;

      loaded[index]=record;
     }
    }
   }
  }
  var indices=new HashSet<int>();
  int originalCount=loaded.Count;
  var links=new XElement("sync");
  var savedTypes=new Dictionary<string,string>();
  if(File.Exists(file)){
   var edits=XElement.Load(file);
   if(edits.Element("sync")!=null)links=new XElement(edits.Element("sync"));
   ReadPrivateHistory(links);
   foreach(var type in edits.Elements("type"))savedTypes[(string)type.Attribute("key")]=type.Value;
   foreach(var row in edits.Elements("row")){
    int i=(int)row.Attribute("i");
    if(i<0||i>100000)throw new InvalidDataException();
    while(loaded.Count<=i)loaded.Add(null);
    if((bool?)row.Attribute("deleted")==true){
     loaded[i]=null;indices.Add(i);continue;
    }
    var values=row.Elements("v").Select(v=>v.Value).ToArray();
    values=Upgrade(values);
    if(values.Length<5||(values.Length-2)%3!=0)throw new InvalidDataException("Saqlangan yozuvni o‘qib bo‘lmadi.");
    loaded[i]=values;indices.Add(i);
   }
  }
  foreach(int existingMahalla in chairs.Keys.Where(indices.Contains)){
   var chair=chairs[existingMahalla];
   var saved=loaded[existingMahalla];
   if(saved==null)continue;
   if(saved[0]==chair[0] && saved.Length==5 && saved.Skip(2).All(String.IsNullOrWhiteSpace))
    Array.Copy(chair,2,saved,2,3);
  }
  changed=indices;data=loaded;editsPath=file;types=savedTypes;
  LoadContracts();shared=path==null;syncState=links;baseCount=originalCount;
  workbook=Path.GetFileName(path);SetWindowTitle();
  if(shared)RefreshNotices();
  RefreshTypes();ClearFields();
 }
 static string[] Upgrade(string[] a){return a.Length==4?a.Concat(new[]{""}).ToArray():a;}
 static string PhoneDigits(string value){return Regex.Replace(value,@"[^0-9]","");}
 static bool PhoneMatches(string field,string digits){
  if(digits=="")return true;
  foreach(string number in Regex.Split(field,@"[\r\n,;/|]+")){
   var stored=PhoneDigits(number);
   if(stored.Length==9&&digits.StartsWith("998")&&digits.Length>3)stored="998"+stored;
   if(stored.Contains(digits))return true;
  }
  return false;
 }
 static int FindUser(string[] a,string key,string phone=""){
  for(int i=2;i<a.Length;i+=3)
   if(Norm(a[i]).Contains(key)&&PhoneMatches(a[i+1],phone))return i;
  return -1;
 }


 IEnumerable<string[]> SearchEditor(string query){
  var terms=Regex.Split(query,@"\s+").Select(Norm).Where(t=>t!="").ToArray();
  var seen=new HashSet<string>();
  return data.Where(a=>a!=null&&terms.Length>0&&terms.All(t=>Norm(a[0]).Contains(t)||Norm(a[1]).Contains(t)||FindUser(a,t)>=0)&&seen.Add(String.Join("\t",a)));
 }
 static bool ContactCharacters(int col,string value){
  return Regex.IsMatch(value,col==1?@"\A[+0-9 ()-]+\z":@"\A[\p{L}\p{M} '‘’ʻʼ`-]+\z");
 }
 static bool ValidContact(int col,string value){
  if(String.IsNullOrWhiteSpace(value))return true;
  if(col==1)return Regex.IsMatch(value,@"\A\+?[0-9 ()-]+\z")&&Regex.IsMatch(value,"[0-9]");
  return ContactCharacters(col,value)&&Regex.IsMatch(value,@"[\p{Lu}\p{Ll}\p{Lt}\p{Lo}]");
 }
 bool editorTest;
 void EditRecord(object sender,EventArgs e){
  if(!testing&&!canEdit)return;
  using(var d=new Form{Text="Ma’lumotlarni tahrirlash",StartPosition=FormStartPosition.CenterParent,Font=Font,BackColor=BackColor,ClientSize=new Size(950,558),FormBorderStyle=FormBorderStyle.FixedDialog,MaximizeBox=false,MinimizeBox=false}){
   Action<string,int,int,int> label=(v,x,y,w)=>d.Controls.Add(new Label{Text=v,Left=x,Top=y,Width=w,Height=24,ForeColor=navy});
   label("INN, tashkilot yoki foydalanuvchi nomi",18,18,340);
   var query=new TextBox{Left=18,Top=46,Width=330};
   var results=new ListBox{Left=18,Top=85,Width=330,Height=390,HorizontalScrollbar=true,IntegralHeight=false};
   var create=new Button{Text="+ Yangi tashkilot",Left=18,Top=485,Width=330,Height=40,BackColor=teal,ForeColor=Color.White};
   d.Controls.Add(create);
   var info=new Label{Left=18,Top=530,Width=330,ForeColor=teal};
   label("Tashkilot nomi",370,18,500);
   var org=new TextBox{Left=370,Top=46,Width=558,Height=66,Multiline=true,ScrollBars=ScrollBars.Vertical};
   label("INN (STIR)",370,122,230);
   label("Tashkilot turi",620,122,300);
   var kind=new ComboBox{Left=620,Top=148,Width=308,DropDownStyle=ComboBoxStyle.DropDown};
   StyleOptions(kind,true);kind.Items.AddRange(AllTypes());
   d.Controls.Add(kind);
   var inn=new TextBox{Left=370,Top=148,Width=230};
   var remove=new Button{Text="Tashkilotni o‘chirish",Left=370,Top=485,Width=245,Height=40,BackColor=Color.Firebrick,ForeColor=Color.White};
   d.Controls.Add(remove);
   label("Foydalanuvchilar",370,199,250);
   var plus=new Button{Text="+",Left=872,Top=184,Width=56,Height=38,Font=titleFont,BackColor=teal,ForeColor=Color.White};
   var table=new DataGridView{Left=370,Top=230,Width=558,Height=235,AllowUserToAddRows=false,AllowUserToDeleteRows=false,RowHeadersVisible=false,AutoSizeColumnsMode=DataGridViewAutoSizeColumnsMode.Fill,BackgroundColor=Color.White,ColumnHeadersHeight=48,EditMode=DataGridViewEditMode.EditOnEnter};
   table.RowTemplate.Height=32;
   foreach(string k in new[]{"Foydalanuvchi nomi","Telefon raqami","Lavozimi yoki vazifasi"}){
    int col=table.Columns.Add(k,k);table.Columns[col].SortMode=DataGridViewColumnSortMode.NotSortable;
   }
   var dropContact=new DataGridViewButtonColumn{
    Name="RemoveContact",HeaderText="",Text="×",UseColumnTextForButtonValue=true,
    ToolTipText="Foydalanuvchini tashkilotdan olib tashlash",FlatStyle=FlatStyle.Flat,
    AutoSizeMode=DataGridViewAutoSizeColumnMode.None,Width=38,Resizable=DataGridViewTriState.False,
    DefaultCellStyle=new DataGridViewCellStyle{BackColor=Color.Firebrick,ForeColor=Color.White,
     SelectionBackColor=Color.DarkRed,SelectionForeColor=Color.White,Alignment=DataGridViewContentAlignment.MiddleCenter}
   };
   table.Columns.Add(dropContact);
   var save=new Button{Text="Saqlash",Left=780,Top=485,Width=148,Height=40,BackColor=teal,ForeColor=Color.White};
   var notice=new Label{Left=370,Top=529,Width=558,Height=28,ForeColor=teal,Text="Chap tomondan tashkilotni tanlang."};
   d.Controls.AddRange(new Control[]{query,results,info,org,inn,plus,table,notice,save});
   string[] current=null;
   Draft selected=null;
   var queued=new Dictionary<string[],Draft>();
   Func<string[]> snapshot=()=>{
    var values=new List<string>{inn.Text.Trim(),org.Text.Trim()};
    foreach(DataGridViewRow row in table.Rows){
     var cells=row.Cells.Cast<DataGridViewCell>().Take(3).Select(c=>
      (c==table.CurrentCell&&table.IsCurrentCellInEditMode&&table.EditingControl!=null
       ?table.EditingControl.Text:Convert.ToString(c.Value)).Trim()).ToArray();
     if(cells.Any(v=>v!=""))values.AddRange(cells);
    }
    if(values.Count==2)values.AddRange(new[]{"","",""});
    return values.ToArray();
   };
   Func<bool> valid=()=>{
    if(current==null||Norm(org.Text)==""||
       (inn.Text.Trim()!=current[0]&&inn.Text.Trim()!=""&&!Regex.IsMatch(inn.Text.Trim(),@"^[0-9]{9}$")))return false;
    var fields=snapshot();
    if(selected==null&&current.SequenceEqual(fields)&&kind.Text.Trim()==OrgType(current))return false;
    for(int i=2;i<fields.Length;i++)
     if((i>=current.Length||fields[i]!=current[i])&&!ValidContact((i-2)%3,fields[i]))return false;
    return true;
   };
   Action validate=()=>{
    if(d.Disposing||table.Disposing||table.IsDisposed)return;
    save.Enabled=valid();
    save.BackColor=save.Enabled?teal:Color.Gray;
   };
   EventHandler changedText=delegate{validate();};
   KeyPressEventHandler filterInput=(o,args)=>{
    if(!Char.IsControl(args.KeyChar)&&table.CurrentCell!=null)
     args.Handled=!ContactCharacters(table.CurrentCell.ColumnIndex,args.KeyChar.ToString());
   };
   table.EditingControlShowing+=(o,args)=>{
    args.Control.TextChanged-=changedText;
    args.Control.TextChanged+=changedText;
    args.Control.KeyPress-=filterInput;
    args.Control.KeyPress+=filterInput;
   };
   table.CellValueChanged+=delegate{validate();};
   table.CellEndEdit+=delegate{validate();};
   table.RowsAdded+=delegate{validate();};
   table.RowsRemoved+=delegate{validate();};
   DataGridViewCellEventHandler removeContact=(o,args)=>{
    if(args.ColumnIndex!=dropContact.Index||args.RowIndex<0||current==null||!table.EndEdit())return;
    table.Rows.RemoveAt(args.RowIndex);
    validate();
    notice.Text=save.Enabled?"Qator olib tashlandi. O‘zgarishni saqlash uchun “Saqlash”ni bosing.":"Qator olib tashlandi.";
   };
   table.CellContentClick+=removeContact;
   org.TextChanged+=changedText;inn.TextChanged+=changedText;kind.TextChanged+=changedText;
   Func<string[]> collect=()=>{
    table.EndEdit();
    return snapshot();
   };
   Func<bool> clean=()=>current==null||(current.SequenceEqual(collect())&&kind.Text.Trim()==(selected==null?OrgType(current):selected.kind));
   Func<bool> leave=()=>clean()||MessageBox.Show(d,"Saqlanmagan o‘zgarishlardan voz kechilsinmi?","Tahrirlash",MessageBoxButtons.YesNo)==DialogResult.Yes;
   Action<string[]> show=a=>{
    table.EndEdit();
    selected=null;
    if(a!=null)queued.TryGetValue(a,out selected);
    current=a;org.Enabled=inn.Enabled=table.Enabled=plus.Enabled=remove.Enabled=a!=null;
    remove.Visible=selected==null&&(canDelete||testing);
    kind.Enabled=a!=null;kind.Text=a==null?"":selected==null?OrgType(a):selected.kind;
    org.Text=a==null?"":a[1];inn.Text=a==null?"":a[0];table.Rows.Clear();
    if(a!=null)for(int i=2;i<a.Length;i+=3)table.Rows.Add(a[i],a[i+1],a[i+2]);
    validate();
    notice.Text=a==null?"Chap tomondan tashkilotni tanlang.":selected!=null?"Qurilmada saqlangan tahrir.":!online?"Oflayn · internet qaytgach avtomatik yuboriladi.":shared?(canDelete||roleLabel=="Doimiy ruxsat"?"O‘zgarishlar tasdiqsiz saqlanadi.":"Saqlash orqali administratorga so‘rov yuboriladi."):"Alohida Excel fayli. Asosiy ro‘yxatga qayting.";
   };
   var found=new List<string[]>();bool busy=false;
   Action refresh=()=>{
    busy=true;results.BeginUpdate();results.Items.Clear();found=SearchEditor(query.Text).ToList();
    queued.Clear();
    try{
     foreach(var draft in Drafts()){
      var link=syncState.Elements("link").FirstOrDefault(x=>(string)x.Attribute("id")==draft.id);
      int pos=link==null&&Regex.IsMatch(draft.id,@"^b[0-9]+$")?int.Parse(draft.id.Substring(1)):link==null?-1:(int)link.Attribute("i");
      bool matched=pos>=0&&pos<data.Count&&found.Remove(data[pos]);
      if(!matched&&query.Text.Trim()!=""&&!Norm(String.Join(" ",draft.values.Concat(draft.old))).Contains(Norm(query.Text)))continue;
      queued[draft.values]=draft;
      found.Insert(0,draft.values);
     }
    }catch(Exception){notice.Text="Oflayn tahrirlarni o‘qib bo‘lmadi.";}
    foreach(var a in found)results.Items.Add((queued.ContainsKey(a)?"[Navbat] ":"")+a[0]+"   "+a[1]+"   "+a[2]);
    results.EndUpdate();busy=false;info.Text="Topildi   "+found.Count;
   };
   query.TextChanged+=delegate{if(current!=null&&clean())show(null);refresh();};
   results.SelectedIndexChanged+=delegate{
    if(busy||results.SelectedIndex<0)return;
    var target=found[results.SelectedIndex];
    if(leave())show(target);
    else{busy=true;results.SelectedIndex=found.IndexOf(current);busy=false;}
   };
   EventHandler addUser=delegate{
    table.EndEdit();int i=table.Rows.Add("","","");
    table.CurrentCell=table[0,i];table.BeginEdit(true);
   };
   plus.Click+=addUser;
   create.Click+=delegate{
    if(!leave())return;
    results.ClearSelected();show(new[]{"","","","",""});remove.Enabled=false;
    org.Focus();
   };
   EventHandler commit=async delegate{
    if(!table.EndEdit()||!valid()){validate();return;}
    var v=collect();
    if(Norm(v[1])==""){MessageBox.Show(d,"Tashkilot nomini kiriting.");return;}
    if(v[0]!=current[0]&&v[0]!=""&&!Regex.IsMatch(v[0],@"^[0-9]{9}$")){MessageBox.Show(d,"INN 9 ta raqamdan iborat bo‘lishi kerak.");return;}
    try{
     if(!testing&&(!clean()||selected!=null)){
      if(!shared){MessageBox.Show(d,"Tahrirlash uchun asosiy ro‘yxatni oching.");return;}
      d.Enabled=false;
      try{
       if(uploading)throw new Exception("Tahrirlar yuborilmoqda. Birozdan so‘ng qayta saqlang.");
       var original=current;
       if(selected!=null){
        if(!Drafts().Any(x=>x.rev==selected.rev))throw new Exception("Bu tahrir navbatdan chiqdi. Tahrirlash oynasini qayta oching.");
        if(selected.old.Length==0)original=new[]{"","","","",""};
        else{
         var row=syncState.Elements("link").FirstOrDefault(x=>(string)x.Attribute("id")==selected.id);
         original=row==null?selected.old:data[(int)row.Attribute("i")];
         if(original==null)throw new Exception("Tashkilot o‘chirilgan. Tahrir qurilmada qoldi.");
        }
       }
       string answer=await SubmitRecord(original,v,kind.Text.Trim(),selected);
       if(answer=="offline"){
        show(null);refresh();notice.Text=online?"Server band. Tahrir navbatda, avtomatik qayta yuboriladi.":"Qurilmada saqlandi. Internet qaytgach yuboriladi.";return;
       }
       if(answer=="pending"){
        show(null);refresh();notice.Text="So‘rov yuborildi. Administrator tasdig‘ini kuting.";return;
       }
       show(v);refresh();busy=true;results.SelectedIndex=found.IndexOf(v);busy=false;
       notice.Text="O‘zgarishlar saqlandi.";return;
      }finally{d.Enabled=true;}
     }
     if(testing&&!clean())SaveRecord(current,v,kind.Text.Trim());
     else v=current;
     show(v);refresh();busy=true;results.SelectedIndex=found.IndexOf(v);busy=false;
     notice.Text="O‘zgarish kiritilmadi.";
    }catch(Exception ex){MessageBox.Show(d,RequestError(ex));}
   };
   save.Click+=commit;
   remove.Click+=async delegate{
    if(current==null||!canDelete||!shared)return;
    string prompt=current[1]+"\nINN (STIR)  "+current[0]+"\n\nTashkilot va unga biriktirilgan barcha foydalanuvchilar umumiy ro‘yxatdan o‘chirilsinmi?\nExcel fayli o‘zgarmaydi.";
    if(!clean())prompt+="\nSaqlanmagan o‘zgarishlar ham yo‘qoladi.";
    if(MessageBox.Show(d,prompt,"Tashkilotni o‘chirish",MessageBoxButtons.YesNo,MessageBoxIcon.Warning,MessageBoxDefaultButton.Button2)!=DialogResult.Yes)return;
    try{
     d.Enabled=false;
     await SubmitRecord(current,null,OrgType(current));
     show(null);refresh();notice.Text="Tashkilot o‘chirildi.";
    }catch(Exception ex){MessageBox.Show(d,RequestError(ex));}finally{d.Enabled=true;}
   };
   if(editorTest){
    d.ShowInTaskbar=false;d.StartPosition=FormStartPosition.Manual;d.Location=new Point(-8000,-8000);d.Show();
    query.Text="123456789";results.SelectedIndex=0;
    if(save.Enabled)throw new Exception("Unchanged record");
    var beforeRemoval=current;
    removeContact(table,new DataGridViewCellEventArgs(dropContact.Index,0));
    if(!save.Enabled||!collect().SequenceEqual(current.Take(2).Concat(current.Skip(5))))throw new Exception("Wrong contact removed");
    removeContact(table,new DataGridViewCellEventArgs(dropContact.Index,0));
    if(!save.Enabled||!collect().SequenceEqual(current.Take(2).Concat(new[]{"","",""})))throw new Exception("Last contact removal");
    show(beforeRemoval);
    for(int col=0;col<3;col++){
     int i=table.Rows.Add("","","");
     table[col,i].Value=col==1?"+998979992700":"Ali";
     if(!save.Enabled)throw new Exception("Single field rejected");
     removeContact(table,new DataGridViewCellEventArgs(dropContact.Index,i));
     if(save.Enabled)throw new Exception("Reverted edit");
    }
    table[1,0].Value="998900000000";
    if(!save.Enabled)throw new Exception("Valid contacts rejected");
    table.CurrentCell=table[1,0];table.BeginEdit(false);
    var input=(TextBox)table.EditingControl;
    input.Text="test";
    if(save.Enabled)throw new Exception("Invalid pasted phone");
    input.Text="998900000000";
    if(!save.Enabled)throw new Exception("Valid live phone rejected");
    table.EndEdit();
    kind.SelectedItem="Tashkilot";
    addUser(null,EventArgs.Empty);table.EndEdit();table.CurrentCell=null;
    int last=table.Rows.Count-1;
    if(!save.Enabled)throw new Exception("Empty row blocked edit");
    table[0,last].Value="O‘ktam Yo‘ldoshev";table[1,last].Value="0012345";table[2,last].Value="Бош ҳисобчи";
    if(!save.Enabled)throw new Exception("Unicode contact rejected");
    for(int col=0;col<3;col++){
     var original=table[col,last].Value;
     foreach(string bad in new[]{col==1?"test":"1234",col==1?"90+123":"Ali1"}){
      table[col,last].Value=bad;
      if(save.Enabled)throw new Exception("Invalid contact accepted");
     }
     table[col,last].Value=original;
    }
    table[0,last].Value="Uchinchi ism";table[1,last].Value="909999999";table[2,last].Value="Menejer";
    commit(null,EventArgs.Empty);table.EndEdit();d.Close();return;
   }
   d.FormClosing+=(o,args)=>{if(!revoked&&!leave())args.Cancel=true;};
   show(null);refresh();
   if(matches.Count>0){
    var active=matches[activeIndex];query.Text=active[0]!=""?active[0]:active[1];
    results.SelectedIndex=found.IndexOf(active);
   }
   d.Shown+=delegate{query.Focus();query.SelectAll();};
   StyleWindow(d);d.ShowDialog(this);
  }
 }

 void SaveRecord(string[] old,string[] values,string kind=null,string approved=null,string serverId=null){
  var nextTypes=new Dictionary<string,string>(types);
  if(values!=null&&kind!=null)nextTypes[TypeKey(values)]=kind;
  var indices=new HashSet<int>(changed);
  var updated=new List<string[]>(data);
  var links=new XElement(syncState);
  if(old[1]==""){
   if(data.Any(a=>a!=null&&(values[0]!=""?a[0]==values[0]:Norm(a[1])==Norm(values[1]))))throw new Exception("Tashkilot ro‘yxatda mavjud.");
   indices.Add(updated.Count);
   QueueRow(links,updated.Count,values,kind);
   updated.Add(values);
  }else for(int i=0;i<data.Count;i++)if(data[i]!=null&&data[i].SequenceEqual(old)){
   updated[i]=values;indices.Add(i);
   if(approved==null||i==data.FindIndex(a=>a!=null&&a.SequenceEqual(old)))QueueRow(links,i,values,kind);
  }
  if(approved!=null){
   var entry=links.Elements().First(a=>(string)a.Attribute("id")==serverId||((int)a.Attribute("i")==data.Count&&old[1]==""));
   entry.SetAttributeValue("id",serverId);entry.SetAttributeValue("rev",approved);entry.SetAttributeValue("pending",null);
   if(values!=null)entry.Elements("change").Last().SetAttributeValue("id",approved);
  }
  Persist(updated,indices,nextTypes,links);
  AfterSave(old,values);
 }
 void Persist(List<string[]> updated,HashSet<int> indices,Dictionary<string,string> nextTypes,XElement links){
  Directory.CreateDirectory(Path.GetDirectoryName(editsPath));
  string temp=editsPath+"."+Guid.NewGuid()+".tmp";
  // Keep deleted row indices so later edits still refer to the original Excel rows.
  var root=new XElement("edits",indices.Select(i=>new XElement("row",new XAttribute("i",i),
   updated[i]==null?(object)new XAttribute("deleted",true):updated[i].Select(v=>new XElement("v",v)))));
  foreach(var pair in nextTypes)root.Add(new XElement("type",new XAttribute("key",pair.Key),pair.Value));
  root.Add(PrivateHistory(links));
  try{
   root.Save(temp);
   if(File.Exists(editsPath))File.Replace(temp,editsPath,null);else File.Move(temp,editsPath);
  }finally{if(File.Exists(temp))File.Delete(temp);}
  changed=indices;data=updated;types=nextTypes;syncState=links;
  if(shared)RefreshNotices();
  RefreshTypes();
 }
 void AfterSave(string[] old,string[] values){
  if(values!=null&&!MatchesType(values))typeFilter.SelectedIndex=OrgType(values)==""?1:typeFilter.FindStringExact(OrgType(values));
  history.RemoveAll(a=>a.SequenceEqual(old)||(values!=null&&a.SequenceEqual(values)));
  if(values==null){
   Filter();SaveHistory();status.Text="Tashkilot o‘chirildi.";return;
  }
  history.Clear();history.Add(values);
  Filter();
  if(!matches.Contains(values)){
   foreach(var t in q)t.Clear();
   if(Norm(values[0])!="")q[0].Text=values[0];else q[1].Text=values[1];
  }
  GoTo(matches.FindIndex(a=>a.SequenceEqual(values)));
  status.Text="O‘zgarishlar saqlandi.";SaveHistory();
 }
 void Filter(){
  string inn=Norm(q[0].Text),name=Norm(q[2].Text);
  string phone=PhoneDigits(q[3].Text);
  if(phone.StartsWith("00998"))phone=phone.Substring(2);
  if(phone==""&&q[3].Text.Any(char.IsLetter))phone="invalid";
  var words=Regex.Split(q[1].Text,@"\s+").Select(Norm).ToArray();
    browsing=false;matches.Clear();
  var unique=new HashSet<string>();
  {
   foreach(var a in data){
    if(a==null)continue;
    if(!MatchesType(a)||!Norm(a[0]).Contains(inn)||FindUser(a,name,phone)<0||!words.All(Norm(a[1]).Contains))continue;
    var item=a;
    if(unique.Add(String.Join("\t",item)))matches.Add(item);
   }
  }
  RenderCards(0);
 }
 public bool PreFilterMessage(ref Message m){
  if(m.Msg!=0x20A||ActiveForm!=this||mode.DroppedDown||typeFilter.DroppedDown||!board.RectangleToScreen(board.ClientRectangle).Contains(Cursor.Position))return false;
  int delta=(short)(m.WParam.ToInt64()>>16);
  if(!scroll.Visible)return false;
  scroll.Value=Math.Max(0,Math.Min(Limit,scroll.Value-delta*scroll.SmallChange/40));
  return true;
 }
 void ReadHistory(){
  try{
   if(File.Exists(pathHistory))history=XElement.Load(pathHistory).Elements("item").Select(x=>x.Elements("v").Select(v=>v.Value).ToArray()).Select(Upgrade).Where(a=>a.Length>=5&&(a.Length-2)%3==0).Take(1).ToList();
  }catch{status.Text="Tarixni o‘qib bo‘lmadi.";}
 }
 void SaveHistory(){
  try{
   Directory.CreateDirectory(Path.GetDirectoryName(pathHistory));
   new XElement("history",history.Select(a=>new XElement("item",a.Select(v=>new XElement("v",v))))).Save(pathHistory);
  }catch{status.Text="Tarix saqlanmadi.";}
 }
 void Remember(){
  if(browsing||matches.Count<=activeIndex)return;
  var item=matches[activeIndex];
  if(history.Count>0&&history[0].SequenceEqual(item))return;
  history.Clear();history.Add(item);SaveHistory();
 }
 void ToggleHistory(){
  if(!browsing){savedIndex=scroll.Value;savedPage=activeIndex;}
  browsing=!browsing;
  RenderCards(browsing?0:savedIndex);
  if(!browsing&&savedPage<pages.Count)SelectPage(savedPage);
 }
 void RenderCards(int position=-1){
  if(position<0)position=scroll.Value;
  var items=browsing?history:matches;
  historyButton.Text=browsing?"Qidiruvga qaytish":"Tarix";
  edit.Visible=!browsing&&shared;
  erase.Visible=browsing&&history.Count>0;
  pages.Clear();
  int offset=0;
  status.Text=items.Count>0?"Nusxa olish uchun qiymatni bosing.":"";
  for(int index=0;index<items.Count;index++){
   var a=items[index];
   string name=ConvertName(a[1]);
   int w=board.Width-6,gap=10;
   int phone=(w-4*gap)*28/100,role=(w-4*gap)*31/100;
   int person=w-4*gap-phone-role;
   int orgWidth=w-3*gap-phone;
   int top=Math.Max(82,Math.Max(Measure(name,titleFont,orgWidth),Measure(a[0],titleFont,phone))+54);
   var card=new Page{Top=offset};
   Color pale=dark?Color.FromArgb(30,58,67):Color.FromArgb(239,248,248);
   string kind=OrgType(a);
   Tile(card,(index+1)+". Tashkilot nomi"+(kind==""?"":"   •   "+kind),name,gap,gap,orgWidth,top,navy,true);
   Tile(card,"INN (STIR)",a[0],orgWidth+2*gap,gap,phone,top,navy,true);
   int y=top+2*gap;
   List<string> numbers;
   if(contracts.TryGetValue(a[0],out numbers)){
    string value=String.Join(", ",numbers);int height=54+Measure(value,valueFont,w-2*gap);
    Tile(card,"Shartnoma raqami",value,gap,y,w-2*gap,height,surface,false);y+=height+gap;
   }
   for(int u=2,row=0;u<a.Length;u+=3,row++){
    int height=54+Math.Max(Measure(a[u],valueFont,person),
     Math.Max(Measure(a[u+1],valueFont,phone),Measure(a[u+2],valueFont,role)));
    Color outer=row%2==0?surface:pale;
    Color center=row%2==0?pale:surface;
    Tile(card,(row+1)+". Foydalanuvchi nomi",a[u],gap,y,person,height,outer,false);
    Tile(card,"Telefon raqami",a[u+1],person+2*gap,y,phone,height,center,false);
    Tile(card,"Lavozimi yoki vazifasi",a[u+2],person+phone+3*gap,y,role,height,outer,false);
    y+=height+gap;
   }
   card.Height=y;
   pages.Add(card);offset+=y+18;
  }
  scroll.Maximum=Math.Max(0,offset-15);
  scroll.LargeChange=Math.Max(1,board.Height);
  scroll.SmallChange=32;
  scroll.Visible=Limit>0;
  scroll.Value=Math.Min(position,Limit);
  Scrolled();
 }
 int Measure(string value,Font font,int width){
  return TextRenderer.MeasureText(value==""?"—":value,font,new Size(width-54,10000),TextFormatFlags.WordBreak|TextFormatFlags.NoPrefix|TextFormatFlags.TextBoxControl).Height;
 }
 class DocumentPanel:Panel{public DocumentPanel(){DoubleBuffered=true;ResizeRedraw=true;}}
 class Cell{
  public Rectangle Bounds;
  public string Key,Value;
  public Color Background;
  public bool Header;
 }
 class Page{
  public int Top,Height;
  public List<Cell> Cells=new List<Cell>();
 }
 List<Page> pages=new List<Page>();
 int activeIndex;
 int Limit{get{return Math.Max(0,scroll.Maximum-scroll.LargeChange+1);}}
 void GoTo(int i){
  if(i<0||i>=pages.Count)return;
  scroll.Value=Math.Min(Limit,pages[i].Top);
  SelectPage(i);
 }
 void SelectPage(int index){
  activeIndex=index;
  count.Text=pages.Count==0?(browsing?"Tarix bo‘sh":"Tashkilot topilmadi"):
   (browsing?"Tarix   ":"Natija   ")+(index+1)+" / "+pages.Count;
  board.Invalidate();
 }
 void Scrolled(){
  int index=pages.FindLastIndex(p=>p.Top<=scroll.Value+Math.Min(80,board.Height/3));
  if(scroll.Value==Limit&&Limit>0)index=pages.Count-1;
  SelectPage(Math.Max(0,index));
 }
 void DrawPages(object sender,PaintEventArgs e){
  for(int i=0;i<pages.Count;i++){
   var page=pages[i];int y=page.Top-scroll.Value;
   if(y>=board.Height)break;
   if(y+page.Height<=0)continue;
   var g=e.Graphics;
   using(var shadow=new SolidBrush(dark?Color.FromArgb(10,20,30):Color.FromArgb(221,233,235)))g.FillRectangle(shadow,3,y+3,board.Width-6,page.Height);
   using(var bg=new SolidBrush(dark?Color.FromArgb(37,51,64):Color.White))g.FillRectangle(bg,0,y,board.Width-6,page.Height);
   foreach(var cell in page.Cells){
    var r=cell.Bounds;r.Offset(0,y);
    if(r.Bottom<0||r.Top>=board.Height)continue;
    using(var brush=new SolidBrush(cell.Background))g.FillRectangle(brush,r);
    var flags=TextFormatFlags.NoPrefix|TextFormatFlags.WordBreak|TextFormatFlags.TextBoxControl;
    TextRenderer.DrawText(g,cell.Key,keyFont,new Rectangle(r.X+22,r.Y+10,r.Width-44,26),
     cell.Header?Color.FromArgb(153,220,218):accent,TextFormatFlags.NoPrefix|TextFormatFlags.EndEllipsis|TextFormatFlags.SingleLine);
    TextRenderer.DrawText(g,cell.Value==""?"—":cell.Value,cell.Header?titleFont:valueFont,
     new Rectangle(r.X+22,r.Y+38,r.Width-44,r.Height-46),cell.Header?Color.White:ink,flags);
   }
   if(i==activeIndex)using(var pen=new Pen(teal,2))g.DrawRectangle(pen,1,y+1,board.Width-8,page.Height-2);
  }
 }
 Cell Hit(Point p,out int index){
  int y=p.Y+scroll.Value;
  index=pages.FindLastIndex(page=>page.Top<=y);
  if(index<0)return null;
  var current=pages[index];
  return current.Cells.FirstOrDefault(c=>c.Bounds.Contains(p.X,y-current.Top));
 }
 void ClickPage(object sender,MouseEventArgs e){
  if(e.Button!=MouseButtons.Left)return;
  int i;var cell=Hit(e.Location,out i);
  if(i<0||e.Y+scroll.Value>=pages[i].Top+pages[i].Height)return;
  SelectPage(i);Remember();
  if(cell==null||cell.Value=="")return;
  try{Clipboard.SetText(cell.Value);status.Text="Nusxalandi ✓";}
  catch{status.Text="Nusxa olinmadi. Qayta bosing.";}
 }
 void Tile(Page card,string key,string value,int x,int y,int w,int h,Color bg,bool head){
  card.Cells.Add(new Cell{Key=key,Value=value,Bounds=new Rectangle(x,y,w,h),Background=bg,Header=head});
 }
 const string UpdateSite="https://tashkilot.vercel.app/";
 static string Digest(byte[] bytes){
  using(var sha=SHA256.Create())return BitConverter.ToString(sha.ComputeHash(bytes)).Replace("-","");
 }
 static Version Verify(string[] manifest){
  if(manifest.Length!=4)throw new InvalidDataException();
  using(var rsa=new RSACryptoServiceProvider()){
   rsa.PersistKeyInCsp=false;
   rsa.FromXmlString(Release.PublicKey);
   if(!rsa.VerifyData(Encoding.UTF8.GetBytes(String.Join("|",manifest.Take(3))),"SHA256",Convert.FromBase64String(manifest[3])))
    throw new InvalidDataException("Versiya imzosi noto‘g‘ri.");
  }
  return Version.Parse(manifest[0]);
 }
 static byte[] Unpack(string[] manifest,byte[] package){
  Verify(manifest);
  if(Digest(package)!=manifest[1])throw new InvalidDataException("Paket tekshiruvdan o‘tmadi.");
  using(var aes=Aes.Create()){
   aes.Key=Convert.FromBase64String(Release.Key);
   aes.IV=package.Take(16).ToArray();
   using(var decrypt=aes.CreateDecryptor()){
    byte[] result=decrypt.TransformFinalBlock(package,16,package.Length-16);
    if(Digest(result)!=manifest[2])throw new InvalidDataException("Dastur tekshiruvdan o‘tmadi.");
    return result;
   }
  }
 }
 // Keep the native caption, resize frame and Windows snap controls.
 [System.Runtime.InteropServices.DllImport("dwmapi.dll")]
 static extern int DwmSetWindowAttribute(IntPtr hwnd,int attribute,ref int value,int size);
 protected override void OnHandleCreated(EventArgs e){
  base.OnHandleCreated(e);
  int black=0,white=0xffffff;
  DwmSetWindowAttribute(Handle,35,ref black,4);
  DwmSetWindowAttribute(Handle,36,ref white,4);
 }
 class CaptionHost:Form{
  protected override bool ShowWithoutActivation{get{return true;}}
  protected override CreateParams CreateParams{
   get{var p=base.CreateParams;p.ExStyle|=0x08000080;return p;}
  }
 }
 readonly CaptionHost captionHost=new CaptionHost{FormBorderStyle=FormBorderStyle.None,
  ShowInTaskbar=false,StartPosition=FormStartPosition.Manual,BackColor=Color.Black,ClientSize=new Size(130,26)};
 bool updateAvailable;
 static bool testing;
 void SetUpdate(bool available){
  updateAvailable=available;
  updateButton.Visible=available;
  PositionUpdate();
 }
 bool positioning;
 void PositionUpdate(){
  if(positioning)return;
  positioning=true;
  try{PlaceCaption();}finally{positioning=false;}
 }
 void PlaceCaption(){
  if(captionHost.IsDisposed||IsDisposed||Disposing)return;
  if(!updateAvailable||!Visible||WindowState==FormWindowState.Minimized){
   captionHost.Hide();return;
  }
  var origin=PointToScreen(Point.Empty);
  int height=26;
  int margin=Math.Max(150,3*SystemInformation.CaptionButtonSize.Width+12);
  int width=updateButton.Width;
  captionHost.Bounds=new Rectangle(origin.X+ClientSize.Width-margin-width,origin.Y-height-3,width,height);
  if(!captionHost.Visible)captionHost.Show(this);
 }
 Button updateButton;
 Timer updateTimer=new Timer{Interval=15*60*1000};
 bool checking;
 void RoundButton(Button updateButton){
  using(var path=new System.Drawing.Drawing2D.GraphicsPath()){
   int w=updateButton.Width,h=updateButton.Height,d=Math.Min(24,h);
   path.AddArc(0,0,d,d,180,90);path.AddArc(w-d,0,d,d,270,90);
   path.AddArc(w-d,h-d,d,d,0,90);path.AddArc(0,h-d,d,d,90,90);
   path.CloseFigure();updateButton.Region=new Region(path);
  }
 }
 static bool IsNewer(Version version){return version>Version.Parse(Release.Number);}
 async void CheckRelease(){
  if(checking||!updateButton.Enabled)return;
  checking=true;
  try{
   ServicePointManager.SecurityProtocol=SecurityProtocolType.Tls12;
   using(var client=new WebClient()){
    string text=await client.DownloadStringTaskAsync(UpdateSite+"release.txt?t="+DateTime.UtcNow.Ticks);
    if(!IsDisposed&&updateButton.Enabled)SetUpdate(IsNewer(Verify(text.Trim().Split('|'))));
   }
  }catch(Exception){if(!IsDisposed&&updateButton.Enabled)SetUpdate(false);}
  finally{checking=false;}
 }
 async void UpdateApp(object sender,EventArgs args){
  var button=(Button)sender;
  button.Enabled=false;button.Text="Tekshiruv…";
  try{
   ServicePointManager.SecurityProtocol=SecurityProtocolType.Tls12;
   using(var client=new WebClient()){
    string[] manifest=(await client.DownloadStringTaskAsync(UpdateSite+"release.txt?t="+DateTime.UtcNow.Ticks)).Trim().Split('|');
    Version latest=Verify(manifest);
    if(IsDisposed)return;
    if(!IsNewer(latest)){
     SetUpdate(false);return;
    }
    if(MessageBox.Show(this,"Yangi versiya "+latest+" o‘rnatilsinmi? Dastur qayta ochiladi.","Yangilash",MessageBoxButtons.YesNo)!=DialogResult.Yes)return;
    button.Text="Yuklanmoqda…";
    byte[] binary=Unpack(manifest,await client.DownloadDataTaskAsync(UpdateSite+"package.bin?v="+latest));
    if(IsDisposed)return;
    string path=Application.ExecutablePath,backup=path+".old",temp=path+"."+Guid.NewGuid()+".tmp";
    try{
     File.WriteAllBytes(temp,binary);
     if(Digest(File.ReadAllBytes(temp))!=manifest[2])throw new InvalidDataException();
     if(File.Exists(backup))File.Delete(backup);
     File.Move(path,backup);
     try{
      File.Move(temp,path);
      System.Diagnostics.Process.Start(path);
     }catch{
      if(File.Exists(path))File.Move(path,temp);
      File.Move(backup,path);throw;
     }
    }finally{if(File.Exists(temp))File.Delete(temp);}
    Close();
   }
  }catch(Exception ex){
   if(!IsDisposed)MessageBox.Show(this,"Yangilab bo‘lmadi. Internet va papkaga yozish ruxsatini tekshiring.\n"+ex.Message,"Yangilash");
  }finally{if(!IsDisposed){button.Text="Yangilash";button.Enabled=true;}}
 }
 static string userName;
 static string UserFile{get{return Path.Combine(Path.GetDirectoryName(pathHistory),"profile.dat");}}
 static bool ValidName(string name){
  return name.Length>=2&&name.Length<=50&&Regex.IsMatch(name,@"^[\p{L}\p{Nd}][\p{L}\p{M}\p{Nd} ._ʼʻ‘’'-]*\z");
 }
 static void SaveProfile(string path,string name){
  var bytes=ProtectedData.Protect(Encoding.UTF8.GetBytes(name),null,DataProtectionScope.CurrentUser);
  File.WriteAllBytes(path,bytes);
 }
 static string ReadProfile(string path){
  if(!File.Exists(path))return null;
  try{
   string name=Encoding.UTF8.GetString(ProtectedData.Unprotect(File.ReadAllBytes(path),null,DataProtectionScope.CurrentUser));
   return ValidName(name)?name:null;
  }catch(CryptographicException){return null;}
 }
 static string InvitationText(string value){
  return Regex.Replace(value,@"[\s\u200B\uFEFF]","");
 }
 static string InvitationReference(string value){
  if(!Regex.IsMatch(value,@"\A[A-Za-z0-9_-]{43}\z"))return "";
  byte[] raw=Convert.FromBase64String(value.Replace('-','+').Replace('_','/')+"=");
  return Digest(raw).Substring(0,10).ToLowerInvariant();
 }
 static string RegistrationError(int code,string detail){
  if(detail=="Invalid token")return "Token tasdiqlanmadi. Token ID ni administrator panelidagi ID bilan solishtiring va tokenni qayta nusxalang.";
  if(code==403)return "Server kirish so‘rovini rad etdi (403). Dastur versiyasi va serverga ulanishni administrator bilan tekshiring.";
  if(detail=="Deleted"||detail=="Revoked")return "Profil yoki token o‘chirilgan. Administratorga murojaat qiling.";
  if(code==410)return "Token muddati tugagan. Administratordan token muddatini uzaytirishni so‘rang.";
  if(code==423)return "Profil bloklangan. Administratorga murojaat qiling.";
  if(detail=="Token limit reached")return "Tokenning beshta o‘rni band. Administratordan yangi token oling.";
  if(code==409)return "Bu profil avval boshqa ism yoki token bilan ro‘yxatdan o‘tgan.";
  if(code==400)return "Server ism yoki token formatini qabul qilmadi. Kiritilgan qiymatlarni tekshiring.";
  return code==0?"Server bilan bog‘lanib bo‘lmadi. Ulanishni tekshiring.":"Server so‘rovni bajara olmadi (HTTP "+code+"). Qayta urinib ko‘ring.";
 }
 static bool Register(){
  userName=ReadProfile(UserFile);
  string previousName=userName;
  if(userName!=null&&(File.Exists(UserFile+".id")||File.Exists(UserFile+".token"))){
   bool allowed=CheckExistingProfile();
   if(allowed)return true;
   if(!LanServer.IsConfigured)return false;
  }
  using(var d=new Form{Text="Tashkilotlar Plus",ClientSize=new Size(472,408),StartPosition=FormStartPosition.CenterScreen,
   FormBorderStyle=FormBorderStyle.FixedDialog,MaximizeBox=false,MinimizeBox=false,BackColor=Color.FromArgb(241,247,248),Font=new Font("Segoe UI",10)}){
   d.Icon=BrandIcon;d.Controls.Add(BrandMark(28,25));
   var title=new Label{Text="Tashkilotlar Plus",ForeColor=Color.FromArgb(20,48,70),Font=new Font("Segoe UI",20,FontStyle.Bold),Left=70,Top=20,Width=365,Height=44};
   var label=new Label{Text="Foydalanuvchi nomi",Left=30,Top=80,Width=410,Height=24};
   var input=new TextBox{Left=30,Top=108,Width=412,Font=new Font("Segoe UI",13),MaxLength=50};
   input.Text=previousName??"";
   var tokenLabel=new Label{Text="Administrator bergan token",Left=30,Top=151,Width=412,Height=24};
   var token=new TextBox{Left=30,Top=178,Width=412,UseSystemPasswordChar=true,MaxLength=128};
   var reference=new Label{Left=30,Top=210,Width=252,Height=25};
   var reveal=new CheckBox{Text="Tokenni ko‘rsatish",Left=292,Top=207,Width=150,Height=26};
   reveal.CheckedChanged+=delegate{token.UseSystemPasswordChar=!reveal.Checked;};
   token.TextChanged+=delegate{string id=InvitationReference(InvitationText(token.Text));reference.Text=id==""?"":"Token ID · "+id;};
   var info=new Label{Left=30,Top=217,Width=412,Height=64,Text="LAN serveriga ulanish uchun administrator bergan token kerak. Ro‘yxatdan o‘tgach, token qayta so‘ralmaydi."};
   var note=new Label{Left=30,Top=282,Width=412,Height=56,ForeColor=Color.Firebrick};
   var submit=new Button{Text="Ro‘yxatdan o‘tish",Left=30,Top=344,Width=412,Height=42,BackColor=Color.FromArgb(0,132,128),ForeColor=Color.White,FlatStyle=FlatStyle.Flat,Font=new Font("Segoe UI",10,FontStyle.Bold),Cursor=Cursors.Hand};
   submit.FlatAppearance.BorderSize=0;
   info.Top=238;info.Height=41;
   d.Controls.AddRange(new Control[]{title,label,input,tokenLabel,token,reference,reveal,info,note,submit});d.AcceptButton=submit;
   submit.Click+=async delegate{
    string name=Regex.Replace(input.Text.Trim(),@"\s+"," ").Normalize();
    if(!ValidName(name)){note.Text="2–50 ta belgi kiriting. Nom harf yoki raqam bilan boshlansin.";input.Focus();return;}
    string invite=InvitationText(token.Text);
    if(!Regex.IsMatch(invite,@"^[A-Za-z0-9_-]{43}$")){note.Text="Administrator bergan tokenni to‘liq kiriting.";token.Focus();return;}
    submit.Enabled=input.Enabled=token.Enabled=false;note.Text="Ro‘yxatdan o‘tilmoqda…";
    try{
     Directory.CreateDirectory(Path.GetDirectoryName(UserFile));
     string id=credential=GetCredential();
     using(var c=SyncClient()){
      c.Headers[HttpRequestHeader.ContentType]="text/plain; charset=utf-8";
      string answer=await c.UploadStringTaskAsync(endpoint+"?users=1","POST",id+"|"+name+"|"+invite);
      if(d.IsDisposed)return;
      if(answer!="registered"){note.Text="Ro‘yxatdan o‘tish tasdiqlanmadi.";return;}
     }
     SaveProfile(UserFile,name);userName=name;d.DialogResult=DialogResult.OK;
    }catch(WebException ex){
     var response=ex.Response as HttpWebResponse;
     int code=response==null?0:(int)response.StatusCode;
     string detail="";
     if(response!=null)using(response){
      try{using(var reader=new StreamReader(response.GetResponseStream())){char[] text=new char[96];detail=new string(text,0,reader.ReadBlock(text,0,text.Length)).Trim();}}
      catch(IOException){}
     }
     if(!d.IsDisposed)note.Text=RegistrationError(code,detail);
    }
    catch(Exception){if(!d.IsDisposed)note.Text="Profilni saqlab bo‘lmadi. Qayta urinib ko‘ring.";}
    finally{if(!d.IsDisposed)submit.Enabled=input.Enabled=token.Enabled=true;}
   };
   return d.ShowDialog()==DialogResult.OK&&userName!=null;
  }
 }
 [STAThread] static int Main(string[] args){
  if(args.Contains("/verify-package")){
   try{return Unpack(File.ReadAllText("public/release.txt").Trim().Split('|'),File.ReadAllBytes("public/package.bin")).SequenceEqual(File.ReadAllBytes(Application.ExecutablePath))?0:1;}
   catch{return 2;}
  }
  bool test=args.Contains("/test");
  testing=test; if(test)Application.ThreadException+=delegate(object o,System.Threading.ThreadExceptionEventArgs a){File.WriteAllText("traceerr.txt",a.Exception.ToString());Environment.Exit(4);};
  try{
   Application.EnableVisualStyles();
   if(!test&&!Register())return 0;
   if(test)pathHistory=Path.Combine(Path.GetTempPath(),Guid.NewGuid()+".xml");
   using(var f=new App()){
    if(!test){Application.Run(f);return 0;}
    bool lanOk=LanServer.SelfTest();
    if(!lanOk)File.WriteAllText("traceerr.txt","LAN test failed: "+LanServer.SelfTestFailure);
    bool ok=f.pages.Count>400&&TestReportRows()&&lanOk;
    using(var list=new TestTypeList()){
     f.StyleOptions(list,true);
     list.Items.AddRange(new[]{"Mahalla","MTT","Maktab"});
     list.SelectedIndex=0;list.OpenList();
     for(int i=1;i<list.Items.Count;i++){
      list.SelectedIndex=i;
      ok &= list.HasCheck(0,f.accent)&&!list.HasCheck(i,f.accent);
     }
     list.ConfirmChoice();
     ok &= list.HasCheck(2,f.accent)&&!list.HasCheck(0,f.accent);
    }
    string example=new string('A',43);
    ok &= InvitationReference(InvitationText(" "+example.Substring(0,20)+"\u200b\r\n"+example.Substring(20)))=="66687aadf8";
    ok &= RegistrationError(403,"Denied")!=RegistrationError(403,"Invalid token");
    ok &= RegistrationError(410,"Revoked")!=RegistrationError(410,"Expired");
    string tmpUser=pathHistory+".profile";
    ok &= ValidName("O‘ktam Yo‘ldoshev")&&ValidName("Мунис")&&!ValidName(" ")&&!ValidName("a|b")&&!ValidName(new string('a',51));
    SaveProfile(tmpUser,"O‘ktam Yo‘ldoshev");
    ok &= ReadProfile(tmpUser)=="O‘ktam Yo‘ldoshev";
    File.Delete(tmpUser);
    f.ChooseTheme(true);
    f.typeFilter.SelectedItem="Mahalla";f.Filter();
    ok &= f.matches.Count>0&&f.matches.All(a=>f.OrgType(a)=="Mahalla");
    f.q[0].Text="202942159";ok &= f.matches.Count==1;
    f.typeFilter.SelectedItem="MTT";f.Filter();ok &= f.matches.Count==0;
    f.ClearFields();ok &= f.typeFilter.SelectedIndex==0&&f.pages.Count>400;
    using(var window=new App()){
     ok &= window.dark&&window.q[0].ForeColor==Color.WhiteSmoke;
     window.ChooseTheme(false);
     window.ShowInTaskbar=false;window.StartPosition=FormStartPosition.Manual;
     window.Location=new Point(-8000,-8000);window.Show();
     ok &= !window.captionHost.Visible;
     int startWidth=window.q[0].Parent.Width;
     window.WindowState=FormWindowState.Maximized;Application.DoEvents();
     ok &= window.q[0].Parent.Width>startWidth&&window.q[0].Width==window.q[0].Parent.ClientSize.Width-20;
     window.WindowState=FormWindowState.Normal;Application.DoEvents();
     window.SetUpdate(true);
     ok &= window.captionHost.Visible&&window.updateButton.Visible&&window.captionHost.Bottom<=window.PointToScreen(Point.Empty).Y;
     int previous=window.captionHost.Left;
     window.Left+=50;
     ok &= window.captionHost.Left==previous+50;
     window.SetUpdate(false);
     ok &= !window.captionHost.Visible;
     window.SetUpdate(true);
     ok &= window.updateButton.Left==0&&window.captionHost.Width==130&&window.captionHost.Controls.Count==1;
     window.Close();
    }
    ok &= !IsNewer(Version.Parse(Release.Number))&&!IsNewer(new Version(0,0))&&IsNewer(new Version(9999,0));
    ok &= f.updateButton.Parent.BackColor==Color.Black&&!f.updateButton.Region.IsVisible(0,0)&&f.updateButton.Region.IsVisible(60,18);
    using(var bitmap=new Bitmap(f.board.Width,f.board.Height))
    using(var graphics=Graphics.FromImage(bitmap)){
     int second=f.pages[1].Top;
     f.scroll.Value=second-52;
     f.DrawPages(f.board,new PaintEventArgs(graphics,f.board.ClientRectangle));
     int hit;
     ok &= f.Hit(new Point(40,80),out hit)!=null&&hit==1;
     f.scroll.Value=f.Limit;
     ok &= f.activeIndex==f.pages.Count-1;
     f.DrawPages(f.board,new PaintEventArgs(graphics,f.board.ClientRectangle));
    }
    ok &= f.data.Count(a=>a.Contains("Buxgalter")&&a[3]!="")==2;
    ok &= new[]{"Mahalla","MTT","Maktab","Oilaviy poliklinika"}.All(t=>f.data.Any(a=>f.OrgType(a)==t));
    var mahalla=f.data.Where(a=>a[4]=="MFY raisi").ToList();
    ok &= mahalla.Count==40 && mahalla.Count(a=>a[3]!="")==38;
    ok &= mahalla.All(a=>f.data.Count(b=>b[0]==a[0])==1 && a[1]!="" && a[2]!="");
    f.q[0].Text="310610708";
    int total=f.matches.Count;
    ok &= total==2 && f.pages.Count==2 && f.pages[0].Cells.Count==5;
    f.Remember();f.GoTo(1);f.Remember();f.ToggleHistory();
    ok &= f.pages.Count==1&&f.history.Count==1&&f.history[0].SequenceEqual(f.matches[1]);
    f.ToggleHistory();ok &= f.pages.Count==2&&f.activeIndex==1;
    f.ClearFields();ok &= f.pages.Count>400;
    f.q[1].Text="urganch";int many=f.matches.Count;
    f.scroll.Value=f.Limit;ok &= many>8 && f.activeIndex==many-1;
    f.ClearFields();f.q[2].Text="отабаева";ok &= f.matches.Count==1;
    using(var other=new App()){other.ToggleHistory();ok &= !other.dark&&other.history.Count==1&&other.pages.Count==1&&other.history[0].SequenceEqual(f.history[0]);}
    f.ClearFields();f.q[0].Text="310610708";
    var v=new[]{"123456789","Sinov & tashkilot","Sinovchi","+998 90 000 00 00","Direktor","Ikkinchi ism","998901234567","Hisobchi"};
    f.SaveRecord(f.matches[0],v,"Sinov turi");
    var v2=(string[])v.Clone();v2[2]="Yangi ism";
    f.SaveRecord(f.matches[0],v2);
    using(var again=new App()){
     again.q[2].Text="Yangi ism";
     ok &= again.OrgType(again.matches.Single())=="Sinov turi";
     again.typeFilter.SelectedItem="Sinov turi";again.Filter();
     ok &= again.typeFilter.SelectedIndex>1&&again.matches.Count==1;
     ok &= again.matches.Count==1&&again.matches[0].SequenceEqual(v2)&&again.history[0].SequenceEqual(v2);
     again.ClearFields();again.q[2].Text="Ikkinchi ism";
     again.q[3].Text="+998 (90) 123-45-67";
     ok &= again.matches.Count==1&&again.matches[0][0]=="123456789";
     again.q[3].Text="90 000 00 00";ok &= again.matches.Count==0;
     again.q[3].Text="123-45";ok &= again.matches.Count==1;
     again.typeFilter.SelectedItem="MTT";again.Filter();ok &= again.matches.Count==0;
     again.ClearFields();ok &= again.q[3].Text==""&&again.typeFilter.SelectedIndex==0;
     again.q[3].Text="901234567";ok &= again.matches.Any(a=>a[0]=="123456789");
     ok &= PhoneMatches("91-111-22-33\n93-000-44-55","998930004455")&&!PhoneMatches("91-111-22-33\n93-000-44-55","223393");
     again.ClearFields();again.q[2].Text="Ikkinchi ism";
     ok &= again.SearchEditor("123456789 Ikkinchi").Single()[7]=="Hisobchi"&&again.pages[0].Cells.Count==8;
     ok &= Upgrade(new[]{"1","a","b","c"}).Length==5;
     again.ClearFields();again.q[0].Text="310610708";ok &= again.matches.Count==1;
    }
    f.ClearFields();f.editorTest=true;f.EditRecord(null,EventArgs.Empty);
    using(var check=new App()){
     check.q[2].Text="Uchinchi ism";
     ok &= check.OrgType(check.matches.Single())=="Tashkilot";
     ok &= check.pages[0].Cells.Count==11&&check.matches.Single()[10]=="Menejer"&&check.matches.Single()[7]=="Hisobchi";
     check.SaveRecord(check.matches.Single(),null);
     ok &= check.matches.Count==0&&!check.history.Any(a=>a[0]=="123456789");
     check.SaveRecord(check.SearchEditor("202942159").Single(),null);
    }
    using(var reload=new App()){
     reload.q[2].Text="Uchinchi ism";
     ok &= reload.matches.Count==0&&!reload.SearchEditor("123456789").Any()&&!reload.SearchEditor("202942159").Any();
     ok &= reload.SearchEditor("310610708").Count()==1;
    }
    using(var sender=new App()){
     userName="Munis";
     var sample=new[]{"999999987","Sinov tashkiloti","Sinovchi","123","Sinov"};
     sender.canEdit=true;
     var empty=new[]{"","","","",""};
     ok &= sender.SubmitRecord(empty,sample,"MTT").Result=="offline";
     var draft=Drafts().Single();
     ok &= !File.ReadAllText(DraftPath).Contains("Sinovchi")&&!sender.SearchEditor(sample[0]).Any();
     using(var resumed=new App()){
      resumed.online=resumed.canEdit=true;
      resumed.UploadDrafts(x=>{throw new WebException();}).Wait();
      ok &= Drafts().Single().rev==draft.rev;
      resumed.online=true;
      resumed.UploadDrafts(x=>System.Threading.Tasks.Task.FromResult(x.rev==draft.rev&&x.values.SequenceEqual(sample)?"pending":"invalid")).Wait();
      ok &= !File.Exists(DraftPath)&&!resumed.SearchEditor(sample[0]).Any();
     }
     var existing=sender.data.First(x=>x!=null&&x[1]!="");
     var modified=(string[])existing.Clone();modified[1]="Offline test";
     ok &= sender.SubmitRecord(existing,modified,"MTT").Result=="offline";
     var queuedEdit=Drafts().Single();
     ok &= queuedEdit.old.SequenceEqual(existing)&&queuedEdit.id.StartsWith("b");
     modified[1]="Offline revision";
     ok &= sender.SubmitRecord(existing,modified,"MTT",queuedEdit).Result=="offline";
     ok &= Drafts().Single().values[1]=="Offline revision"&&existing[1]!=modified[1];
     sender.online=true;sender.canEdit=false;
     sender.UploadDrafts(x=>System.Threading.Tasks.Task.FromResult("ok")).Wait();
     ok &= File.Exists(DraftPath);
     sender.canEdit=true;
     sender.UploadDrafts(x=>System.Threading.Tasks.Task.FromResult("ok")).Wait();
     ok &= !File.Exists(DraftPath);
     sender.SaveRecord(new[]{"","","","",""},sample,"MTT");
     ok &= sender.Pending();
     var link=sender.syncState.Elements().Last();
     string id=(string)link.Attribute("id"),rev=(string)link.Attribute("pending");
     string wire=id+"|"+rev+"|"+Pack(id,rev,sample,"MTT",link);
     ok &= !wire.Contains("Munis");
     using(var persisted=new App()){
      ok &= persisted.Pending()&&persisted.SearchEditor("999999987").Count()==1;
     }
     string orig=pathHistory;
     pathHistory=Path.Combine(Path.GetTempPath(),Guid.NewGuid()+".xml");
     using(var client=new App()){
      client.canDelete=true;
      int before=client.UnreadCount;
      ok &= before==1&&client.inbox[0].Value.Length>0;
      ok &= client.HasUpdates(id+"|"+rev);
      ok &= client.Merge(wire,p=>DialogResult.Cancel)==1&&client.Merge(wire,p=>DialogResult.Cancel)==0;
      ok &= client.UnreadCount==before+1&&client.inbox.Any(n=>(string)n.Attribute("who")=="Munis"&&n.Value.Contains("Sinovchi"));
      client.MarkRead();ok &= client.UnreadCount==0;
      ok &= !File.ReadAllText(client.editsPath).Contains("Munis");
      using(var reopened=new App()){
       ok &= reopened.UnreadCount==0&&reopened.inbox.Count==before;
       reopened.canDelete=true;reopened.RefreshNotices();
       ok &= reopened.UnreadCount==0&&reopened.inbox.Count==before+1;
      }
      var changedSample=(string[])sample.Clone();changedSample[3]="789";
      string r1=NewId(),r2=NewId();
      link.Add(DescribeChange(r1,"Ali",sample,changedSample,"MTT","MTT"));
      link.Add(DescribeChange(r2,"Vali",changedSample,sample,"MTT","MTT"));
      string batch=id+"|"+r2+"|"+Pack(id,r2,sample,"MTT",link);
      ok &= client.Merge(batch,p=>DialogResult.Cancel)==1&&client.UnreadCount==2;
      ok &= client.inbox.Any(n=>(string)n.Attribute("who")=="Ali"&&n.Value.Contains("123 → 789"));
      ok &= client.inbox.Any(n=>(string)n.Attribute("who")=="Vali"&&n.Value.Contains("789 → 123"));
      ok &= client.Merge(batch,p=>DialogResult.Cancel)==0&&client.UnreadCount==2;
      ok &= client.bell.Size==new Size(33,28);
      using(var image=new Bitmap(33,28))client.bell.DrawToBitmap(image,client.bell.ClientRectangle);
      rev=r2;
      ok &= !client.HasUpdates(id+"|"+rev);
      var row=client.SearchEditor("999999987").Single();
      ok &= client.OrgType(row)=="MTT"&&row.SequenceEqual(sample);
      client.SaveRecord(row,new[]{row[0],"Local","A","",""},"MTT");
      ok &= client.Pending();
      string rev2=NewId(),other=id+"|"+rev2+"|"+Pack(id,rev2,sample,"Maktab");
      ok &= client.Merge(other,p=>DialogResult.Cancel)==0&&client.Pending()&&client.UnreadCount==2;
      ok &= client.Merge(other,p=>DialogResult.Yes)==1&&!client.Pending();
      ok &= client.UnreadCount==3&&client.inbox.Any(n=>(string)n.Attribute("who")=="Muallif noma’lum");
      string deletion=NewId();
      var packet=new {values=sample,kind="Maktab",removed=true,events=new[]{new {rev=deletion,who="Admin",at=DateTime.UtcNow.ToString("o"),title="Deleted",detail="Test"}}};
      string encoded=Convert.ToBase64String(Encoding.UTF8.GetBytes(json.Serialize(packet)));
      ok &= client.Merge(id+"|"+deletion+"|~"+encoded,p=>DialogResult.Cancel)==1&&!client.SearchEditor("999999987").Any();
      client.DismissLocal();
      ok &= client.inbox.Count==0&&client.UnreadCount==0;
      using(var reopened=new App()){
       reopened.canDelete=true;reopened.RefreshNotices();
       ok &= reopened.inbox.Count==0;
      }
      client.ApplyNotificationClear(new NotificationClear{at=(long)(DateTime.UtcNow-new DateTime(1970,1,1)).TotalMilliseconds,release=Release.Number});
      client.syncState.Elements("link").First().Add(new XElement("notice",new XAttribute("id",NewId()),new XAttribute("at",client.clearedThrough+1),"Test"));
      client.RefreshNotices();ok &= client.UnreadCount==1;
      File.Delete(client.NoticeSettings);
      File.Delete(client.seenFile);
      File.Delete(client.editsPath);
     }
     if(File.Exists(pathHistory))File.Delete(pathHistory);
     pathHistory=orig;
    }
    File.Delete(f.editsPath);
    File.Delete(pathHistory);
    File.Delete(ThemePath);
    File.WriteAllText("test.txt","INN "+total+" keyword "+many+" passed "+ok);
    return ok?0:1;
   }
  }catch(Exception ex){if(test)File.WriteAllText("test.txt",ex.ToString());else MessageBox.Show(ex.Message);return 2;}
 }
}





























