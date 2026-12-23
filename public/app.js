const $=s=>document.querySelector(s), button=$('form button'), serverButton=$('#serverDownload'), out=$('output');
let release;
async function get(url){
 const res=await fetch(url,{cache:'no-store'});
 if(!res.ok)throw Error();
 return res;
}
get('release.txt').then(r=>r.text()).then(t=>{
 release=t.trim().split('|');
 $('#version').textContent='v'+release[0];button.disabled=serverButton.disabled=false;
}).catch(()=>out.textContent='Sahifani qayta oching.');
const sha=data=>crypto.subtle.digest('SHA-256',data);
async function digest(data){
 return Array.from(new Uint8Array(await sha(data)),v=>v.toString(16).padStart(2,'0')).join('').toUpperCase();
}
async function downloadPackage(filename,control){
 control.disabled=true;
 try{
  out.textContent='Paket yuklanmoqda…';
  const data=await (await get('package.bin?v='+release[0])).arrayBuffer();
  if(await digest(data)!==release[1])throw Error();
  const raw=await sha(new TextEncoder().encode($('#key').value.trim()));
  const key=await crypto.subtle.importKey('raw',raw,'AES-CBC',false,['decrypt']);
  let exe;
  try{
   exe=await crypto.subtle.decrypt({name:'AES-CBC',iv:data.slice(0,16)},key,data.slice(16));
   if(await digest(exe)!==release[2])throw Error();
  }catch{out.textContent='Kalit noto‘g‘ri. Qayta kiriting.';return;}
  const a=document.createElement('a');
  a.href=URL.createObjectURL(new Blob([exe]));a.download=filename;a.click();
  setTimeout(()=>URL.revokeObjectURL(a.href),60000);
  $('#key').value='';out.textContent='Yuklash boshlandi: '+filename+'. Faylni yozish mumkin bo‘lgan papkadan oching.';
 }catch{out.textContent='Yuklab bo‘lmadi. Internetni tekshirib, sahifani yangilang.';}
 finally{control.disabled=false;}
}
$('form').onsubmit=e=>{
 e.preventDefault();downloadPackage('Tashkilotlar-Plus.exe',button);
};
serverButton.onclick=()=>downloadPackage('Tashkilotlar-Server.exe',serverButton);
const admin=$('#admin'),access=$('#access'),message=$('#message'),directory=$('#directory');
$('#source').textContent='Ma’lumot manbai: '+location.origin+'. Ushbu panel faqat bir martalik ma’lumot ko‘chirish eksportini beradi.';
let migrationData,expiry;
function logout(){
 clearTimeout(expiry);migrationData=null;access.reset();
 directory.hidden=true;access.hidden=false;message.textContent='';
}
async function loadMigration(){
 message.textContent='Administrator kaliti tekshirilmoqda…';
 try{
  const response=await fetch('/api/records?migration=1',{cache:'no-store',headers:{Authorization:'Bearer '+$('#adminKey').value.trim()}});
  if(!response.ok)throw Error(String(response.status));
  migrationData=await response.json();
  $('#migrationSummary').textContent=
   migrationData.profiles.length+' profil · '+migrationData.invites.length+' taklif · '+
   migrationData.rows.length+' tashkilot yozuvi · '+migrationData.requests.length+' kutilayotgan so‘rov';
  directory.hidden=false;access.hidden=true;message.textContent='Eksport tayyor. Faylni faqat LAN serverga import qiling.';
  expiry=setTimeout(logout,300000);
 }catch(error){
  logout();
  message.textContent=error.message==='403'?'Administrator kaliti noto‘g‘ri.':'Eksport olinmadi. Blob ombori va Vercel deploy holatini tekshiring.';
 }
}
access.onsubmit=e=>{e.preventDefault();loadMigration();};
$('#downloadMigration').onclick=()=>{
 if(!migrationData)return;
 const blob=new Blob([JSON.stringify(migrationData)],{type:'application/json'});
 const link=document.createElement('a');
 link.href=URL.createObjectURL(blob);
 link.download='tashkilotlar-vercel-migration.json';
 link.click();
 setTimeout(()=>URL.revokeObjectURL(link.href),60000);
 message.textContent='Eksport fayli yuklandi. Uni maxfiy saqlang va LAN serverga import qiling.';
};
$('#logout').onclick=logout;
admin.ontoggle=()=>{if(!admin.open)logout();};
window.addEventListener('pagehide',logout);
if(location.hash==='#admin')admin.open=true;
