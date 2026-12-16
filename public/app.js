const $=s=>document.querySelector(s), button=$('button'), out=$('output');
let release;
async function get(url){
 const res=await fetch(url,{cache:'no-store'});
 if(!res.ok)throw Error();
 return res;
}
get('release.txt').then(r=>r.text()).then(t=>{
 release=t.trim().split('|');
 $('#version').textContent='v'+release[0];button.disabled=false;
}).catch(()=>out.textContent='Sahifani qayta oching.');
const sha=data=>crypto.subtle.digest('SHA-256',data);
async function digest(data){
 return Array.from(new Uint8Array(await sha(data)),v=>v.toString(16).padStart(2,'0')).join('').toUpperCase();
}
$('form').onsubmit=async e=>{
 e.preventDefault();button.disabled=true;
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
  a.href=URL.createObjectURL(new Blob([exe]));a.download='Tashkilotlar-Plus.exe';a.click();
  setTimeout(()=>URL.revokeObjectURL(a.href),60000);
  $('#key').value='';out.textContent='Yuklash boshlandi. Faylni yozish mumkin bo‘lgan papkadan oching.';
 }catch{out.textContent='Yuklab bo‘lmadi. Internetni tekshirib, sahifani yangilang.';}
 finally{button.disabled=false;}
};
const admin=$('#admin'), access=$('#access'), message=$('#message'), directory=$('#directory');
let session='',pending,expiry;
function logout(){
 clearTimeout(expiry);
 pending?.abort(); session=''; access.reset();
 directory.hidden=true;access.hidden=false;
 $('#admin tbody').replaceChildren();message.textContent='';
}
async function loadUsers(){
 pending?.abort();
 const req=new AbortController();pending=req;
 message.textContent='Tekshirilmoqda…';
 try{
  const res=await fetch('/.netlify/functions/records?users=1',{
   cache:'no-store',signal:req.signal,headers:{Authorization:'Bearer '+session}
  });
  if(!res.ok)throw Error(String(res.status));
  const users=await res.json();
  if(req.signal.aborted)return;
  const fmt=new Intl.DateTimeFormat('uz-UZ',{timeZone:'Asia/Tashkent',dateStyle:'medium',timeStyle:'short'});
  const body=$('#admin tbody');body.replaceChildren();
  for(const user of users){
   const row=body.insertRow();
   row.insertCell().textContent=user.name;
   row.insertCell().textContent=fmt.format(new Date(user.date));
  }
  directory.hidden=false;access.hidden=true;
  message.textContent=users.length?'Ro‘yxatdan o‘tganlar soni — '+users.length:'Hozircha hech kim ro‘yxatdan o‘tmagan.';
  clearTimeout(expiry);expiry=setTimeout(logout,300000);
 }catch(err){
  if(req.signal.aborted)return;
  logout();message.textContent=err.message==='403'?'Administrator kaliti noto‘g‘ri.':'Ro‘yxatni yuklab bo‘lmadi. Qayta urinib ko‘ring.';
 }
}
access.onsubmit=e=>{e.preventDefault();session=$('#adminKey').value.trim();access.reset();loadUsers();};
$('#reload').onclick=loadUsers;
$('#logout').onclick=logout;
admin.ontoggle=()=>{if(!admin.open)logout();};
window.addEventListener('pagehide',logout);
if(location.hash==='#admin')admin.open=true;
