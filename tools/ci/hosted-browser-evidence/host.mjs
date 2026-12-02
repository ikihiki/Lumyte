import { readFile, writeFile, realpath, readdir, stat } from 'node:fs/promises';
import { cpus, totalmem, freemem, release, arch, availableParallelism } from 'node:os';
import { dirname, resolve } from 'node:path';
import { execFileSync } from 'node:child_process';
import { createHash } from 'node:crypto';
import { collectCgroup } from './cgroup.mjs';
const out=process.argv[2];if(!out||!process.env.CHROME)throw Error('output and CHROME required');
const read=async p=>{try{return(await readFile(p,'utf8')).slice(0,16384);}catch{return null;}};
const cpuText=await read('/proc/cpuinfo');const cpu={};
for(const k of ['vendor_id','model name','cpu family','model','stepping','microcode','flags','cache size','cpu MHz'])cpu[k]=cpuText?.split(String.fromCharCode(10)).find(l=>l.split(':')[0].trim()===k)?.split(':').slice(1).join(':').trim()??null;
const status=await read('/proc/self/status');
const cgroup=await collectCgroup();
const limits={};for(const field of ['cpu.max','cpuset.cpus.effective','memory.max'])limits['/sys/fs/cgroup/'+field]=cgroup.root.fields[field].value;
limits['/proc/self/cgroup']=cgroup.procMetadata.membership.value;
const chrome=await realpath(process.env.CHROME), bundled=[];
for(const n of (await readdir(dirname(chrome))).sort())if(n=== 'chrome'||/swiftshader|vulkan|libEGL|libGLES/.test(n)) {
 const p=resolve(dirname(chrome),n),s=await stat(p);if(!s.isFile())continue;
 bundled.push({name:n,bytes:s.size,sha256:createHash('sha256').update(await readFile(p)).digest('hex')});
}
for(const required of ['libvk_swiftshader.so','vk_swiftshader_icd.json','libvulkan.so.1'])if(!bundled.some(v=>v.name===required))throw Error('missing bundled '+required);
const runner={};for(const key of ['ImageOS','ImageVersion','RUNNER_OS','RUNNER_ARCH','RUNNER_ENVIRONMENT','RUNNER_REGION'])runner[key]=process.env[key]??null;
const report={diagnosticHostSlot:process.env.LUMYTE_DIAGNOSTIC_HOST_SLOT??null,cgroup,limitsScope:'literal-root-only-not-service',cpu,logicalCpuCount:cpus().length,availableParallelism:availableParallelism(),allowedCpu:status?.split(String.fromCharCode(10)).filter(l=>/^(Cpus_allowed_list|Mems_allowed_list):/.test(l)),limits,memory:{total:totalmem(),free:freemem()},kernel:release(),arch:arch(),runner,node:process.version,chromeVersion:execFileSync(chrome,['--version'],{encoding:'utf8'}).trim(),chrome,bundled,regionUnavailable:!runner.RUNNER_REGION,actualAdapterEvidence:'unchanged verifier software audit in mode logs; bundled file hashes are not proof of runtime selection'};
if(!report.chromeVersion.includes('156.0.8078.47'))throw Error('Chrome pin mismatch');
await writeFile(out,JSON.stringify(report,null,2),{flag:'wx'});
