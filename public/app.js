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
$('#source').textContent='Ma’lumot manbai: '+location.origin+'. Ushbu panel faqat shu manzil serveridagi foydalanuvchi va so‘rovlarni ko‘rsatadi.';
let session='',pending,expiry,tokenClock;
function logout(){
 $('#inviteList').replaceChildren();$('#inviteStatus').textContent='';
 $('#generate').disabled=false;
 clearTimeout(expiry);
 clearInterval(tokenClock);
 pending?.abort(); session=''; access.reset();
 $('#requests').replaceChildren();directory.hidden=true;access.hidden=false;
 $('#admin tbody').replaceChildren();message.textContent='';
}
$('#generate').onclick=async()=>{
 const signal=pending.signal, status=$('#inviteStatus');
 $('#generate').disabled=true;status.textContent='Token yaratilmoqda…';
 try{
  const res=await fetch('/api/records?users=1&invite=1',{method:'POST',cache:'no-store',signal,
   headers:{Authorization:'Bearer '+session},body:$('#hours').value});
  if(!res.ok)throw Error();
  if(signal.aborted)return;
  status.textContent='Token yaratildi.';await loadUsers();
 }catch{if(!signal.aborted)status.textContent='Token yaratilmadi. Qayta urinib ko‘ring.';}
 finally{$('#generate').disabled=false;}
};
function tokenTitle(item){return item.name||'Token '+item.id.slice(0,10);}
function renderTokens(invites,fmt,send){
 const list=$('#inviteList');list.replaceChildren();
 clearInterval(tokenClock);
 const refreshTimes=[];
 if(!invites.length)list.textContent='Saqlangan tokenlar yo‘q.';
 for(const item of invites){
  const card=document.createElement('div');card.className='review';card.id='invite-'+item.id;
  const title=document.createElement('strong');title.textContent=tokenTitle(item);
  const info=document.createElement('p');
  const refresh=()=>{info.textContent=item.used+'/5 o‘rin band · '+(item.expires<=Date.now()?'Muddati tugagan':'Amal qiladi')+' · '+fmt.format(item.expires)+' (Toshkent)';};
  refresh();refreshTimes.push(refresh);
  const field=document.createElement('input');field.readOnly=true;field.value=item.token;field.setAttribute('aria-label',title.textContent);
  card.append(title,info,field);
  function button(label,fn){
   const el=document.createElement('button');el.type='button';el.className='secondary';el.textContent=label;el.onclick=fn;card.append(el);return el;
  }
  const copyStatus=document.createElement('span');copyStatus.setAttribute('role','status');
  button('Nusxalash',async()=>{
   try{
    await navigator.clipboard.writeText(field.value);
    copyStatus.textContent='Token nusxalandi.';
   }catch{
    field.focus();field.select();
    copyStatus.textContent='Token tanlandi. Nusxalash uchun Ctrl+C ni bosing.';
   }
  });
  button('Nomini tahrirlash',()=>{
   const name=prompt('Token nomi (80 belgigacha)',item.name);
   if(name!==null&&name.trim()!==item.name){
    if(name.trim().length>80){alert('Nom 80 belgigacha bo‘lishi mumkin.');return;}
    send('users=1&invite','PATCH',{id:item.id,name:name.trim()});
   }
  });
  for(const hours of [1,3])button('+'+hours+' soat',()=>send('users=1&invite','PATCH',{id:item.id,hours}));
  button('O‘chirish',()=>{
   if(confirm(title.textContent+' o‘chirilsinmi? Shu token bilan yangi ro‘yxatdan o‘tish yopiladi.'))
    send('users=1&invite','DELETE',{id:item.id});
  }).className='reject';
  const reference=document.createElement('p');
  reference.textContent='Token ID · '+item.id.slice(0,10);
  card.append(reference,copyStatus);list.append(card);
 }
 if(refreshTimes.length)tokenClock=setInterval(()=>refreshTimes.forEach(refresh=>refresh()),1000);
}
async function loadUsers(){
 pending?.abort();
 const req=new AbortController();pending=req;
 message.textContent='Tekshirilmoqda…';
 try{
  const res=await fetch('/api/records?users=1',{
   cache:'no-store',signal:req.signal,headers:{Authorization:'Bearer '+session}
  });
  if(!res.ok)throw Error(String(res.status));
  const users=await res.json();
  const tokenResponse=await fetch('/api/records?users=1&invite=1',{cache:'no-store',signal:req.signal,headers:{Authorization:'Bearer '+session}});
  if(!tokenResponse.ok)throw Error(String(tokenResponse.status));
  const invites=await tokenResponse.json();
  const review=await fetch('/api/records?requests=1',{cache:'no-store',signal:req.signal,headers:{Authorization:'Bearer '+session}});
  if(!review.ok)throw Error(String(review.status));
  const requests=await review.json();
  if(req.signal.aborted)return;
  const fmt=new Intl.DateTimeFormat('uz-UZ',{timeZone:'Asia/Tashkent',dateStyle:'short',timeStyle:'short'});
  const body=$('#admin tbody');body.replaceChildren();
  const send=async(route,method,body)=>{
   directory.inert=true;
   try{
    const response=await fetch('/api/records?'+route+'=1',{
     method,headers:{Authorization:'Bearer '+session,'Content-Type':'application/json'},body:JSON.stringify(body),signal:req.signal
    });
    if(!response.ok)throw Error(String(response.status));
    if(!req.signal.aborted)await loadUsers();
   }catch(err){
    if(!req.signal.aborted){
     await loadUsers();
     if(session)message.textContent=err.message==='409'?'So‘rov allaqachon ko‘rib chiqilgan yoki yozuv o‘zgargan.':'O‘zgarish tasdiqlanmadi. Ro‘yxatni tekshiring.';
    }
   }finally{directory.inert=false;}
  };
  const cards=$('#requests');cards.replaceChildren();
  renderTokens(invites,fmt,send);
  $('#pendingTitle').textContent='Tasdiqlash so‘rovlari · '+requests.length;
  for(const p of requests){
   const card=document.createElement('div');card.className='review';
   const title=document.createElement('strong');
   title.textContent=(p.old.length?'Tahrir':'Yangi tashkilot')+' · '+p.values[1];
   const info=document.createElement('p');info.textContent=p.who+' · '+fmt.format(new Date(p.date))+'\n'+p.detail;
   const full=document.createElement('details'), summary=document.createElement('summary'), values=document.createElement('p');
   summary.textContent='Yangi ma’lumotlarni to‘liq ko‘rish';
   values.textContent=['STIR  '+(p.values[0]||'—'),p.values[1],p.kind,...p.values.slice(2)].join('\n');
   full.append(summary,values);card.append(title,info,full);
   for(const decision of ['approve','reject']){
    const b=document.createElement('button');b.type='button';b.className=decision;
    b.textContent=decision==='approve'?'Tasdiqlash':'Rad etish';
    b.onclick=()=>{if(confirm(p.values[1]+' — '+b.textContent+'?'))send('requests','POST',{rev:p.rev,decision});};
    card.append(b);
   }
   cards.append(card);
  }
  for(const user of users){
   const row=body.insertRow();
   row.insertCell().textContent=user.name;
   const origin=document.createElement('small');origin.style.display='block';origin.style.color='#466170';
   const invite=invites.find(item=>item.id===user.inviteId);
   if(invite){
    const link=document.createElement('a');link.href='#invite-'+invite.id;link.textContent=tokenTitle(invite);origin.append(link);
   }else origin.textContent=user.inviteId?'Arxiv ID · '+user.inviteId.slice(0,10):'Token qaydi yo‘q';
   row.cells[0].append(origin);
   row.insertCell().textContent=fmt.format(new Date(user.date));
   const role=document.createElement('select'),toggle=document.createElement('input');
   for(const [id,title] of [['normal','Oddiy foydalanuvchi'],['permanent','Doimiy ruxsat'],['view','Faqat ko‘rish va nusxalash']])role.add(new Option(title,id));
   role.value=user.role;role.disabled=user.admin;role.setAttribute('aria-label',user.name+' roli');
   toggle.type='checkbox';toggle.checked=user.admin;toggle.setAttribute('role','switch');
   toggle.setAttribute('aria-label',user.name+' adminlik huquqi');
   const update=()=>send('users','PATCH',{id:user.id,role:role.value,admin:toggle.checked});
   role.onchange=update;
   toggle.onchange=()=>{
    if(confirm(user.name+' uchun adminlik '+(toggle.checked?'yoqilsinmi?':'o‘chirilsinmi?')))update();
    else toggle.checked=user.admin;
   };
   row.insertCell().append(role);row.insertCell().append(toggle);
   if(user.blocked){
    role.disabled=toggle.disabled=true;
    const badge=document.createElement('strong');badge.className='blocked';
    badge.textContent='Bloklangan';row.cells[0].append(badge);
   }
   const actions=row.insertCell();actions.className='actions';
   const block=document.createElement('button'),remove=document.createElement('button');
   block.type=remove.type='button';
   block.textContent=user.blocked?'Blokdan chiqarish':'Bloklash';
   block.className=user.blocked?'':'secondary';
   block.onclick=()=>{
    if(confirm(user.name+(user.blocked?' blokdan chiqarilsinmi?':' bloklansinmi?')))
     send('users','PATCH',{id:user.id,blocked:!user.blocked});
   };
   remove.textContent='O‘chirish';remove.className='reject';
   remove.onclick=()=>{
    if(confirm(user.name+' profili butunlay o‘chirilsinmi? Qayta ro‘yxatdan o‘tish uchun yangi token kerak bo‘ladi. Tashkilotlar saqlanadi.'))
     send('users','DELETE',{id:user.id});
   };
   actions.append(block,remove);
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
