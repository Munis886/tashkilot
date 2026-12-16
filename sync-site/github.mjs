import {createCipheriv,createDecipheriv,randomBytes} from "node:crypto";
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
  if((await db.set("directory",JSON.stringify({live,queue}),{onlyIfMatch:stored.etag})).modified)return reply("published");
 }
 return reply("Busy",503);
}
// Use a separate store so usernames never enter the GitHub queue.
export async function profiles(db,req,admin,client){
 if(req.method==="GET"){
  if(!admin)return reply("Denied",403);
  const data=await db.get("profiles",{type:"json"})||{};
  const key=await secret(db);
  const list=Object.values(data).map(v=>open(key,v)).sort((a,b)=>b.date.localeCompare(a.date));
  return Response.json(list,{headers:{"Cache-Control":"no-store"}});
 }
 if(req.method!=="POST"||!client)return reply("Denied",403);
 const parts=(await req.text()).split("|");
 const id=parts[0],name=(parts[1]||"").trim().normalize();
 if(parts.length!==2||!/^[0-9a-f]{32}$/.test(id)||name.length<2||name.length>50||
    !/^[\p{L}\p{Nd}][\p{L}\p{M}\p{Nd} ._ʼʻ‘’'-]*$/u.test(name))return reply("Invalid",400);
 const key=await secret(db);
 const value=seal(key,{name,date:new Date().toISOString()});
 for(let i=0;i<6;i++){
  const existing=await db.getWithMetadata("profiles",{type:"json"});
  const users=existing?.data||{};
  if(users[id])return open(key,users[id]).name===name?reply("registered"):reply("conflict",409);
  users[id]=value;
  const result=await db.set("profiles",JSON.stringify(users),existing?{onlyIfMatch:existing.etag}:{onlyIfNew:true});
  if(result.modified)return reply("registered");
 }
 return reply("Busy",503);
}
