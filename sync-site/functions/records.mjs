import {getStore} from "@netlify/blobs";
import {createHash} from "node:crypto";
import {relay,profiles,actions} from "../github.mjs";
const hash="deb309b3cc62dec8d600a451a306136e14dd0c07dcc3c329062167dfaed8fd9b";
const reply=(s,code=200)=>new Response(s,{status:code,headers:{"Cache-Control":"no-store","Content-Type":"text/plain"}});
export default async req=>{
 const params=new URL(req.url).searchParams;
 const auth=createHash("sha256").update(req.headers.get("authorization")||"").digest("hex");
 const registry=getStore({name:"registration-v1",consistency:"strong"});
 const root=auth==="968ecadafd91164e7388d2ac469a47252ad709c7647c79918aacee2397ccb91d";
 if(params.has("users"))return profiles(registry,req,root,auth===hash);
 const db=getStore({name:"org-sync-v3",consistency:"strong"});
 // Older deployment URLs must not be able to write to the moderated directory.
 if(!(await db.get("initialized"))){
  const old=getStore({name:"org-sync-v2",consistency:"strong"});
  const previous=await old.get("directory",{type:"json"});
  await db.set("directory",JSON.stringify({live:previous?.live||{},queue:previous?.queue||{},requests:{}}),{onlyIfNew:true});
  await db.set("initialized","1");
 }
 if(params.has("relay"))return relay(db,req);
 if(!root&&auth!==hash)return reply("Denied",403);
 return actions(db,registry,req,root,auth===hash);
};
