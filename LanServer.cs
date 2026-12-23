using System;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Net.NetworkInformation;
using System.Net.Security;
using System.Security.Authentication;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Text.RegularExpressions;
using System.Collections.Generic;
using System.Threading;
using System.Web.Script.Serialization;
using System.Xml.Linq;

static class LanServer {
 const int Port=8765;
 const string ClientHash="deb309b3cc62dec8d600a451a306136e14dd0c07dcc3c329062167dfaed8fd9b";
 static readonly object gate=new object();
 static TcpListener listener;
 static X509Certificate2 certificate;
 static LanData data;
 static bool selfTest;
 public static string SelfTestFailure{get;private set;}
 static readonly JavaScriptSerializer json=new JavaScriptSerializer{MaxJsonLength=5000000};
 static string Root{get{return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"Tashkilotlar");}}
 static string DataPath{get{return Path.Combine(Root,"lan.dat");}}
 static string CertPath{get{return Path.Combine(Root,"lan.pfx");}}
 static string PublicCertPath{get{return Path.Combine(Root,"lan.cer");}}
 static string PasswordPath{get{return Path.Combine(Root,"lan.pass");}}
 static string UrlPath{get{return Path.Combine(Root,"server.url");}}
 public static bool Running{get{return listener!=null;}}
 public static bool IsConfigured{get{return File.Exists(UrlPath);}}
 public static string Endpoint{
  get{
   string root=File.Exists(UrlPath)?File.ReadAllText(UrlPath).Trim():"https://tashkilot.vercel.app";
   return root.TrimEnd('/')+"/api/records";
  }
 }
 public static string ConfiguredUrl{get{return File.Exists(UrlPath)?File.ReadAllText(UrlPath).Trim():"";}}
 public static string[] Addresses{
  get{
   return NetworkInterface.GetAllNetworkInterfaces().Where(n=>n.OperationalStatus==OperationalStatus.Up)
    .SelectMany(n=>n.GetIPProperties().UnicastAddresses)
    .Where(a=>a.Address.AddressFamily==AddressFamily.InterNetwork&&!IPAddress.IsLoopback(a.Address))
    .Select(a=>a.Address.ToString()).Distinct().OrderBy(a=>a).ToArray();
  }
 }
 static string PreferredAddress{
  get{
   var available=NetworkInterface.GetAllNetworkInterfaces().Where(n=>n.OperationalStatus==OperationalStatus.Up)
    .SelectMany(n=>{
     var properties=n.GetIPProperties();
     bool gateway=properties.GatewayAddresses.Any(g=>g.Address.AddressFamily==AddressFamily.InterNetwork&&!IPAddress.Any.Equals(g.Address));
     return properties.UnicastAddresses.Where(a=>a.Address.AddressFamily==AddressFamily.InterNetwork&&!IPAddress.IsLoopback(a.Address))
      .Select(a=>new{address=a.Address.ToString(),gateway=gateway});
    }).OrderByDescending(x=>x.gateway).ThenBy(x=>x.address).ToArray();
   return available.Length==0?null:available[0].address;
  }
 }
 public static string UrlFor(string host){return "https://"+host+":"+Port;}
 public static void Configure(string url){
  Uri parsed;
  if(String.IsNullOrWhiteSpace(url)||!Uri.TryCreate(url.Trim(),UriKind.Absolute,out parsed)||parsed.Scheme!="https"||parsed.Port!=Port||
   parsed.UserInfo!=""||parsed.AbsolutePath!="/"||parsed.Query!=""||parsed.Fragment!="")
   throw new InvalidDataException("HTTPS manzilini to‘liq kiriting.");
  Directory.CreateDirectory(Root);
  File.WriteAllText(UrlPath,parsed.GetLeftPart(UriPartial.Authority),Encoding.UTF8);
 }
 public static void UseVercel(){
  if(File.Exists(UrlPath))File.Delete(UrlPath);
 }
 public static string CertificateFile{get{return PublicCertPath;}}
 public static void ImportCertificate(string path){
  using(var cert=new X509Certificate2(path)){
   if(cert.NotAfter.ToUniversalTime()<=DateTime.UtcNow)throw new InvalidDataException("Sertifikat muddati tugagan.");
   var store=new X509Store(StoreName.Root,StoreLocation.CurrentUser);
   store.Open(OpenFlags.ReadWrite);
   try{if(!store.Certificates.Cast<X509Certificate2>().Any(x=>x.Thumbprint==cert.Thumbprint))store.Add(cert);}
   finally{store.Close();}
  }
 }
 public static string Start(string adminKey,string profileId,string name,IList<string[]> snapshot,XElement links,Func<string[],string> getType){
  if(AuthorizationHash("Bearer "+adminKey.Trim())!=Release.AdminHash)throw new UnauthorizedAccessException("Administrator kaliti noto‘g‘ri.");
  if(!Regex.IsMatch(profileId??"",@"^[0-9a-f]{32}$")||String.IsNullOrWhiteSpace(name))throw new InvalidDataException("Administrator profili noto‘g‘ri.");
  lock(gate){
   EnsureData();
   EnsureCertificate();
   ImportCertificate(PublicCertPath);
   if(!data.seeded){Seed(snapshot,links,getType);data.seeded=true;}
   var person=data.profiles.ContainsKey(profileId)?data.profiles[profileId]:new LanProfile();
   person.id=profileId;person.name=name.Trim();person.date=person.date??DateTime.UtcNow.ToString("o");person.role="permanent";person.admin=true;
   data.profiles[profileId]=person;
   SaveData();
   if(listener==null){
    var pendingListener=new TcpListener(IPAddress.Any,Port);
    pendingListener.Start(64);
    listener=pendingListener;
    try{
     var accept=new Thread(AcceptLoop){IsBackground=true,Name="Tashkilotlar LAN server"};
     accept.Start();
    }catch{listener.Stop();listener=null;throw;}
   }
  }
  return UrlFor(PreferredAddress??"localhost");
 }
 static void Seed(IList<string[]> snapshot,XElement links,Func<string[],string> getType){
  if(snapshot==null||links==null)return;
  foreach(var link in links.Elements("link")){
   string id=(string)link.Attribute("id"),rev=(string)link.Attribute("rev");
   int index;
   if(String.IsNullOrEmpty(id)||String.IsNullOrEmpty(rev)||rev=="0"||link.Attribute("pending")!=null||
    !Int32.TryParse((string)link.Attribute("i"),out index)||index<0||index>=snapshot.Count)continue;
   string[] values=snapshot[index];
   if(values==null||values.Length<5||String.IsNullOrWhiteSpace(values[1])||data.rows.ContainsKey(id))continue;
   var events=link.Elements("change").Where(e=>e.Attribute("id")!=null).Take(20).Select(e=>new LanEvent{
    rev=(string)e.Attribute("id"),who=(string)e.Attribute("who")??"Muallif noma’lum",
    at=TicksToIso((string)e.Attribute("at")),title=(string)e.Attribute("title")??"Tahrir",
    detail=e.Value
   }).ToArray();
   data.rows[id]=new LanRow{id=id,rev=rev,values=values.ToArray(),kind=getType(values),events=events};
  }
 }
 static string TicksToIso(string raw){
  long ticks;return Int64.TryParse(raw,out ticks)&&ticks>0&&ticks<=DateTime.MaxValue.Ticks?
   new DateTime(ticks,DateTimeKind.Utc).ToString("o"):DateTime.UtcNow.ToString("o");
 }
 public static void Stop(){
  lock(gate){
   if(listener==null)return;
   listener.Stop();listener=null;
  }
 }
 static void EnsureData(){
  Directory.CreateDirectory(Root);
  if(data!=null)return;
  if(File.Exists(DataPath)){
   byte[] encrypted=File.ReadAllBytes(DataPath);
   data=json.Deserialize<LanData>(Encoding.UTF8.GetString(ProtectedData.Unprotect(encrypted,null,DataProtectionScope.CurrentUser)));
  }
  if(data==null)data=new LanData();
  if(data.profiles==null)data.profiles=new Dictionary<string,LanProfile>();
  if(data.invites==null)data.invites=new Dictionary<string,LanInvite>();
  if(data.revoked==null)data.revoked=new Dictionary<string,string>();
  if(data.rows==null)data.rows=new Dictionary<string,LanRow>();
  if(data.requests==null)data.requests=new Dictionary<string,LanProposal>();
  if(String.IsNullOrEmpty(data.inviteKey))data.inviteKey=Convert.ToBase64String(RandomBytes(32));
 }
 static void SaveData(){
  if(selfTest)return;
  string tmp=DataPath+"."+Guid.NewGuid().ToString("N")+".tmp";
  try{
   byte[] bytes=ProtectedData.Protect(Encoding.UTF8.GetBytes(json.Serialize(data)),null,DataProtectionScope.CurrentUser);
   File.WriteAllBytes(tmp,bytes);
   if(File.Exists(DataPath))File.Replace(tmp,DataPath,null);else File.Move(tmp,DataPath);
  }finally{if(File.Exists(tmp))File.Delete(tmp);}
 }
 static byte[] RandomBytes(int count){var bytes=new byte[count];using(var rng=RandomNumberGenerator.Create())rng.GetBytes(bytes);return bytes;}
 static void EnsureCertificate(){
  if(File.Exists(CertPath)&&File.Exists(PasswordPath)){
   string password=Encoding.UTF8.GetString(ProtectedData.Unprotect(File.ReadAllBytes(PasswordPath),null,DataProtectionScope.CurrentUser));
   certificate=new X509Certificate2(CertPath,password,X509KeyStorageFlags.Exportable|X509KeyStorageFlags.PersistKeySet);
   return;
  }
  Directory.CreateDirectory(Root);
  string passwordText=Convert.ToBase64String(RandomBytes(32));
  File.WriteAllBytes(PasswordPath,ProtectedData.Protect(Encoding.UTF8.GetBytes(passwordText),null,DataProtectionScope.CurrentUser));
  string script=Path.Combine(Path.GetTempPath(),Guid.NewGuid().ToString("N")+".ps1");
  string ips=String.Join(",",Addresses);
  File.WriteAllText(script,
   "$ErrorActionPreference='Stop'\r\n"+
   "$san='DNS=localhost&IPAddress=127.0.0.1'\r\n"+
   "if($env:LAN_IPS){foreach($ip in $env:LAN_IPS.Split(',')){$san+='&IPAddress='+$ip}}\r\n"+
   "$cert=New-SelfSignedCertificate -Type SSLServerAuthentication -Subject ('CN='+$env:COMPUTERNAME) -FriendlyName 'Tashkilotlar LAN Server' -CertStoreLocation 'Cert:\\CurrentUser\\My' -KeyAlgorithm RSA -KeyLength 2048 -KeyExportPolicy Exportable -NotAfter (Get-Date).AddYears(5) -TextExtension @('2.5.29.17={text}'+$san)\r\n"+
   "$pass=ConvertTo-SecureString $env:LAN_PASSWORD -AsPlainText -Force\r\n"+
   "Export-PfxCertificate -Cert $cert -FilePath $env:LAN_PFX -Password $pass | Out-Null\r\n"+
   "Export-Certificate -Cert $cert -FilePath $env:LAN_CERT | Out-Null\r\n",Encoding.UTF8);
  try{
   var start=new System.Diagnostics.ProcessStartInfo{
    FileName=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System),@"WindowsPowerShell\v1.0\powershell.exe"),
    Arguments="-NoProfile -NonInteractive -ExecutionPolicy Bypass -File \""+script+"\"",
    UseShellExecute=false,CreateNoWindow=true,RedirectStandardError=true,RedirectStandardOutput=true
   };
   start.EnvironmentVariables["LAN_IPS"]=ips;
   start.EnvironmentVariables["LAN_PASSWORD"]=passwordText;
   start.EnvironmentVariables["LAN_PFX"]=CertPath;
   start.EnvironmentVariables["LAN_CERT"]=PublicCertPath;
   using(var process=System.Diagnostics.Process.Start(start)){
    if(!process.WaitForExit(30000)){process.Kill();throw new IOException("Sertifikat yaratish vaqti tugadi.");}
    string error=process.StandardError.ReadToEnd();
    if(process.ExitCode!=0)throw new IOException("HTTPS sertifikat yaratilmadi: "+error.Trim());
   }
   certificate=new X509Certificate2(CertPath,passwordText,X509KeyStorageFlags.Exportable|X509KeyStorageFlags.PersistKeySet);
  }finally{if(File.Exists(script))File.Delete(script);}
 }
 static void AcceptLoop(){
  TcpListener active=listener;
  while(true){
   TcpClient client;
   try{client=active.AcceptTcpClient();}catch(SocketException){return;}catch(ObjectDisposedException){return;}
   client.ReceiveTimeout=10000;client.SendTimeout=10000;
   if(!ThreadPool.QueueUserWorkItem(delegate{Serve(client);}))client.Close();
  }
 }
 static void Serve(TcpClient client){
  using(client)using(var ssl=new SslStream(client.GetStream(),false)){
   bool authenticated=false;
   try{
    ssl.AuthenticateAsServer(certificate,false,SslProtocols.Tls12,false);
    authenticated=true;
    var request=ReadRequest(ssl);
    if(request==null)return;
    string body=Handle(request);
    string type=request.path.StartsWith("/app.js",StringComparison.OrdinalIgnoreCase)?"application/javascript; charset=utf-8":
     request.path.StartsWith("/admin",StringComparison.OrdinalIgnoreCase)||request.path=="/"?"text/html; charset=utf-8":"application/json; charset=utf-8";
    WriteResponse(ssl,200,type,body);
   }catch(HttpStatusException ex){try{WriteResponse(ssl,ex.Status,"text/plain; charset=utf-8",ex.Message);}catch(IOException){}}
   catch(Exception ex){
    try{if(authenticated)File.AppendAllText(Path.Combine(Root,"lan-server.log"),DateTime.UtcNow.ToString("o")+" "+ex.GetType().Name+Environment.NewLine);}
    catch(IOException){}
    try{WriteResponse(ssl,503,"text/plain; charset=utf-8","Unavailable");}catch(IOException){}
   }
  }
 }
 class LanRequest {public string method,path,body;public Dictionary<string,string> headers;}
 static LanRequest ReadRequest(Stream stream){
  var header=new List<byte>();int matched=0;
  while(header.Count<16384){
   int b=stream.ReadByte();if(b<0)return null;header.Add((byte)b);
   if((matched==0||matched==2)&&b==13)matched++;
   else if((matched==1||matched==3)&&b==10){matched++;if(matched==4)break;}
   else matched=b==13?1:0;
  }
  if(matched!=4)throw new HttpStatusException(400,"Bad request");
  string[] lines=Encoding.ASCII.GetString(header.ToArray()).Split(new[]{"\r\n"},StringSplitOptions.None);
  string[] first=lines[0].Split(' ');
  if(first.Length<2)throw new HttpStatusException(400,"Bad request");
  var headers=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
  foreach(string line in lines.Skip(1).Where(x=>x!="")){
   int colon=line.IndexOf(':');if(colon>0)headers[line.Substring(0,colon).Trim()]=line.Substring(colon+1).Trim();
  }
  int length=0;
  if(headers.ContainsKey("Content-Length")&&!Int32.TryParse(headers["Content-Length"],out length))throw new HttpStatusException(400,"Bad length");
  if(length>500000)throw new HttpStatusException(413,"Large");
  byte[] bytes=new byte[length];int offset=0;
  while(offset<length){int count=stream.Read(bytes,offset,length-offset);if(count<=0)throw new EndOfStreamException();offset+=count;}
  return new LanRequest{method=first[0].ToUpperInvariant(),path=first[1],body=Encoding.UTF8.GetString(bytes),headers=headers};
 }
 static void WriteResponse(Stream stream,int status,string type,string body){
  byte[] bytes=Encoding.UTF8.GetBytes(body??"");
  string label=status==200?"OK":status==400?"Bad Request":status==403?"Forbidden":status==404?"Not Found":status==405?"Method Not Allowed":status==409?"Conflict":status==410?"Gone":status==413?"Payload Too Large":status==423?"Locked":"Service Unavailable";
  byte[] header=Encoding.ASCII.GetBytes("HTTP/1.1 "+status+" "+label+"\r\nContent-Type: "+type+"\r\nContent-Length: "+bytes.Length+"\r\nCache-Control: no-store\r\nX-Content-Type-Options: nosniff\r\nConnection: close\r\n\r\n");
  stream.Write(header,0,header.Length);stream.Write(bytes,0,bytes.Length);stream.Flush();
 }
 class HttpStatusException:Exception{public int Status;public HttpStatusException(int status,string text):base(text){Status=status;}}
 static string Handle(LanRequest request){
  var uri=new Uri("https://localhost"+request.path);
  if(uri.AbsolutePath=="/"||uri.AbsolutePath=="/admin")return Resource("web-index.html","text/html; charset=utf-8");
  if(uri.AbsolutePath=="/app.js")return Resource("web-app.js","application/javascript; charset=utf-8");
  if(uri.AbsolutePath!="/api/records")throw new HttpStatusException(404,"Missing");
  lock(gate){
   EnsureData();
   var query=System.Web.HttpUtility.ParseQueryString(uri.Query);
   string authorization=request.headers.ContainsKey("Authorization")?request.headers["Authorization"]:"";
   string auth=AuthorizationHash(authorization);
   bool root=auth==Release.AdminHash;
   bool client=auth==ClientHash;
   string profile=request.headers.ContainsKey("X-Profile")?request.headers["X-Profile"]:"";
   LanProfile person=null;
   if(client&&Regex.IsMatch(profile,@"^[a-f0-9]{32}$")){
    if(data.revoked.ContainsKey(ProfileKey(profile)))throw new HttpStatusException(410,"Deleted");
    data.profiles.TryGetValue(profile,out person);
    if(person!=null&&person.blocked)throw new HttpStatusException(423,"Blocked");
   }
   if(query["bootstrap"]!=null)return Bootstrap(request,root);
   if(query["users"]!=null)return Profiles(request,query,root,client);
   if(!root&&!personIsValid(person))throw new HttpStatusException(403,"Profile required");
   if(query["me"]!=null){
    if(person==null)throw new HttpStatusException(403,"Denied");
    return Json(new{id=ProfileKey(profile),name=person.name,admin=person.admin,role=person.role,clearNotices=data.noticeClear});
   }
   if(query["clearNotices"]!=null)return ClearNotices(request,root,person);
   if(query["requests"]!=null&&!root&&!person.admin)throw new HttpStatusException(403,"Denied");
   if(request.method=="GET"){
    if(query["requests"]!=null)return Json(data.requests.Values.OrderByDescending(x=>x.date).ToArray());
    if(query["versions"]!=null)return String.Join("\n",data.rows.Values.Select(x=>x.id+"|"+x.rev));
    return Rows(person!=null&&person.admin);
   }
   if(request.method!="POST")throw new HttpStatusException(405,"Method");
   if(query["requests"]!=null)return Review(request,person);
   return Submit(request,person);
  }
 }
 static bool personIsValid(LanProfile person){return person!=null;}
 static string Resource(string name,string type){
  using(var stream=typeof(LanServer).Assembly.GetManifestResourceStream(name)){
   if(stream==null)throw new HttpStatusException(404,"Missing");
   using(var reader=new StreamReader(stream,Encoding.UTF8))return reader.ReadToEnd();
  }
 }
 static string AuthorizationHash(string value){using(var sha=SHA256.Create())return BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(value??""))).Replace("-","").ToLowerInvariant();}
 static string ProfileKey(string id){return Hash(Encoding.UTF8.GetBytes("profile:"+id));}
 static string InviteId(byte[] raw){return Hash(raw);}
 static string Hash(byte[] bytes){using(var sha=SHA256.Create())return BitConverter.ToString(sha.ComputeHash(bytes)).Replace("-","").ToLowerInvariant();}
 static string Json(object value){return json.Serialize(value);}
 static string Bootstrap(LanRequest request,bool root){
  if(!root||request.method!="POST")throw new HttpStatusException(403,"Denied");
  string[] parts=request.body.Split('|');
  if(parts.Length!=2||!Regex.IsMatch(parts[0],@"^[a-f0-9]{32}$")||!ValidName(parts[1]))throw new HttpStatusException(400,"Invalid");
  LanProfile person;
  if(!data.profiles.TryGetValue(parts[0],out person))person=new LanProfile();
  person.id=parts[0];person.name=parts[1];person.date=person.date??DateTime.UtcNow.ToString("o");person.admin=true;person.role="permanent";
  data.profiles[parts[0]]=person;SaveData();return "ok";
 }
 static string Profiles(LanRequest request,System.Collections.Specialized.NameValueCollection query,bool root,bool client){
  if(query["invite"]!=null)return ManageInvites(request,root);
  if(request.method=="GET"){
   if(!root)throw new HttpStatusException(403,"Denied");
   return Json(data.profiles.Where(x=>!x.Value.deleted).Select(x=>new{
    id=ProfileKey(x.Key),name=x.Value.name,date=x.Value.date,role=x.Value.role,admin=x.Value.admin,
    blocked=x.Value.blocked,inviteId=x.Value.invite
   }).OrderByDescending(x=>x.date).ToArray());
  }
  if(request.method=="POST")return Register(request,client);
  if(!root)throw new HttpStatusException(403,"Denied");
  var input=json.Deserialize<Dictionary<string,object>>(request.body);
  string id=Value(input,"id");LanProfile person=data.profiles.Values.FirstOrDefault(x=>ProfileKey(x.id)==id);
  if(person==null)person=data.profiles.FirstOrDefault(x=>ProfileKey(x.Key)==id).Value;
  if(person==null)throw new HttpStatusException(404,"Missing");
  if(request.method=="DELETE"){
   string key=data.profiles.First(x=>Object.ReferenceEquals(x.Value,person)).Key;
   person.deleted=true;data.revoked[id]="1";SaveData();return "ok";
  }
  if(request.method!="PATCH")throw new HttpStatusException(405,"Method");
  if(input.ContainsKey("blocked"))person.blocked=Convert.ToBoolean(input["blocked"]);
  else{
   if(!input.ContainsKey("admin")||!input.ContainsKey("role")||!new[]{"normal","permanent","view"}.Contains(Value(input,"role")))
    throw new HttpStatusException(400,"Invalid");
   person.admin=Convert.ToBoolean(input["admin"]);person.role=Value(input,"role");
  }
  SaveData();return "ok";
 }
 static string Value(Dictionary<string,object> value,string key){object result;return value!=null&&value.TryGetValue(key,out result)?Convert.ToString(result):"";}
 static bool ValidName(string name){return name!=null&&name.Trim().Length>=2&&name.Trim().Length<=50&&Regex.IsMatch(name.Trim(),@"^[\p{L}\p{Nd}][\p{L}\p{M}\p{Nd} ._ʼʻ‘’'-]*$");}
 static string ManageInvites(LanRequest request,bool root){
  if(!root)throw new HttpStatusException(403,"Denied");
  if(request.method=="GET")return Json(data.invites.Where(x=>!x.Value.deleted).Select(x=>new{
   id=x.Key,token=x.Value.token,name=x.Value.name,created=x.Value.created,expires=x.Value.expires,
   used=data.profiles.Values.Count(p=>p.invite==x.Key)
  }).OrderByDescending(x=>x.created).ToArray());
  if(request.method=="POST"){
   int hours;if(!Int32.TryParse(request.body,out hours)||!(hours==1||hours==3))throw new HttpStatusException(400,"Invalid");
   byte[] body=RandomBytes(16);uint expires=(uint)((DateTime.UtcNow-new DateTime(1970,1,1)).TotalSeconds+hours*3600);
   body[0]=(byte)(expires>>24);body[1]=(byte)(expires>>16);body[2]=(byte)(expires>>8);body[3]=(byte)expires;
   byte[] tag=InviteTag(body);byte[] raw=body.Concat(tag.Take(16)).ToArray();string token=Base64Url(raw),id=InviteId(raw);
   var invite=new LanInvite{token=token,name="",created=UtcMilliseconds(),expires=(long)expires*1000};
   data.invites[id]=invite;SaveData();invite.id=id;return Json(invite);
  }
  var input=json.Deserialize<Dictionary<string,object>>(request.body);string inviteId=Value(input,"id");
  LanInvite saved;
  if(!data.invites.TryGetValue(inviteId,out saved))throw new HttpStatusException(404,"Missing");
  if(request.method=="DELETE"){saved.deleted=true;SaveData();return "ok";}
  if(request.method!="PATCH")throw new HttpStatusException(405,"Method");
  int extension;
  if(saved.deleted)throw new HttpStatusException(410,"Deleted");
  if(Int32.TryParse(Value(input,"hours"),out extension)&&(extension==1||extension==3))saved.expires=Math.Max(UtcMilliseconds(),saved.expires)+extension*3600000L;
  else{
   string name=Value(input,"name");if(name.Length>80)throw new HttpStatusException(400,"Invalid");saved.name=name.Trim();
  }
  SaveData();return "ok";
 }
 static byte[] InviteTag(byte[] body){
  using(var hmac=new HMACSHA256(Convert.FromBase64String(data.inviteKey)))
   return hmac.ComputeHash(Encoding.UTF8.GetBytes("registration-v1:").Concat(body).ToArray());
 }
 static long UtcMilliseconds(){return (long)(DateTime.UtcNow-new DateTime(1970,1,1)).TotalMilliseconds;}
 static string Base64Url(byte[] bytes){return Convert.ToBase64String(bytes).TrimEnd('=').Replace('+','-').Replace('/','_');}
 static byte[] FromBase64Url(string value){
  string text=value.Replace('-','+').Replace('_','/');
  text+=new string('=',(4-text.Length%4)%4);return Convert.FromBase64String(text);
 }
 static string Register(LanRequest request,bool client){
  if(!client)throw new HttpStatusException(403,"Denied");
  string[] parts=request.body.Split('|');
  if(parts.Length!=3||!Regex.IsMatch(parts[0],@"^[a-f0-9]{32}$")||!ValidName(parts[1]))throw new HttpStatusException(400,"Invalid");
  byte[] raw;
  try{raw=FromBase64Url(parts[2]);}catch{throw new HttpStatusException(403,"Invalid token");}
  if(raw.Length!=32||Base64Url(raw)!=parts[2]||!InviteTag(raw.Take(16).ToArray()).Take(16).SequenceEqual(raw.Skip(16)))
   throw new HttpStatusException(403,"Invalid token");
  string inviteId=InviteId(raw),profileId=parts[0],revocation=ProfileKey(profileId);
  if(data.revoked.ContainsKey(revocation))throw new HttpStatusException(410,"Deleted");
  LanProfile existing;
  if(data.profiles.TryGetValue(profileId,out existing)){
   if(existing.blocked)throw new HttpStatusException(423,"Blocked");
   if(existing.name==parts[1]&&existing.invite==inviteId)return "registered";
   throw new HttpStatusException(409,"conflict");
  }
  LanInvite invite;
  if(!data.invites.TryGetValue(inviteId,out invite)||invite.deleted)throw new HttpStatusException(410,"Revoked");
  if(UtcMilliseconds()>=invite.expires)throw new HttpStatusException(410,"Expired");
  if(data.profiles.Values.Count(p=>p.invite==inviteId)>=5)throw new HttpStatusException(409,"Token limit reached");
  data.profiles[profileId]=new LanProfile{id=profileId,name=parts[1].Trim().Normalize(),date=DateTime.UtcNow.ToString("o"),invite=inviteId,role="normal"};
  SaveData();return "registered";
 }
 static string Rows(bool admin){
  if(admin)return String.Join("\n",data.rows.Values.Select(row=>RowText(row,true)));
  return String.Join("\n",data.rows.Values.Select(row=>RowText(row,false)));
 }
 static string RowText(LanRow row,bool admin=true){
  var packet=new{values=row.values,kind=row.kind,removed=row.removed,events=admin?row.events:new LanEvent[0]};
  return row.id+"|"+row.rev+"|~"+Convert.ToBase64String(Encoding.UTF8.GetBytes(Json(packet)));
 }
 static string ClearNotices(LanRequest request,bool root,LanProfile person){
  if(!root&&!person.admin)throw new HttpStatusException(403,"Denied");
  if(request.method!="POST")throw new HttpStatusException(405,"Method");
  var body=json.Deserialize<Dictionary<string,object>>(request.body);string release=Value(body,"release");
  if(!Regex.IsMatch(release,@"^\d{1,4}\.\d{1,4}\.\d{1,4}$"))throw new HttpStatusException(400,"Invalid");
  var marker=new LanNotice{at=DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(),release=release};data.noticeClear=marker;SaveData();return Json(marker);
 }
 static bool ValidFields(object value){
  var fields=ArrayValue(value);return fields!=null&&fields.Length>=5&&fields.Length<=302&&(fields.Length-2)%3==0&&
   fields.All(x=>x is string&&((string)x).Length<=3000&&!Regex.IsMatch((string)x,@"[\u0000-\u0008\u000b\u000c\u000e-\u001f]"))&&Convert.ToString(fields[1]).Trim()!="";
 }
 static object[] ArrayValue(object value){
  var array=value as object[];if(array!=null)return array;
  var list=value as System.Collections.IList;if(list==null)return null;
  var result=new object[list.Count];list.CopyTo(result,0);return result;
 }
 static string Submit(LanRequest request,LanProfile person){
  var input=json.Deserialize<Dictionary<string,object>>(request.body);
  string id=Value(input,"id"),baseRev=Value(input,"base"),rev=Value(input,"rev"),kind=Value(input,"kind"),oldKind=Value(input,"oldKind");
  var values=input.ContainsKey("values")?ArrayValue(input["values"]):null;
  var old=input.ContainsKey("old")?ArrayValue(input["old"]):null;
  bool remove=input.ContainsKey("remove")&&Convert.ToBoolean(input["remove"]);
  if(!Regex.IsMatch(rev,@"^[a-f0-9]{32}$")||!Regex.IsMatch(id,@"^(b[0-9]{1,5}|n[a-f0-9]{32}|n[a-f0-9]{64})$")||
   !(baseRev=="0"||Regex.IsMatch(baseRev,@"^[a-f0-9]{32}$"))||!ValidFields(values)||old==null||
   (old.Length>0&&!ValidFields(old))||kind.Length>200||oldKind.Length>200)throw new HttpStatusException(400,"Invalid");
  if(!person.admin&&(person.role=="view"||remove))throw new HttpStatusException(403,"Denied");
  LanRow current;data.rows.TryGetValue(id,out current);
  string live=current==null?"0":current.rev;
  if(live==rev)return "ok";
  if(live!=baseRev)throw new HttpStatusException(409,"Conflict");
  if(current!=null&&current.removed)throw new HttpStatusException(409,"Deleted");
  var proposal=new LanProposal{id=id,@base=baseRev,rev=rev,values=values.Cast<string>().ToArray(),
   old=old.Cast<string>().ToArray(),kind=kind,oldKind=oldKind,remove=remove,
   who=person.name,owner=ProfileKey(person.id),date=DateTime.UtcNow.ToString("o")};
  proposal.detail=remove?"Tashkilot o‘chirildi":Details(proposal.old,proposal.values,oldKind,kind);
  if(person.admin||person.role=="permanent"){Accept(proposal);SaveData();return "ok";}
  foreach(string key in data.requests.Where(x=>x.Value.id==id&&x.Value.owner==proposal.owner).Select(x=>x.Key).ToArray())data.requests.Remove(key);
  data.requests[rev]=proposal;SaveData();return "pending";
 }
 static string Details(string[] old,string[] values,string previousKind,string kind){
  var parts=new List<string>();
  for(int i=0;i<Math.Max(old.Length,values.Length);i++){
   string label=i<2?new[]{"STIR","Tashkilot"}[i]:(1+(i-2)/3)+" · "+new[]{"Ism","Telefon","Lavozim"}[(i-2)%3];
   string a=i<old.Length?old[i]:"",b=i<values.Length?values[i]:"";
   if(a!=b)parts.Add(label+"   "+(a==""?"—":a)+" → "+(b==""?"—":b));
  }
  if(previousKind!=kind)parts.Add("Turi   "+(previousKind==""?"—":previousKind)+" → "+(kind==""?"—":kind));
  return String.Join("\n",parts);
 }
 static void Accept(LanProposal p){
  LanRow previous;data.rows.TryGetValue(p.id,out previous);
  var events=previous==null||previous.events==null?new List<LanEvent>():previous.events.ToList();
  events.Add(new LanEvent{rev=p.rev,who=p.who,at=DateTime.UtcNow.ToString("o"),
   title=(p.remove?"O‘chirildi":p.old.Length>0?"Tahrir":"Yangi tashkilot")+" · "+p.values[1],detail=p.detail});
  data.rows[p.id]=new LanRow{id=p.id,rev=p.rev,values=p.values,kind=p.kind,removed=p.remove,
   events=events.Skip(Math.Max(0,events.Count-20)).ToArray()};
  foreach(string key in data.requests.Where(x=>x.Value.id==p.id).Select(x=>x.Key).ToArray())data.requests.Remove(key);
 }
 static string Review(LanRequest request,LanProfile person){
  var input=json.Deserialize<Dictionary<string,object>>(request.body);string rev=Value(input,"rev");
  LanProposal p;if(!data.requests.TryGetValue(rev,out p))throw new HttpStatusException(409,"Already handled");
  string decision=Value(input,"decision");
  if(decision=="approve"){
   LanRow row;data.rows.TryGetValue(p.id,out row);
   if((row==null?"0":row.rev)!=p.@base)throw new HttpStatusException(409,"Conflict");
   Accept(p);
  }else if(decision=="reject")data.requests.Remove(rev);
  else throw new HttpStatusException(400,"Invalid");
  SaveData();return "ok";
 }
 public static bool SelfTest(){
  LanData saved=data;bool oldTest=selfTest;bool ok=true;
  SelfTestFailure="";
  try{
   data=new LanData();data.inviteKey=Convert.ToBase64String(RandomBytes(32));selfTest=true;
   var create=ManageInvites(new LanRequest{method="POST",body="1"},true);
   var invite=json.Deserialize<Dictionary<string,object>>(create);
   string token=Convert.ToString(invite["token"]),inviteId=Convert.ToString(invite["id"]);
   string userId=new string('a',32),adminId=new string('b',32);
   if(!Regex.IsMatch(token,@"^[A-Za-z0-9_-]{43}$"))throw new InvalidOperationException("invite token format");
   var userHeaders=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase){
    {"Authorization",ClientAuthorization()},{"X-Profile",userId}
   };
   if(Handle(new LanRequest{method="POST",path="/api/records?users=1",headers=userHeaders,body=userId+"|Sinovchi|"+token})!="registered")
    throw new InvalidOperationException("invite registration");
   var person=data.profiles[userId];
   var values=new object[]{"123456789","Sinov tashkiloti","Ism","90","Lavozim"};
   var submit=new Dictionary<string,object>{{"id","b1"},{"base","0"},{"rev",new string('c',32)},
    {"values",values},{"old",new object[0]},{"kind","MTT"},{"oldKind",""},{"remove",false}};
   if(Handle(new LanRequest{method="POST",path="/api/records",headers=userHeaders,body=Json(submit)})!="pending")
    throw new InvalidOperationException("pending request");
   if(data.requests.Count!=1)throw new InvalidOperationException("request storage");
   var admin=new LanProfile{id=adminId,name="Admin",admin=true,role="permanent"};
   data.profiles[adminId]=admin;
   var adminHeaders=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase){
    {"Authorization",ClientAuthorization()},{"X-Profile",adminId}
   };
   string pending=Handle(new LanRequest{method="GET",path="/api/records?requests=1",headers=adminHeaders,body=""});
   if(!pending.Contains("\"who\":\"Sinovchi\"")||!pending.Contains("\"rev\":\""+new string('c',32)+"\""))
    throw new InvalidOperationException("admin request list");
   if(Handle(new LanRequest{method="POST",path="/api/records?requests=1",headers=adminHeaders,
    body=Json(new{rev=new string('c',32),decision="approve"})})!="ok")throw new InvalidOperationException("approval");
   if(!data.rows.ContainsKey("b1")||data.rows["b1"].values[1]!="Sinov tashkiloti"||data.requests.Count!=0)throw new InvalidOperationException("approved row");
   if(data.profiles[userId].invite!=inviteId)throw new InvalidOperationException("profile invitation reference");
   string users=Profiles(new LanRequest{method="GET"},System.Web.HttpUtility.ParseQueryString("?users=1"),true,true);
   if(!users.Contains("\"name\":\"Sinovchi\"")||!users.Contains("\"role\":\"normal\""))
    throw new InvalidOperationException("admin user list");
   string invites=ManageInvites(new LanRequest{method="GET"},true);
   if(!invites.Contains("\"used\":1"))throw new InvalidOperationException("admin invite list");
   var me=json.Deserialize<Dictionary<string,object>>(Handle(new LanRequest{
    method="GET",path="/api/records?me=1",headers=userHeaders,body=""
   }));
   if(Convert.ToString(me["name"])!="Sinovchi")throw new InvalidOperationException("profile endpoint");
   string versions=Handle(new LanRequest{method="GET",path="/api/records?versions=1",headers=userHeaders,body=""});
   if(!versions.Contains("b1|"+new string('c',32)))throw new InvalidOperationException("version endpoint");
   string page=Handle(new LanRequest{method="GET",path="/",headers=userHeaders,body=""});
   if(!page.Contains("Tashkilotlar Plus")||!page.Contains("id=\"source\""))
    throw new InvalidOperationException("admin web resource");
   return ok;
  }catch(Exception ex){SelfTestFailure=ex.GetType().Name+": "+ex.Message;return false;}
  finally{data=saved;selfTest=oldTest;}
 }
 static string ClientAuthorization(){
  byte[] key=Convert.FromBase64String(Release.Key),message=Encoding.UTF8.GetBytes("sync-auth"),token;
  using(var hmac=new HMACSHA256(key))token=hmac.ComputeHash(message);
  return "Bearer "+Convert.ToBase64String(token);
 }
}

sealed class LanData {
 public LanData(){
  profiles=new Dictionary<string,LanProfile>();invites=new Dictionary<string,LanInvite>();
  revoked=new Dictionary<string,string>();rows=new Dictionary<string,LanRow>();
  requests=new Dictionary<string,LanProposal>();
 }
 public string inviteKey{get;set;}
 public bool seeded{get;set;}
 public LanNotice noticeClear{get;set;}
 public Dictionary<string,LanProfile> profiles{get;set;}
 public Dictionary<string,LanInvite> invites{get;set;}
 public Dictionary<string,string> revoked{get;set;}
 public Dictionary<string,LanRow> rows{get;set;}
 public Dictionary<string,LanProposal> requests{get;set;}
}
sealed class LanProfile {public string id{get;set;} public string name{get;set;} public string date{get;set;} public string invite{get;set;} public string role{get;set;} public bool admin{get;set;} public bool blocked{get;set;} public bool deleted{get;set;}}
sealed class LanInvite {public string id{get;set;} public string token{get;set;} public string name{get;set;} public long created{get;set;} public long expires{get;set;} public bool deleted{get;set;}}
sealed class LanRow {public string id{get;set;} public string rev{get;set;} public string[] values{get;set;} public string kind{get;set;} public bool removed{get;set;} public LanEvent[] events{get;set;}}
sealed class LanEvent {public string rev{get;set;} public string who{get;set;} public string at{get;set;} public string title{get;set;} public string detail{get;set;}}
sealed class LanProposal {public string id{get;set;} public string @base{get;set;} public string rev{get;set;} public string[] values{get;set;} public string[] old{get;set;} public string kind{get;set;} public string oldKind{get;set;} public bool remove{get;set;} public string who{get;set;} public string owner{get;set;} public string date{get;set;} public string detail{get;set;}}
sealed class LanNotice {public long at{get;set;} public string release{get;set;}}

partial class App {
 void LocalNetworkSettings(){
  using(var form=new System.Windows.Forms.Form{
   Text="Mahalliy tarmoq serveri",StartPosition=System.Windows.Forms.FormStartPosition.CenterParent,
   ClientSize=new System.Drawing.Size(620,400),FormBorderStyle=System.Windows.Forms.FormBorderStyle.FixedDialog,
   MaximizeBox=false,MinimizeBox=false,Font=Font,BackColor=BackColor
  }){
   var label=new System.Windows.Forms.Label{Text="Server manzili (HTTPS)",Left=22,Top=20,Width=570,Height=25};
   var address=new System.Windows.Forms.TextBox{Left=22,Top=48,Width=570,Height=28,Text=LanServer.ConfiguredUrl};
   if(address.Text=="")address.Text="https://";
   var keyLabel=new System.Windows.Forms.Label{Text="Serverni yoqish uchun administrator kaliti",Left=22,Top=91,Width=570,Height=25};
   var key=new System.Windows.Forms.TextBox{Left=22,Top=119,Width=570,UseSystemPasswordChar=true};
   var info=new System.Windows.Forms.Label{
    Left=22,Top=157,Width=570,Height=92,
    Text="Server shu dastur ishlayotgan kompyuterda va dastur ochiq turganda ishlaydi. Foydalanuvchilar shu LAN manziliga ulanadi. Server sertifikati ushbu Windows hisobiga avtomatik o‘rnatiladi; mijoz kompyuterlariga sertifikatni ishonchli tarzda yetkazing. Windows Firewall so‘rasa, faqat Private networks uchun ruxsat bering."
   };
   var status=new System.Windows.Forms.Label{Left=22,Top=252,Width=570,Height=46,ForeColor=teal};
   var start=new System.Windows.Forms.Button{Text="Serverni yoqish",Left=22,Top=310,Width=132,Height=42};
   var stop=new System.Windows.Forms.Button{Text="To‘xtatish",Left=164,Top=310,Width=112,Height=42};
   var save=new System.Windows.Forms.Button{Text="Manzilni saqlash",Left=286,Top=310,Width=136,Height=42};
   var open=new System.Windows.Forms.Button{Text="Web-admin",Left=432,Top=310,Width=102,Height=42};
   var cert=new System.Windows.Forms.Button{Text="Sertifikat",Left=544,Top=310,Width=76,Height=42};
   foreach(var button in new[]{start,stop,save,open,cert}){
    button.BackColor=teal;button.ForeColor=System.Drawing.Color.White;
    button.FlatStyle=System.Windows.Forms.FlatStyle.Flat;button.FlatAppearance.BorderSize=0;
   }
   form.Controls.AddRange(new System.Windows.Forms.Control[]{label,address,keyLabel,key,info,status,start,stop,save,open,cert});
   status.Text=LanServer.Running?"Server ishlayapti. LAN IP: "+String.Join(", ",LanServer.Addresses):"Server o‘chiq.";
   start.Click+=async delegate{
    start.Enabled=false;
    try{
     if(String.IsNullOrEmpty(userName)||String.IsNullOrEmpty(credential))throw new InvalidOperationException("Avval administrator profiliga kiring.");
     string local=LanServer.Start(key.Text,credential,userName,data,syncState,OrgType);
     key.Clear();LanServer.Configure(local);address.Text=local;
     status.Text="Tarmoq manzili: "+local+" · server faol.";
     await RefreshAccess();
    }catch(Exception ex){status.Text=ex.Message;}
    finally{start.Enabled=true;}
   };
   stop.Click+=delegate{
    LanServer.Stop();status.Text="Server to‘xtatildi.";
   };
   save.Click+=delegate{
    try{
     LanServer.Configure(address.Text);
     status.Text="Manzil saqlandi. O‘zgarishlar uchun dasturni qayta oching.";
    }catch(Exception ex){status.Text=ex.Message;}
   };
   open.Click+=delegate{
    try{System.Diagnostics.Process.Start(address.Text.TrimEnd('/')+"/#admin");}
    catch(Exception ex){status.Text="Web-admin ochilmadi: "+ex.Message;}
   };
   cert.Click+=delegate{
    if(LanServer.Running&&!File.Exists(LanServer.CertificateFile)){status.Text="Sertifikat topilmadi.";return;}
    if(!File.Exists(LanServer.CertificateFile)){status.Text="Avval serverni yoqing.";return;}
    using(var dialog=new System.Windows.Forms.SaveFileDialog{FileName="tashkilotlar-lan.cer",Filter="Sertifikat (*.cer)|*.cer"}){
     if(dialog.ShowDialog(form)==System.Windows.Forms.DialogResult.OK)File.Copy(LanServer.CertificateFile,dialog.FileName,true);
    }
   };
   var install=new System.Windows.Forms.Button{Text="Sertifikatni o‘rnatish…",Left=22,Top=358,Width=180,Height=26};
   var useVercel=new System.Windows.Forms.Button{Text="Vercel rejimiga qaytish",Left=365,Top=358,Width=227,Height=26};
   useVercel.Click+=delegate{
    try{
     LanServer.UseVercel();address.Text="https://";
     status.Text="Vercel manzili tiklandi. O‘zgarishlar uchun dasturni qayta oching.";
    }catch(Exception ex){status.Text="Manzilni tozalab bo‘lmadi: "+ex.Message;}
   };
   install.Click+=delegate{
    using(var dialog=new System.Windows.Forms.OpenFileDialog{Filter="Sertifikat (*.cer)|*.cer"}){
     if(dialog.ShowDialog(form)!=System.Windows.Forms.DialogResult.OK)return;
     try{
      string fingerprint;
      using(var certificate=new X509Certificate2(dialog.FileName))
       fingerprint=BitConverter.ToString(SHA256.Create().ComputeHash(certificate.RawData)).Replace("-"," ");
      if(System.Windows.Forms.MessageBox.Show(form,"Faqat administratordan ishonchli kanal orqali olgan sertifikatni o‘rnating.\n\nSHA-256:\n"+fingerprint+"\n\nIshonchli sertifikat sifatida o‘rnatasizmi?","Sertifikatni tekshiring",System.Windows.Forms.MessageBoxButtons.YesNo,System.Windows.Forms.MessageBoxIcon.Warning)!=System.Windows.Forms.DialogResult.Yes)return;
      LanServer.ImportCertificate(dialog.FileName);status.Text="Sertifikat o‘rnatildi. Server manzilini saqlang.";
     }catch(Exception ex){status.Text="Sertifikat o‘rnatilmadi: "+ex.Message;}
    }
   };
   form.Controls.AddRange(new System.Windows.Forms.Control[]{install,useVercel});
   form.ShowDialog(this);
  }
 }
}
