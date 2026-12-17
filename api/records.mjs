import {get,head,put,BlobPreconditionFailedError} from '@vercel/blob';
function getStore({name}){
 const path=key=>name+'/'+key;
 async function read(key,opts){
  const item=await get(path(key),{access:'private',useCache:false});
  if(!item){
   if(key==='seal'||key==='directory'||key==='profiles')throw Error('Missing store');
   return null;
  }
  const text=await new Response(item.stream).text();
  return {data:opts?.type==='json'?JSON.parse(text):text,etag:item.blob.etag};
 }
 return {
  async getWithMetadata(key,opts){
   // Use the storage API's write validator, not the HTTP stream ETag.
   // Read it first so a concurrent change invalidates the conditional put.
   const meta=await head(path(key));
   if(!meta.etag)throw Error('Missing write validator');
   const item=await read(key,opts);
   return {...item,etag:meta.etag};
  },
  async get(key,opts){return (await read(key,opts))?.data??null},
  async set(key,value,opts={}){
   try{
    await put(path(key),value,{access:'private',addRandomSuffix:false,
     allowOverwrite:!opts.onlyIfNew,ifMatch:opts.onlyIfMatch});
    return {modified:true};
   }catch(e){
    if(e instanceof BlobPreconditionFailedError)return {modified:false};
    throw e;
   }
  }
 };
}
import {createHash} from "node:crypto";
import {relay,profiles,actions} from "../sync-site/github.mjs";
const hash="deb309b3cc62dec8d600a451a306136e14dd0c07dcc3c329062167dfaed8fd9b";
const reply=(s,code=200)=>new Response(s,{status:code,headers:{"Cache-Control":"no-store","Content-Type":"text/plain"}});
const handle=async req=>{
 const params=new URL(req.url).searchParams;
 const auth=createHash("sha256").update(req.headers.get("authorization")||"").digest("hex");
 const registry=getStore({name:"registration-v1",consistency:"strong"});
 const root=auth==="968ecadafd91164e7388d2ac469a47252ad709c7647c79918aacee2397ccb91d";
 if(params.has("users"))return profiles(registry,req,root,auth===hash);
 const db=getStore({name:"org-sync-v3",consistency:"strong"});
 if(params.has("relay"))return relay(db,req);
 if(!root&&auth!==hash)return reply("Denied",403);
 return actions(db,registry,req,root,auth===hash);
};

export default async function records(req,res){
 try{
  const chunks=[];
  for await(const chunk of req)chunks.push(Buffer.from(chunk));
  const response=await handle(new Request(new URL(req.url,'https://tashkilot.vercel.app'),{
   method:req.method,headers:req.headers,body:chunks.length?Buffer.concat(chunks):undefined
  }));
  res.statusCode=response.status;
  for(const [name,value] of response.headers)res.setHeader(name,value);
  res.end(await response.text());
 }catch(e){
  console.error('Records operation failed',e.name);
  res.statusCode=503;res.end('Unavailable');
 }
}
