using System;
using System.Drawing;
using System.IO;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Windows.Forms;

sealed class ServerApp:Form {
 readonly TextBox key=new TextBox{UseSystemPasswordChar=true};
 readonly TextBox address=new TextBox{ReadOnly=true};
 readonly Label status=new Label{AutoSize=false};
 readonly Button start=new Button{Text="Serverni yoqish"};
 readonly Button stop=new Button{Text="Serverni to‘xtatish"};
 readonly Button open=new Button{Text="Web-admin"};
 readonly Button export=new Button{Text="Sertifikatni eksport qilish"};
 readonly Button migrate=new Button{Text="Vercel ma’lumotlarini import qilish"};
 public ServerApp(){
  Text="Tashkilotlar Plus · LAN server";
  StartPosition=FormStartPosition.CenterScreen;
  FormBorderStyle=FormBorderStyle.FixedDialog;
  MaximizeBox=false;MinimizeBox=false;ClientSize=new Size(650,370);
  Font=new Font("Segoe UI",10);BackColor=Color.FromArgb(242,246,249);
  Controls.Add(new Label{Text="Alohida mahalliy tarmoq serveri",Left=22,Top=18,Width=600,Height=32,
   Font=new Font("Segoe UI",16,FontStyle.Bold)});
  Controls.Add(new Label{Text="Administrator kaliti",Left=22,Top=68,Width=180,Height=24});
  key.SetBounds(22,96,606,30);Controls.Add(key);
  Controls.Add(new Label{Text="Server manzili",Left=22,Top=140,Width=180,Height=24});
  address.SetBounds(22,168,606,30);address.Text=LanServer.ConfiguredUrl;Controls.Add(address);
  status.SetBounds(22,205,606,48);status.ForeColor=Color.FromArgb(0,105,98);Controls.Add(status);
  Style(start,22,263,150,42);Style(stop,182,263,170,42);
  Style(open,362,263,120,42);Style(export,492,263,136,42);
  Style(migrate,22,315,606,42);
  start.Click+=delegate{StartServer();};
  stop.Click+=delegate{LanServer.Stop();UpdateStatus("Server to‘xtatildi.");};
  open.Click+=delegate{
   try{System.Diagnostics.Process.Start(LanServer.ConfiguredUrl.TrimEnd('/')+"/#admin");}
   catch(Exception ex){UpdateStatus("Web-admin ochilmadi: "+ex.Message);}
  };
  export.Click+=delegate{ExportCertificate();};
  migrate.Click+=delegate{ImportMigration();};
  FormClosing+=delegate{LanServer.Stop();};
  UpdateStatus(LanServer.Running?"Server ishlayapti.":"Server o‘chiq.");
  UpdateButtons();
 }
 void Style(Button button,int x,int y,int width,int height){
  button.SetBounds(x,y,width,height);button.BackColor=Color.FromArgb(0,132,128);
  button.ForeColor=Color.White;button.FlatStyle=FlatStyle.Flat;button.FlatAppearance.BorderSize=0;
  if(height>0)Controls.Add(button);
 }
 void StartServer(){
  start.Enabled=false;
  try{
   string url=LanServer.StartHost(key.Text,Environment.UserName);
   LanServer.Configure(url);address.Text=url;key.Clear();
   UpdateStatus("Server faol: "+url+" · ulanish uchun mijozlarga manzil va sertifikatni bering.");
  }catch(Exception ex){UpdateStatus(ex.Message);}
  finally{start.Enabled=true;UpdateButtons();}
 }
 void ExportCertificate(){
  if(!File.Exists(LanServer.CertificateFile)){UpdateStatus("Avval serverni yoqing.");return;}
  using(var dialog=new SaveFileDialog{FileName="tashkilotlar-lan.cer",Filter="Sertifikat (*.cer)|*.cer"}){
   if(dialog.ShowDialog(this)!=DialogResult.OK)return;
   try{File.Copy(LanServer.CertificateFile,dialog.FileName,true);UpdateStatus("Sertifikat eksport qilindi. Uni ishonchli kanal orqali tarqating.");}
   catch(Exception ex){UpdateStatus("Sertifikat eksport qilinmadi: "+ex.Message);}
  }
 }
 void ImportMigration(){
  if(LanServer.Running){UpdateStatus("Importdan oldin serverni to‘xtating.");return;}
  using(var dialog=new OpenFileDialog{Filter="Vercel ko‘chirish fayli (*.json)|*.json"}){
   if(dialog.ShowDialog(this)!=DialogResult.OK)return;
   if(MessageBox.Show(this,"Faylda foydalanuvchi ma’lumotlari va taklif kaliti bor. Uni ishonchli manbadan olganingizni tasdiqlaysizmi?",
    "Maxfiy ma’lumotlarni import qilish",MessageBoxButtons.YesNo,MessageBoxIcon.Warning)!=DialogResult.Yes)return;
   try{UpdateStatus("Import qilinmoqda: "+LanServer.ImportMigration(dialog.FileName));}
   catch(Exception ex){UpdateStatus("Import bajarilmadi: "+ex.Message);}
  }
 }
 void UpdateStatus(string text){status.Text=text;}
 void UpdateButtons(){
  bool running=LanServer.Running;
  start.Enabled=!running;stop.Enabled=running;open.Enabled=running;
  export.Enabled=File.Exists(LanServer.CertificateFile);
 }
}
