const $=s=>document.querySelector(s), button=$('form button'), serverButton=$('#serverDownload'), out=$('output');
const localServer=location.port==='8765'||location.hostname==='localhost'||/^(10\.|127\.|192\.168\.|172\.(1[6-9]|2\d|3[01])\.)/.test(location.hostname);
let release;
async function get(url){
 const res=await fetch(url,{cache:'no-store'});
 if(!res.ok)throw Error();
 return res;
}
if(localServer){
 $('article').hidden=true;$('main>footer').hidden=true;
}else{
 get('release.txt').then(r=>r.text()).then(t=>{
  release=t.trim().split('|');
  $('#version').textContent='v'+release[0];button.disabled=serverButton.disabled=false;
 }).catch(()=>out.textContent='Sahifani qayta oching.');
}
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
$('#source').textContent='Ma’lumot manbai: '+location.origin+'. '+(localServer?'Lokal LAN server boshqaruvi.':'Faqat bir martalik ko‘chirish eksporti.');
let migrationData,expiry,session='',pending,tokenClock;
function logout(){
 clearTimeout(expiry);clearInterval(tokenClock);pending?.abort();migrationData=null;session='';access.reset();
 directory.hidden=true;access.hidden=false;message.textContent='';
 $('#localAdmin').hidden=true;$('#migrationAdmin').hidden=true;
}
function tokenTitle(item){return item.name||'Token '+item.id.slice(0,10);}
function renderTokens(invites,fmt,send){
 const list=$('#inviteList');list.replaceChildren();clearInterval(tokenClock);
 const refresh=[];
 if(!invites.length)list.textContent='Saqlangan tokenlar yo‘q.';
 for(const item of invites){
  const card=document.createElement('div');card.className='review';
  const title=document.createElement('strong');title.textContent=tokenTitle(item);
  const info=document.createElement('p');
  const updateTime=()=>{info.textContent=item.used+'/5 o‘rin band · '+(item.expires<=Date.now()?'Muddati tugagan':'Amal qiladi')+' · '+fmt.format(item.expires);};
  updateTime();refresh.push(updateTime);
  const field=document.createElement('input');field.readOnly=true;field.value=item.token;
  const copy=document.createElement('button');copy.type='button';copy.textContent='Nusxalash';
  const copyStatus=document.createElement('span');
  copy.onclick=async()=>{try{await navigator.clipboard.writeText(field.value);copyStatus.textContent='Token nusxalandi.';}
   catch{field.focus();field.select();copyStatus.textContent='Token tanlandi. Ctrl+C ni bosing.';}};
  const name=document.createElement('button');name.type='button';name.textContent='Nomini tahrirlash';
  name.onclick=()=>{const value=prompt('Token nomi (80 belgigacha)',item.name);if(value!==null&&value.trim()!==item.name&&value.trim().length<=80)send('users=1&invite','PATCH',{id:item.id,name:value.trim()});};
  const extend1=document.createElement('button'),extend3=document.createElement('button');
  extend1.type=extend3.type='button';extend1.textContent='+1 soat';extend3.textContent='+3 soat';
  extend1.onclick=()=>send('users=1&invite','PATCH',{id:item.id,hours:1});
  extend3.onclick=()=>send('users=1&invite','PATCH',{id:item.id,hours:3});
  const remove=document.createElement('button');remove.type='button';remove.className='reject';remove.textContent='O‘chirish';
  remove.onclick=()=>{if(confirm('Token o‘chirilsinmi?'))send('users=1&invite','DELETE',{id:item.id});};
  card.append(title,info,field,copy,name,extend1,extend3,remove,copyStatus);list.append(card);
 }
 if(refresh.length)tokenClock=setInterval(()=>refresh.forEach(fn=>fn()),1000);
}
async function loadUsers(){
 pending?.abort();const req=new AbortController();pending=req;message.textContent='Tekshirilmoqda…';
 try{
  const headers={Authorization:'Bearer '+session},options={cache:'no-store',signal:req.signal,headers};
  const response=await fetch('/api/records?users=1',options);if(!response.ok)throw Error(String(response.status));
  const users=await response.json();
  const tokenResponse=await fetch('/api/records?users=1&invite=1',options);if(!tokenResponse.ok)throw Error(String(tokenResponse.status));
  const invites=await tokenResponse.json();
  const review=await fetch('/api/records?requests=1',options);if(!review.ok)throw Error(String(review.status));
  const requests=await review.json();if(req.signal.aborted)return;
  const fmt=new Intl.DateTimeFormat('uz-UZ',{timeZone:'Asia/Tashkent',dateStyle:'short',timeStyle:'short'});
  const send=async(route,method,body)=>{
   try{
    const result=await fetch('/api/records?'+route+'=1',{method,signal:req.signal,
     headers:{Authorization:'Bearer '+session,'Content-Type':'application/json'},
     body:body?JSON.stringify(body):undefined});
    if(!result.ok)throw Error(String(result.status));
    if(!req.signal.aborted)await loadUsers();
   }catch(error){if(!req.signal.aborted){await loadUsers();message.textContent=error.message==='409'?'So‘rov to‘qnashdi yoki avval ko‘rib chiqilgan.':'O‘zgarish saqlanmadi.';}}
  };
  const body=$('#localAdmin tbody');body.replaceChildren();renderTokens(invites,fmt,send);
  const cards=$('#requests');cards.replaceChildren();$('#pendingTitle').textContent='Tasdiqlash so‘rovlari · '+requests.length;
  for(const item of requests){
   const card=document.createElement('section');card.className='review';
   const title=document.createElement('strong');title.textContent=(item.old.length?'Tahrir':'Yangi tashkilot')+' · '+item.values[1];
   const details=document.createElement('p');details.textContent=item.who+' · '+fmt.format(new Date(item.date))+'\n'+item.detail;
   const full=document.createElement('details'),summary=document.createElement('summary'),values=document.createElement('p');
   summary.textContent='Yangi ma’lumotlarni ko‘rish';values.textContent=item.values.join('\n');full.append(summary,values);
   card.append(title,details,full);
   for(const decision of ['approve','reject']){
    const action=document.createElement('button');action.type='button';action.textContent=decision==='approve'?'Tasdiqlash':'Rad etish';
    action.onclick=()=>{if(confirm(title.textContent+' — '+action.textContent+'?'))send('requests','POST',{rev:item.rev,decision});};
    card.append(action);
   }
   cards.append(card);
  }
  for(const user of users){
   const row=body.insertRow(),name=row.insertCell();name.textContent=user.name;
   const invite=invites.find(item=>item.id===user.inviteId),origin=document.createElement('small');
   origin.textContent=invite?tokenTitle(invite):user.inviteId?'Token ID · '+user.inviteId.slice(0,10):'Token qaydi yo‘q';
   name.append(document.createElement('br'),origin);row.insertCell().textContent=fmt.format(new Date(user.date));
   const role=document.createElement('select');
   for(const [id,title] of [['normal','Oddiy foydalanuvchi'],['permanent','Doimiy ruxsat'],['view','Faqat ko‘rish']])role.add(new Option(title,id));
   role.value=user.role;role.disabled=user.admin;
   const toggle=document.createElement('input');toggle.type='checkbox';toggle.checked=user.admin;
   const update=()=>send('users','PATCH',{id:user.id,role:role.value,admin:toggle.checked});
   role.onchange=update;toggle.onchange=()=>{if(confirm('Administrator huquqi o‘zgartirilsinmi?'))update();else toggle.checked=user.admin;};
   row.insertCell().append(role);row.insertCell().append(toggle);
   const actions=row.insertCell(),block=document.createElement('button'),remove=document.createElement('button');
   block.type=remove.type='button';block.textContent=user.blocked?'Blokdan chiqarish':'Bloklash';
   block.onclick=()=>send('users','PATCH',{id:user.id,blocked:!user.blocked});
   remove.textContent='O‘chirish';remove.className='reject';remove.onclick=()=>{if(confirm(user.name+' profili o‘chirilsinmi?'))send('users','DELETE',{id:user.id});};
   actions.append(block,remove);
  }
  directory.hidden=false;access.hidden=true;$('#localAdmin').hidden=false;$('#migrationAdmin').hidden=true;
  message.textContent=users.length?'Ro‘yxatdan o‘tganlar soni — '+users.length:'Hozircha foydalanuvchilar yo‘q.';
  expiry=setTimeout(logout,300000);
 }catch(error){
  if(req.signal.aborted)return;
  logout();message.textContent=error.message==='403'?'Administrator kaliti noto‘g‘ri yoki lokal serverga ruxsat yo‘q.':
   'Lokal server javob bermadi ('+error.message+'). Server ishlayotganini va manzilni tekshiring.';
 }
}
$('#generate').onclick=async()=>{
 $('#generate').disabled=true;$('#inviteStatus').textContent='Token yaratilmoqda…';
 try{const response=await fetch('/api/records?users=1&invite=1',{method:'POST',headers:{Authorization:'Bearer '+session},body:$('#hours').value});
  if(!response.ok)throw Error();$('#inviteStatus').textContent='Token yaratildi.';await loadUsers();}
 catch{$('#inviteStatus').textContent='Token yaratilmadi.';}finally{$('#generate').disabled=false;}
};
async function loadMigration(){
 message.textContent='Administrator kaliti tekshirilmoqda…';
 try{
  const response=await fetch('/api/records?migration=1',{cache:'no-store',headers:{Authorization:'Bearer '+$('#adminKey').value.trim()}});
  if(!response.ok)throw Error(String(response.status));
  migrationData=await response.json();
  $('#migrationSummary').textContent=migrationData.profiles.length+' profil · '+migrationData.invites.length+
   ' taklif · '+migrationData.rows.length+' tashkilot yozuvi · '+migrationData.requests.length+' so‘rov';
  directory.hidden=false;access.hidden=true;$('#migrationAdmin').hidden=false;$('#localAdmin').hidden=true;
  message.textContent='Eksport tayyor. Faylni maxfiy saqlang.';
  expiry=setTimeout(logout,300000);
 }catch(error){logout();message.textContent=error.message==='403'?'Vercel administrator kaliti noto‘g‘ri.':
  'Eksport olinmadi ('+error.message+'). Vercel Blob ombori va deploy holatini tekshiring.';}
}
access.onsubmit=e=>{e.preventDefault();if(localServer){session=$('#adminKey').value.trim();loadUsers();}else loadMigration();};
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
$('#reload').onclick=loadUsers;
$('#logout').onclick=logout;
admin.ontoggle=()=>{if(!admin.open)logout();};
window.addEventListener('pagehide',logout);
if(location.hash==='#admin')admin.open=true;
