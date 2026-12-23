import {relay,seal,open,migrationExport} from './github.mjs';
import assert from 'node:assert/strict';
import {randomBytes} from 'node:crypto';
let data={directory:{live:{},queue:{b1:'encrypted record'}}};
const db={get:async k=>structuredClone(data[k]),getWithMetadata:async k=>({data:structuredClone(data[k]),etag:'1'}),set:async(k,v)=>{
 data[k]=k==='directory'?JSON.parse(v):v;return {modified:true};
}};
const url='https://example.org';
const get=()=>relay(db,new Request(url));
const post=body=>relay(db,new Request(url,{method:'POST',body:'a'.repeat(40)}),async()=>new Response(body));
const batch=await (await get()).text();
assert(!batch.includes('encrypted record'));
assert.equal((await post('broken')).status,400);
assert(!data.directory.live.b1);
data.directory.queue.b2='another';
assert.equal(await (await post(batch)).text(),'published');
assert.equal(data.directory.live.b1,'encrypted record');
assert.equal(data.directory.queue.b2,'another');
assert.equal(await (await post(batch)).text(),'idle');
assert.throws(()=>open(randomBytes(32),batch));
console.log("Encrypted transfer and concurrent save passed");
import {profiles} from "./github.mjs";
let registryVersion=0;
const userDB={get:async k=>k==="profiles"?JSON.parse(data[k]):data[k],getWithMetadata:async k=>data[k]?{data:JSON.parse(data[k]),etag:String(registryVersion)}:null,
 set:async(k,v,opts)=>{
  if(opts.onlyIfNew&&data[k]||opts.onlyIfMatch&&opts.onlyIfMatch!==String(registryVersion))return {modified:false};
  data[k]=v;registryVersion++;return {modified:true};
 }};
const issue=(store,hours,admin=true)=>profiles(store,new Request(url+"?invite=1",{method:"POST",body:String(hours)}),admin,!admin);
assert.equal((await issue(userDB,1,false)).status,403);
assert.equal((await issue(userDB,2)).status,400);
const one=await (await issue(userDB,1)).json(),three=await (await issue(userDB,3)).json();
const signup=(name,client=true,code=one.token,id="a")=>profiles(userDB,new Request(url,{method:"POST",body:id.repeat(32)+"|"+name+"|"+code}),false,client);
assert.equal((await signup("Test",true,"")).status,403);
assert.equal((await signup("Test",true,"x".repeat(43))).status,403);
assert.equal((await profiles(userDB,new Request(url,{method:"POST",body:"d".repeat(32)+"|Test"}),false,true)).status,400);
const clock=Date.now;
assert(Math.abs(one.expires-clock()-3600000)<3000&&Math.abs(three.expires-clock()-10800000)<3000);
try{
 Date.now=()=>one.expires;
 assert.equal((await signup("Test")).status,410);
 Date.now=()=>three.expires;
 assert.equal((await signup("Test",true,three.token)).status,410);
}finally{Date.now=clock;}
assert.equal((await signup("Test",false)).status,403);
assert.equal((await signup(" ")).status,400);
assert.equal((await signup("<script>")).status,400);
for(let i=0;i<2;i++)assert.equal(await (await signup("O‘ktam")).text(),"registered");
assert(!data.profiles.includes("O‘ktam"));
assert(!data.profiles.includes(one.token));
assert.equal((await profiles(db,new Request(url),false,true)).status,403);
const names=await (await profiles(userDB,new Request(url),true,false)).json();
assert.deepEqual(names.map(u=>u.name),["O‘ktam"]);
const concurrent=await Promise.all(["b","c","d","e","f"].map(id=>signup("User "+id,true,one.token,id)));
assert.deepEqual(concurrent.map(r=>r.status).sort(),[200,200,200,200,409]);
assert.equal(await (await signup("O‘ktam")).text(),"registered");
const removeUser=new Request(url,{method:"DELETE",body:JSON.stringify({id:names[0].id})});
assert.equal((await profiles(userDB,removeUser,true,false)).status,200);
assert.equal((await signup("Sixth",true,one.token,"0")).status,409);
assert.equal((await signup("Sixth",true,three.token,"0")).status,200);
console.log("Five-profile token limit, concurrent signup, retries and deletion passed");
const manageToken=(method,body,admin=true)=>profiles(userDB,new Request(url+"?invite=1",{method,body:body?JSON.stringify(body):undefined}),admin,!admin);
const listTokens=async()=> (await manageToken("GET")).json();
assert.equal((await manageToken("GET",null,false)).status,403);
assert.equal((await manageToken("DELETE",{id:one.id},false)).status,403);
assert.equal((await listTokens()).find(i=>i.token===one.token).used,5);
assert.equal(names[0].inviteId,one.id);
assert.equal((await manageToken("PATCH",{id:three.id,name:"Guruh"})).status,200);
try{
 Date.now=()=>three.expires+500;
 assert.equal((await signup("Next",true,three.token,"1")).status,410);
 assert.equal((await manageToken("PATCH",{id:three.id,hours:3})).status,200);
 const renewed=(await listTokens()).find(i=>i.id===three.id);
 assert.equal(renewed.name,"Guruh");
 assert.equal(renewed.expires,Date.now()+10800000);
 assert.equal((await signup("Next",true,three.token,"1")).status,200);
 assert.equal((await manageToken("DELETE",{id:three.id})).status,200);
 assert.equal((await signup("Another",true,three.token,"2")).status,410);
 assert(!(await listTokens()).some(i=>i.id===three.id));
}finally{Date.now=clock;}
console.log("Saved tokens, user attribution, rename, expiry extension and deletion passed");
console.log("Registration, encryption, duplicate and access checks passed");
import {actions} from './github.mjs';
function storeMock(){
 const m=new Map();
 return {get:async k=>structuredClone(m.get(k)),getWithMetadata:async k=>m.has(k)?{data:structuredClone(m.get(k)),etag:"tag"}:null,
 set:async(k,v)=>{m.set(k,['profiles','directory'].includes(k)?JSON.parse(v):v);return {modified:true}}};
}
const orgs=storeMock(),reg=storeMock();
const user="b".repeat(32),boss="c".repeat(32),record="d".repeat(32);
const req=(path,id,body,method)=>new Request(url+'?'+path,{method:method||(body?'POST':'GET'),headers:{"x-profile":id},body:body?JSON.stringify(body):undefined});
for(const token of [user,boss]){
 const invitation=await (await issue(reg,3)).json();
 assert.equal((await profiles(reg,new Request(url,{method:'POST',body:token+"|User "+token[0]+"|"+invitation.token}),false,true)).status,200);
}
try{
 Date.now=()=>clock()+86400000;
 assert.equal((await actions(orgs,reg,req('me',user),false,true)).status,200);
}finally{Date.now=clock;}
const directory=await (await profiles(reg,req("users",""),true,false)).json();
const update=(id,role,admin,root=true)=>profiles(reg,req('users','',{id,role,admin},'PATCH'),root,!root);
const uid=directory.find(p=>p.name==="User b").id,aid=directory.find(p=>p.name==="User c").id;
assert.notEqual(uid,user);
assert.equal((await update(uid,'permanent',true,false)).status,403);
assert.equal((await update(aid,'normal',true)).status,200);
const call=(path,id,body)=>actions(orgs,reg,req(path,id,body),false,true);
const item={id:'b42',rev:record,base:'0',old:['1','Old','','',''],oldKind:'',values:['1','New','Name','123',''],kind:'MTT',remove:false};
assert.equal((await call('submit','',item)).status,403);
assert.equal((await call('submit',user,{...item,remove:true})).status,403);
assert.equal(await (await call('submit',user,item)).text(),'pending');
assert.equal((await call('requests',user)).status,403);
assert.equal(await (await call('versions',user)).text(),'');
assert.deepEqual(Object.keys((await orgs.get('directory')).queue),[]);
assert.equal((await (await call('requests',boss)).json())[0].who,'User b');
const decide=decision=>call('requests',boss,{decision,rev:record});
assert.equal((await decide('reject')).status,200);
assert.equal((await decide('approve')).status,409);
await call('submit',user,item);
assert.equal((await decide('approve')).status,200);
assert.equal((await decide('approve')).status,409);
assert.equal(await (await call('versions',user)).text(),'b42|'+record);
async function packetFor(profile){
 const row=await (await call('data',profile)).text();
 return JSON.parse(Buffer.from(row.split('|~')[1],'base64').toString());
}
assert.deepEqual((await packetFor(user)).events,[]);
const event=(await packetFor(boss)).events[0];
assert.equal(event.who,'User b');
assert.match(event.detail,/123/);
assert.deepEqual(await (await call('requests',boss)).json(),[]);
async function syncData(){
 const sealed=await (await relay(orgs,new Request(url))).text();
 assert(!sealed.includes("Name"));
 assert.equal(await (await relay(orgs,new Request(url,{method:'POST',body:'d'.repeat(40)}),async()=>new Response(sealed))).text(),'published');
 const str=await (await call('data',user)).text();
 return JSON.parse(Buffer.from(str.split("|~")[1],"base64").toString());
}
assert.equal((await syncData()).values[1],'New');
const change={...item,base:record,rev:'e'.repeat(32),values:['1','New','Name','456','']};
await update(uid,'view',false);
assert.equal((await call('submit',user,change)).status,403);
await update(uid,'permanent',false);
assert.equal((await call('submit',user,{...change,remove:true})).status,403);
assert.equal(await (await call('submit',user,change)).text(),'ok');
assert.equal((await syncData()).values[3],'456');
assert.equal(await (await call('submit',boss,{...change,base:change.rev,rev:"f".repeat(32),remove:true})).text(),'ok');
assert.equal((await syncData()).removed,true);
assert.equal((await call('clearNotices',user,{release:'1.7.3'})).status,403);
const cleared=await (await call('clearNotices',boss,{release:'1.7.3'})).json();
assert(cleared.at>0);
assert.deepEqual((await (await call('me',user)).json()).clearNotices,cleared);
assert.deepEqual((await (await call('me',boss)).json()).clearNotices,cleared);
assert.equal((await call('versions',boss)).status,200);
await update(aid,'normal',false);
assert.equal((await call('requests',boss)).status,403);
assert.equal((await call('clearNotices',boss,{release:'1.7.3'})).status,403);
console.log("Role changes, request review and private notices, synchronization, deletion and revocation passed");
const manage=(body,method='PATCH',root=true)=>profiles(reg,req('users','',body,method),root,!root);
const accounts=async()=> (await profiles(reg,req('users',''),true,false)).json();
assert.equal((await manage({id:uid,blocked:true},'PATCH',false)).status,403);
assert.equal((await manage({id:uid},'DELETE',false)).status,403);
assert.equal((await manage({id:uid,blocked:true})).status,200);
assert.equal((await accounts()).find(p=>p.id===uid).blocked,true);
for(const path of ['me','versions','requests','submit']){
 assert.equal((await call(path,user,path==='submit'?change:undefined)).status,423);
}
assert.equal((await manage({id:uid,blocked:false})).status,200);
assert.equal((await (await call('me',user)).json()).role,'permanent');
assert.equal((await manage({id:uid},'DELETE')).status,200);
assert.deepEqual((await accounts()).map(p=>p.id),[aid]);
assert.equal((await call('me',user)).status,410);
assert.equal((await call('submit',user,change)).status,410);
assert.equal((await call('me',boss)).status,200);
console.log('Block, unblock, deletion and administrator-only access passed');
const migrationProfileKey=randomBytes(32),migrationDataKey=randomBytes(32);
const migratedProfile="1".repeat(32),migrationInvite="2".repeat(64),migrationRev="3".repeat(32);
const migrationProfileStore={
 [migratedProfile]:seal(migrationProfileKey,{name:"Migrated user",date:"2025-01-01T00:00:00.000Z",invite:migrationInvite}),
 ["invite:"+migrationInvite]:seal(migrationProfileKey,{token:randomBytes(32).toString("base64url"),name:"",created:1,expires:2}),
 ["4".repeat(64)]:seal(migrationProfileKey,{invite:migrationInvite})
};
const migrationRow="b7|"+migrationRev+"|~"+seal(migrationDataKey,{
 values:["123","Migrated organization","User","555","Role"],kind:"Maktab",removed:false,events:[]
});
const migrationRequest={id:"b7",base:migrationRev,rev:"5".repeat(32),values:["123","Requested organization","User","555","Role"],
 old:["123","Migrated organization","User","555","Role"],kind:"Maktab",oldKind:"Maktab",
 remove:false,who:"Migrated user",owner:migratedProfile,date:"2025-01-02T00:00:00.000Z",detail:"Requested change"};
const migrationRegistry={get:async key=>key==="seal"?migrationProfileKey.toString("base64"):key==="profiles"?structuredClone(migrationProfileStore):null};
const migrationDb={get:async key=>key==="seal"?migrationDataKey.toString("base64"):key==="directory"?{
 live:{b7:migrationRow},queue:{},requests:{[migrationRequest.rev]:seal(migrationDataKey,migrationRequest)}
}:null};
assert.equal((await migrationExport(migrationDb,migrationRegistry,false)).status,403);
const migrated=await (await migrationExport(migrationDb,migrationRegistry,true)).json();
assert.equal(migrated.format,"tashkilotlar-vercel-v1");
assert.equal(migrated.inviteKey,migrationProfileKey.toString("base64"));
assert.equal(migrated.profiles[0].id,migratedProfile);
assert.equal(migrated.invites[0].id,migrationInvite);
assert(migrated.revoked["4".repeat(64)]);
assert.equal(migrated.rows[0].id,"b7");
assert.equal(migrated.rows[0].values[1],"Migrated organization");
assert.equal(migrated.requests[0].owner,migratedProfile);
console.log("Admin-only migration export passed");
