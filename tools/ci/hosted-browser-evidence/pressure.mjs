import { readFile, readdir, appendFile } from 'node:fs/promises';
const paths=['/sys/fs/cgroup/cpu.stat','/sys/fs/cgroup/cpu.max','/sys/fs/cgroup/cpuset.cpus.effective','/proc/stat','/proc/pressure/cpu','/proc/loadavg'];
const read=async p=>{try{return(await readFile(p,'utf8')).slice(0,65536);}catch{return null;}};
export async function startPressure(file,mode){
 let busy=false,closed=false,count=0;
 async function sample(boundary){
  if(busy)return;busy=true;
  try{
   const values={};for(const p of paths)values[p]=await read(p);
   if(values['/proc/stat'])values['/proc/stat']=values['/proc/stat'].split(String.fromCharCode(10)).filter(l=>/^cpu[0-9]* /.test(l)).join(String.fromCharCode(10));
   const frequency={};try{for(const n of (await readdir('/sys/devices/system/cpu')).filter(n=>/^cpu[0-9]+$/.test(n)).slice(0,256))frequency[n]=await read('/sys/devices/system/cpu/'+n+'/cpufreq/scaling_cur_freq');}catch{}
   await appendFile(file,JSON.stringify({mode,boundary,utc:new Date().toISOString(),monotonic_ns:process.hrtime.bigint().toString(),values,frequency,missingIsUnknown:true})+String.fromCharCode(10));count++;
  }finally{busy=false;}
 }
 await sample('start');
 const timer=setInterval(()=>{if(!closed&&count<1802)sample('interval').catch(()=>{});},1000);
 return async()=>{closed=true;clearInterval(timer);while(busy)await new Promise(r=>setTimeout(r,5));await sample('end');};
}
