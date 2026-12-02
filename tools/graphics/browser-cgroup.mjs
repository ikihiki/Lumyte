import { open } from 'node:fs/promises';
import { posix } from 'node:path';
export const CGROUP_FIELDS=['cpu.max','cpu.stat','cpu.weight','cpuset.cpus.effective','memory.max','cpu.pressure','memory.pressure','io.pressure'];
export const FIELD_BYTES=16384, PROC_BYTES=262144, MAX_DEPTH=32;
const rootPath='/sys/fs/cgroup';
// Refuse truncated data rather than interpreting a prefix as complete metadata.
export async function boundedText(path,cap=FIELD_BYTES){
 let handle;
 try {handle=await open(path,'r');const buffer=Buffer.alloc(cap+1);let size=0;
  while(size<buffer.length){const {bytesRead}=await handle.read(buffer,size,buffer.length-size,null);if(!bytesRead)break;size+=bytesRead;}
  return size>cap?{status:'unknown',value:null,reason:'byte-cap'}:{status:'known',value:buffer.subarray(0,size).toString('utf8'),reason:null};
 }catch(error){return {status:'unknown',value:null,reason:['ENOENT','EACCES','EPERM'].includes(error.code)?error.code:'read-error'};}
 finally{if(handle)await handle.close();}
}
function decode(s){
 let result='';
 for(let i=0;i<s.length;i++){
  if(s.charCodeAt(i)!==92){result+=s[i];continue;}
  const oct=s.slice(i+1,i+4);if(!['040','011','012','134'].includes(oct))throw Error('malformed-mount-escape');
  result+=String.fromCharCode(parseInt(oct,8));i+=3;
 }
 return result;
}
function safeAbsolute(s){
 return typeof s==='string'&&s.length<=4096&&s.startsWith('/')&&!Array.from(s).some(c=>c.charCodeAt(0)===0)&&
  (s==='/'||(!s.endsWith('/')&&s.split('/').slice(1).every(p=>p!=='.'&&p!=='..'&&p!=='')));
}
const inside=(p,root)=>p===root||p.startsWith(root==='/'?'/':root+'/');
export function resolveCgroupV2(membership,mountinfo){
 const base={status:'unknown',reason:null,scope:'collector-node-process-only',gpuProcessMembership:'unknown',membership:null,mountRoot:null,mountPoint:null,leaf:null,ancestors:[],mapping:null};
 const unknown=reason=>({...base,reason});
 if(typeof membership!=='string'||typeof mountinfo!=='string')return unknown('proc-metadata-unavailable');
 if(Buffer.byteLength(membership)>PROC_BYTES||Buffer.byteLength(mountinfo)>PROC_BYTES)return unknown('proc-byte-cap');
 const lines=membership.replace(/\n$/,'').split(String.fromCharCode(10));
 if(lines.length>1024)return unknown('membership-line-cap');
 const unified=lines.filter(l=>l.startsWith('0::'));
 if(unified.length!==1)return unknown(unified.length?'ambiguous-membership':'unsupported-or-v1');
 const member=unified[0].slice(3);base.membership=member;
 if(!safeAbsolute(member)||Array.from(member).some(c=>c.charCodeAt(0)<32||c.charCodeAt(0)===92))return unknown('unsafe-membership');
 const mounts=[];const rows=mountinfo.trimEnd().split(String.fromCharCode(10));
 if(rows.length>4096)return unknown('mount-line-cap');
 try{for(const row of rows){const split=row.split(' - ');if(split.length!==2)throw Error('malformed-mountinfo');
  const post=split[1].split(' ');if(post[0]!=='cgroup2')continue;
  const pre=split[0].split(' ');if(pre.length<6)throw Error('malformed-cgroup-mount');
  const root=decode(pre[3]),point=decode(pre[4]);
  if(!safeAbsolute(root)||!safeAbsolute(point))throw Error('unsafe-mount-path');
  if(inside(member,root))mounts.push({root,point,relative:member===root?'':member.slice(root==='/'?1:root.length+1),mapping:'hierarchy-root-relative'});
  // cgroup namespace root is explicitly /. Non-root mismatches are ambiguous: fail closed.
  else if(member==='/')mounts.push({root,point,relative:'',mapping:'namespace-root-membership'});
 }}catch(error){return unknown(error.message);}
 if(mounts.length!==1)return unknown(mounts.length?'ambiguous-cgroup2-mount':'unmappable-cgroup2-membership');
 const m=mounts[0],leaf=posix.join(m.point,m.relative);
 Object.assign(base,{mountRoot:m.root,mountPoint:m.point,leaf,mapping:m.mapping});
 if(!inside(leaf,m.point))return unknown('leaf-outside-mount');
 const ancestors=[];for(let p=leaf;;p=posix.dirname(p)){
  if(ancestors.length>=MAX_DEPTH)return unknown('ancestor-depth-cap');
  if(!inside(p,m.point))return unknown('ancestor-outside-mount');
  ancestors.push(p);if(p===m.point)break;
 }
 return {...base,status:'resolved',reason:null,ancestors};
}
async function fields(path,read){
 const values={};for(const field of CGROUP_FIELDS)values[field]=await read(posix.join(path,field),FIELD_BYTES);
 return {path,fields:values};
}
export async function collectCgroup({read=boundedText,pid='self'}={}){
 if(pid!=='self'&&(!Number.isSafeInteger(pid)||pid<=0))throw Error('invalid-owned-pid');
 const membership=await read('/proc/'+pid+'/cgroup',PROC_BYTES),mountinfo=await read('/proc/'+pid+'/mountinfo',PROC_BYTES);
 const resolution=resolveCgroupV2(membership.status==='known'?membership.value:null,mountinfo.status==='known'?mountinfo.value:null);
 resolution.scope=pid==='self'?'collector-node-process-only':'verified-owned-process';
 resolution.observedPid=pid;
 const root=await fields(rootPath,read);root.scope='literal-/sys/fs/cgroup-root-not-inferred-service';
 const hierarchy=[];
 if(resolution.status==='resolved')for(const path of resolution.ancestors)hierarchy.push(await fields(path,read));
 return {resolution,procMetadata:{membership,mountinfoStatus:mountinfo.status,mountinfoReason:mountinfo.reason},root,hierarchy,
  effectiveCpuCapacity:'unknown-not-derived',missingIsUnknown:true};
}
