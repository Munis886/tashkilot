import {getStore} from "@netlify/blobs";
import {createHash} from "node:crypto";
import {relay,profiles} from "../github.mjs";
const hash="deb309b3cc62dec8d600a451a306136e14dd0c07dcc3c329062167dfaed8fd9b";
const reply=(s,code=200)=>new Response(s,{status:code,headers:{"Cache-Control":"no-store","Content-Type":"text/plain"}});
export default async req=>{
 const params=new URL(req.url).searchParams;
 const auth=createHash("sha256").update(req.headers.get("authorization")||"").digest("hex");
 if(params.has("users"))return profiles(getStore({name:"registration-v1",consistency:"strong"}),req,auth==="968ecadafd91164e7388d2ac469a47252ad709c7647c79918aacee2397ccb91d",auth===hash);
 const db=getStore({name:"org-sync-v2",consistency:"strong"});
 if(params.has("relay"))return relay(db,req);
 if(auth!==hash)return reply("Denied",403);
 const key="directory";
 if(req.method==="GET"){
  const state=await db.get(key,{type:"json"})||{live:{},queue:{}};
  const rows=Object.entries(state.live).filter(([id])=>!state.queue[id]).map(([,row])=>row);
  return reply(params.has("versions")?rows.map(r=>r.split("|",2).join("|")).join("\n"):rows.join("\n"));
 }
 if(req.method!=="POST")return reply("Method",405);
 const body=await req.text();
 if(body.length>150000)return reply("Large",413);
 const [id,base,rev,box,...rest]=body.split("|");
 if(rest.length||!/^([bn][a-f0-9]{1,64})$/.test(id)||!/^([a-f0-9]{32}|0)$/.test(base)||!/^[a-f0-9]{32}$/.test(rev)||!box||!/^[A-Za-z0-9+/=]+$/.test(box))return reply("Invalid",400);
 for(let i=0;i<5;i++){
  const current=await db.getWithMetadata(key,{type:"json"});
  const state=current?.data||{live:{},queue:{}};
  const old=(state.queue[id]||state.live[id])?.split("|")[1]||"0";
  if(old===rev)return reply("ok");
  if(old!==base)return reply("conflict");
  state.queue[id]=[id,rev,box].join("|");
  const serialized=JSON.stringify(state);
  if(serialized.length>3900000)return reply("Full",413);
  const result=await db.set(key,serialized,current?{onlyIfMatch:current.etag}:{onlyIfNew:true});
  if(result.modified)return reply("ok");
 }
 return reply("Busy",503);
};


