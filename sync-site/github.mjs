import {createCipheriv,createDecipheriv,randomBytes,createHash} from "node:crypto";
const reply=(msg,status=200)=>new Response(msg,{status,headers:{"cache-control":"no-store"}});
async function secret(db){
 let key=await db.get("seal");
 if(!key){
  await db.set("seal",randomBytes(32).toString("base64"),{onlyIfNew:true});
  key=await db.get("seal");
 }
 return Buffer.from(key,"base64");
}
export function seal(key,data){
 const iv=randomBytes(12),cipher=createCipheriv("aes-256-gcm",key,iv);
 const body=Buffer.concat([cipher.update(JSON.stringify(data)),cipher.final()]);
 return Buffer.concat([iv,cipher.getAuthTag(),body]).toString("base64");
}
export function open(key,text){
 const bytes=Buffer.from(text,"base64");
 const cipher=createDecipheriv("aes-256-gcm",key,bytes.subarray(0,12));
 cipher.setAuthTag(bytes.subarray(12,28));
 return JSON.parse(Buffer.concat([cipher.update(bytes.subarray(28)),cipher.final()]).toString());
}
export async function relay(db,req,request=fetch){
 if(req.method==="GET"){
  const state=await db.get("directory",{type:"json"});
  if(!state||!Object.keys(state.queue).length){
    if(await db.get("verified"))return reply("");
    return reply(seal(await secret(db),{}));
  }
  return reply(seal(await secret(db),{...state.live,...state.queue}));
 }
 if(req.method!=="POST")return reply("Method",405);
 const sha=await req.text();
 if(!/^[a-f0-9]{40}$/.test(sha))return reply("Invalid",400);
 const current=await db.get("directory",{type:"json"});
 if((!current||!Object.keys(current.queue).length)&&await db.get("verified"))return reply("idle");
 const file=await request("https://raw.githubusercontent.com/Munis886/tashkilot/"+sha+"/records.enc");
 if(!file.ok)return reply("GitHub read",503);
 let bundle;
 try{bundle=open(await secret(db),await file.text());}catch{return reply("Invalid package",400);}
 await db.set("verified",sha);
 if(!current)return reply("verified");
 for(let i=0;i<5;i++){
  const stored=await db.getWithMetadata("directory",{type:"json"});
  const {live,queue}=stored.data;
  let n=0;
  for(const [id,row] of Object.entries(queue)){
   if(bundle[id]===row){live[id]=bundle[id];delete queue[id];n++;}
  }
  if(!n)return reply("idle");
  if((await db.set("directory",JSON.stringify(stored.data),{onlyIfMatch:stored.etag})).modified)return reply("published");
 }
 return reply("Busy",503);
}
// Use a separate store so usernames never enter the GitHub queue.
const json=value=>Response.json(value,{headers:{"Cache-Control":"no-store"}});
const profileKey=id=>createHash("sha256").update("profile:"+id).digest("hex");
const roles=["normal","permanent","view"];
function publicProfile(key,id,cipher){
 const person=open(key,cipher);
 return {id:profileKey(id),name:person.name,date:person.date,role:person.role||"normal",admin:person.admin===true,blocked:person.blocked===true};
}
import {createHmac,timingSafeEqual} from "node:crypto";
function inviteTag(key,body){
 return createHmac("sha256",key).update("registration-v1:").update(body).digest().subarray(0,16);
}
const inviteId=raw=>createHash("sha256").update(raw).digest("hex");
async function manageInvites(db,req){
 const key=await secret(db);
 if(req.method==="GET"){
  const rows=await db.get("profiles",{type:"json"})||{};
  const list=[],usage=new Map();
  for(const [id,cipher] of Object.entries(rows)){
   const entry=open(key,cipher);
   if(id.startsWith("invite:")){
    if(!entry.deleted)list.push({...entry,id:id.slice(7)});
   }else if(entry.invite)usage.set(entry.invite,(usage.get(entry.invite)||0)+1);
  }
  return json(list.sort((a,b)=>b.created-a.created).map(x=>({...x,used:usage.get(x.id)||0})));
 }
 let id,created,change;
 if(req.method==="POST"){
  const hours=await req.text();
  if(!["1","3"].includes(hours))return reply("Invalid",400);
  const body=randomBytes(16);
  const until=Math.floor(Date.now()/1000)+Number(hours)*3600;
  body.writeUInt32BE(until);
  const raw=Buffer.concat([body,inviteTag(key,body)]);
  id=inviteId(raw);
  created={token:raw.toString("base64url"),name:"",created:Date.now(),expires:until*1000};
 }else if(req.method==="PATCH"||req.method==="DELETE"){
  try{change=await req.json();}catch{return reply("Invalid",400);}
  id=change?.id;
  if(typeof id!=="string"||!(/^[a-f0-9]{64}$/).test(id))return reply("Invalid",400);
  if(req.method==="PATCH"&&!(typeof change.name==="string"&&change.name.trim().length<=80)&&![1,3].includes(change.hours))return reply("Invalid",400);
 }else return reply("Method",405);
 const slot="invite:"+id;
 for(let attempt=0;attempt<6;attempt++){
  const stored=await db.getWithMetadata("profiles",{type:"json"});
  const rows=stored?.data||{};
  let entry=created;
  if(!created){
   if(!rows[slot])return reply("Missing",404);
   entry=open(key,rows[slot]);
   if(entry.deleted)return reply("Deleted",410);
   if(req.method==="DELETE")entry={deleted:true};
   else if([1,3].includes(change.hours))entry.expires=Math.max(Date.now(),entry.expires)+change.hours*3600000;
   else entry.name=change.name.trim();
  }
  rows[slot]=seal(key,entry);
  if((await db.set("profiles",JSON.stringify(rows),stored?{onlyIfMatch:stored.etag}:{onlyIfNew:true})).modified)
   return created?json({...created,id}):reply("ok");
 }
 return reply("Busy",503);
}
export async function profiles(db,req,admin,client){
 if(new URL(req.url).searchParams.has("invite"))return admin?manageInvites(db,req):reply("Denied",403);
 if(req.method==="GET"){
  if(!admin)return reply("Denied",403);
  const data=await db.get("profiles",{type:"json"})||{};
  const key=await secret(db);
  const list=Object.entries(data).filter(([id])=>id.length===32).map(([id,v])=>({...publicProfile(key,id,v),inviteId:open(key,v).invite||null})).sort((a,b)=>b.date.localeCompare(a.date));
  return Response.json(list,{headers:{"Cache-Control":"no-store"}});
 }
 if((req.method==="PATCH"||req.method==="DELETE")&&admin){
  const {id,admin:enabled,role,blocked}=await req.json();
  const remove=req.method==="DELETE";
  if(!remove&&(blocked===undefined?typeof enabled!=="boolean"||!roles.includes(role):typeof blocked!=="boolean"))return reply("Invalid",400);
  const key=await secret(db);
  for(let i=0;i<5;i++){
   const stored=await db.getWithMetadata("profiles",{type:"json"});
   const users=stored?.data||{};
   const token=Object.keys(users).find(k=>k.length===32&&profileKey(k)===id);
   if(!token)return reply("Missing",404);
   const person=open(key,users[token]);
   if(remove){
    // Retain only a revocation marker and the spent invitation digest.
    delete users[token];
    users[id]=seal(key,{invite:person.invite});
   }else if(blocked!==undefined)users[token]=seal(key,{...person,blocked});
   else users[token]=seal(key,{...person,admin:enabled,role});
   if((await db.set("profiles",JSON.stringify(users),{onlyIfMatch:stored.etag})).modified)return reply("ok");
  }
  return reply("Busy",503);
 }
 if(req.method!=="POST"||!client)return reply("Denied",403);
 const parts=(await req.text()).split("|");
 const id=parts[0],name=(parts[1]||"").trim().normalize();
 if(parts.length!==3||!/^[0-9a-f]{32}$/.test(id)||name.length<2||name.length>50||
    !/^[\p{L}\p{Nd}][\p{L}\p{M}\p{Nd} ._ʼʻ‘’'-]*$/u.test(name))return reply("Invalid",400);
 const key=await secret(db);
 const raw=Buffer.from(parts[2],"base64url");
 if(raw.length!==32||raw.toString("base64url")!==parts[2]||
    !timingSafeEqual(raw.subarray(16),inviteTag(key,raw.subarray(0,16))))return reply("Invalid token",403);
 const invite=inviteId(raw);
 const value=seal(key,{name,date:new Date().toISOString(),invite});
 for(let i=0;i<6;i++){
  const existing=await db.getWithMetadata("profiles",{type:"json"});
  const users=existing?.data||{};
  if(users[profileKey(id)])return reply("Deleted",410);
  if(users[id]){
   const saved=open(key,users[id]);
   if(saved.blocked)return reply("Blocked",423);
   return saved.name===name&&saved.invite===invite?reply("registered"):reply("conflict",409);
  }
  const slot="invite:"+invite;
  const invitation=users[slot]?open(key,users[slot]):null;
  const expires=invitation?.expires??raw.readUInt32BE()*1000;
  if(invitation?.deleted)return reply("Revoked",410);
  if(Date.now()>=expires)return reply("Expired",410);
  let uses=0;
  for(const profile of Object.values(users)){
   if(open(key,profile).invite===invite&&++uses>=5)return reply("Token limit reached",409);
  }
  users[id]=value;
  if(!invitation)users[slot]=seal(key,{token:parts[2],name:"",created:Date.now(),expires});
  const result=await db.set("profiles",JSON.stringify(users),existing?{onlyIfMatch:existing.etag}:{onlyIfNew:true});
  if(result.modified)return reply("registered");
 }
 return reply("Busy",503);
}
export async function migrationExport(db,registry,admin){
 if(!admin)return reply("Denied",403);
 const [savedProfiles,savedDirectory]=await Promise.all([
  registry.get("profiles",{type:"json"}),
  db.get("directory",{type:"json"})
 ]);
 const profileStore=savedProfiles||{},directory=savedDirectory||{live:{},queue:{},requests:{}};
 const profileKeyValue=await secret(registry),dataKey=await secret(db);
 const profiles=[],invites=[],revoked={};
 for(const [id,cipher] of Object.entries(profileStore)){
  if(/^[a-f0-9]{32}$/.test(id)){
   const person=open(profileKeyValue,cipher);
   profiles.push({id,...person,role:person.role||"normal",admin:person.admin===true,blocked:person.blocked===true});
  }
  else if(id.startsWith("invite:")){
   const invite=open(profileKeyValue,cipher);
   invites.push({...invite,id:id.slice(7)});
  }else if(/^[a-f0-9]{64}$/.test(id))revoked[id]=open(profileKeyValue,cipher).invite||"1";
 }
 const noticeClear=profileStore.notificationClear?open(profileKeyValue,profileStore.notificationClear):null;
 const rows=Object.values({...((directory&&directory.live)||{}),...((directory&&directory.queue)||{})}).map(row=>{
  const [id,rev]=row.split("|"),packet=readNew(dataKey,row);
  return packet?{id,rev,values:packet.values,kind:packet.kind,removed:packet.removed,events:packet.events||[]}:{legacy:row};
 });
 const requests=Object.values((directory&&directory.requests)||{}).map(item=>open(dataKey,item));
 return json({format:"tashkilotlar-vercel-v1",inviteKey:profileKeyValue.toString("base64"),
  profiles,invites,revoked,rows,requests,noticeClear});
}
const rowId=/^(b[0-9]{1,5}|n[a-f0-9]{32}|n[a-f0-9]{64})$/;
const revision=/^[a-f0-9]{32}$/;
function validFields(a){
 return Array.isArray(a)&&a.length>=5&&a.length<=302&&(a.length-2)%3===0&&
 a.every(x=>typeof x==="string"&&x.length<=3000&&!/[\u0000-\u0008\u000b\u000c\u000e-\u001f]/.test(x))&&a[1].trim().length>0;
}
const currentRow=(state,id)=>state.queue[id]||state.live[id];
const versionOf=(state,id)=>currentRow(state,id)?.split("|")[1]||"0";
const readNew=(key,row)=>row?.split("|")[2]?.startsWith("~")?open(key,row.split("|")[2].slice(1)):null;
function details(old,values,previousKind,kind){
 const parts=[];
 for(let i=0;i<Math.max(old.length,values.length);i++){
  const label=i<2?["STIR","Tashkilot"][i]:(1+Math.floor((i-2)/3))+" · "+["Ism","Telefon","Lavozim"][(i-2)%3];
  if((old[i]||"")!==(values[i]||""))parts.push(label+"   "+(old[i]||"—")+" → "+(values[i]||"—"));
 }
 if(previousKind!==kind)parts.push("Turi   "+(previousKind||"—")+" → "+(kind||"—"));
 return parts.join("\n");
}
function accept(state,key,p){
 const previous=readNew(key,currentRow(state,p.id));
 const events=previous?.events||[];
 events.push({rev:p.rev,who:p.who,at:new Date().toISOString(),title:(p.remove?"O‘chirildi":p.old.length?"Tahrir":"Yangi tashkilot")+" · "+p.values[1],detail:p.detail});
 const packet={values:p.values,kind:p.kind,removed:p.remove,events:events.slice(-20)};
 state.queue[p.id]=p.id+"|"+p.rev+"|~"+seal(key,packet);
 for(const [rev,entry] of Object.entries(state.requests)){
  if(open(key,entry).id===p.id)delete state.requests[rev];
 }
}
export async function actions(db,registry,req,root,client){
 const params=new URL(req.url).searchParams;
 const token=req.headers.get("x-profile")||"";
 let person;
 let clearNotices;
 if(client&&/^[a-f0-9]{32}$/.test(token)){
  const users=await registry.get("profiles",{type:"json"});
  if(users?.[profileKey(token)])return reply("Deleted",410);
  const record=users?.[token];
  if(record){
   const key=await secret(registry);
   person=publicProfile(key,token,record);
   if(users.notificationClear)clearNotices=open(key,users.notificationClear);
  }
  if(person?.blocked)return reply("Blocked",423);
 }
 const admin=root||person?.admin;
 if(!root&&!person)return reply("Profile required",403);
 if(params.has("me"))return person?json({...person,clearNotices}):reply("Denied",403);
 if(params.has("clearNotices")){
  if(!admin)return reply("Denied",403);
  if(req.method!=="POST")return reply("Method",405);
  const {release}=await req.json();
  if(typeof release!=="string"||!/^\d{1,4}\.\d{1,4}\.\d{1,4}$/.test(release))return reply("Invalid",400);
  const key=await secret(registry);
  for(let attempt=0;attempt<6;attempt++){
   const stored=await registry.getWithMetadata("profiles",{type:"json"});
   const users=stored?.data||{};
   if(!root){
    const actor=users[token]&&open(key,users[token]);
    if(!actor?.admin||actor.blocked)return reply("Denied",403);
   }
   const previous=users.notificationClear&&open(key,users.notificationClear);
   const marker={at:Math.max(Date.now(),previous?.at||0),release};
   if(previous&&previous.release.localeCompare(release,"en",{numeric:true})>0)marker.release=previous.release;
   users.notificationClear=seal(key,marker);
   if((await registry.set("profiles",JSON.stringify(users),stored?{onlyIfMatch:stored.etag}:{onlyIfNew:true})).modified)return json(marker);
  }
  return reply("Busy",503);
 }
 const reviewing=params.has("requests");
 if(reviewing&&!admin)return reply("Denied",403);
 const key=await secret(db);
 if(req.method==="GET"){
  const state=await db.get("directory",{type:"json"})||{live:{},queue:{}};
  if(reviewing)return json(Object.values(state.requests||{}).map(x=>open(key,x)).sort((a,b)=>b.date.localeCompare(a.date)));
  if(!person)return reply("Denied",403);
  const rows=Object.values({...state.live,...state.queue});
  return reply(rows.map(row=>{
   const [id,rev]=row.split("|");
   if(params.has("versions"))return id+"|"+rev;
   const packet=readNew(key,row);
   if(packet&&!admin)packet.events=[];
   return packet?id+"|"+rev+"|~"+Buffer.from(JSON.stringify(packet)).toString("base64"):row;
  }).join("\n"));
 }
 if(req.method!=="POST")return reply("Method",405);
 const body=await req.text();
 if(body.length>110000)return reply("Large",413);
 let input;try{input=JSON.parse(body);}catch{return reply("Update required",426);}
 if(!input||typeof input.rev!=="string"||!revision.test(input.rev))return reply("Invalid",400);
 if(!reviewing){
  if(!person||(!admin&&(person.role==="view"||input.remove===true)))return reply("Denied",403);
  if(typeof input.id!=="string"||!rowId.test(input.id)||typeof input.base!=="string"||
    (input.base!=="0"&&!revision.test(input.base))||typeof input.remove!=="boolean"||
    !validFields(input.values)||!Array.isArray(input.old)||(input.old.length&&!validFields(input.old))||
    typeof input.kind!=="string"||input.kind.length>200||typeof input.oldKind!=="string"||input.oldKind.length>200)return reply("Invalid",400);
 }
 for(let i=0;i<6;i++){
  const stored=await db.getWithMetadata("directory",{type:"json"});
  const state=stored?.data||{live:{},queue:{}};
  state.requests??={};
  let result="ok";
  if(reviewing){
   const item=state.requests[input.rev];
   if(!item)return reply("Already handled",409);
   const p=open(key,item);
   if(input.decision==="approve"){
    if(versionOf(state,p.id)!==p.base)return reply("Conflict",409);
    accept(state,key,p);
   }else if(input.decision==="reject")delete state.requests[input.rev];
   else return reply("Invalid",400);
  }else{
   const {id,base,rev,values,kind,remove}=input;
   const live=versionOf(state,id);
   if(live===rev)return reply("ok");
   if(live!==base)return reply("Conflict",409);
   const previous=readNew(key,currentRow(state,id));
   if(previous?.removed)return reply("Deleted",409);
   const old=previous?.values||input.old,oldKind=previous?.kind??input.oldKind;
   const p={id,base,rev,values,kind,remove,old,oldKind,who:person.name,owner:person.id,date:new Date().toISOString(),detail:remove?"Tashkilot o‘chirildi":details(old,values,oldKind,kind)};
   if(admin||person.role==="permanent")accept(state,key,p);
   else{
    for(const [rid,cipher] of Object.entries(state.requests)){
     const pending=open(key,cipher);
     if(pending.id===id&&pending.owner===person.id)delete state.requests[rid];
    }
    if(state.requests[rev])return reply("Conflict",409);
    state.requests[rev]=seal(key,p);result="pending";
   }
  }
  const text=JSON.stringify(state);
  if(text.length>3900000)return reply("Full",413);
  const saved=await db.set("directory",text,stored?{onlyIfMatch:stored.etag}:{onlyIfNew:true});
  if(saved.modified)return reply(result);
 }
 return reply("Busy",503);
}
