import { spawn } from 'node:child_process';
import { startPressure } from './pressure.mjs';
import { classifyOutcome, stopOriginal } from './verdict.mjs';
import { createWriteStream } from 'node:fs';
import { readFile, writeFile, mkdir } from 'node:fs/promises';
import { resolve, dirname } from 'node:path';
import { fileURLToPath } from 'node:url';
import { createHash } from 'node:crypto';
const here=dirname(fileURLToPath(import.meta.url));
const [productArg,payloadArg,outArg]=process.argv.slice(2);
if(!productArg||!payloadArg||!outArg) throw Error('product payload output required');
const product=resolve(productArg), payload=resolve(payloadArg), out=resolve(outArg);
const verifier=resolve(product,'samples/Lumyte.UI.Transitions.Browser.Sample/verify-browser.mjs');
const hash=b=>createHash('sha256').update(b).digest('hex');
if(hash(await readFile(verifier))!=='440113d73475d867072604d1f6cbf2cd1f6fe2c623758d239716639ab4636b02') throw Error('verifier SHA mismatch');
if(process.version!=='v24.21.0') throw Error('Node pin mismatch');
await mkdir(out,{recursive:true});
const env={...process.env,LUMYTE_REQUIRE_SOFTWARE_WEBGPU:'1',LUMYTE_BROWSER_FLIGHT_RECORDER:'1',LUMYTE_BROWSER_FLIGHT_RECORDER_SLOW_MS:'5000',LUMYTE_ALLOW_KNOWN_BROWSER_TIMEOUT:'1',LUMYTE_QUARANTINE_CONNECTED_PNG_TIMEOUT:'1'};
// No optional native perf sampler; no privileged collection or global timing overrides.
for(const key of ['LUMYTE_BROWSER_PERF','LUMYTE_BROWSER_CPU_THROTTLE']) delete env[key];
const statuses=[];
async function run(name,args,extra={}) {
 const cwd=resolve(out,name);await mkdir(cwd);const log=createWriteStream(resolve(cwd,'console.log'),{flags:'wx'});
 const started=new Date().toISOString(),monotonicStart_ns=process.hrtime.bigint().toString();
 const stopPressure=name==='decode'?async()=>{}:await startPressure(resolve(cwd,'cpu-pressure.jsonl'),name);
 const child=spawn(process.execPath,args,{cwd,env:{...env,...extra},stdio:['ignore','pipe','pipe']});
 child.stdout.pipe(log,{end:false});child.stderr.pipe(log,{end:false});
 let result;
 try { result=await new Promise(done=>{let error;child.on('error',e=>{error=String(e);});child.on('close',(code,signal)=>done({code,signal,error}));}); } finally { await stopPressure(); }
 await new Promise(done=>log.end(done));
 const text=await readFile(resolve(cwd,'console.log'),'utf8');
 const classification=classifyOutcome(result,text,name);
 const actualPass=classification.classification==='pass';
 const status={name,started,finished:new Date().toISOString(),monotonicStart_ns,monotonicEnd_ns:process.hrtime.bigint().toString(),...result,...classification};statuses.push(status);
 await writeFile(resolve(out,'statuses.json'),JSON.stringify({directNodeNotDotnetWrapper:true,originalOrder:['normal','sequential','same-content'],statuses},null,2));
 return actualPass;
}
let originalPassed=true;
for(const [name,flags] of [['normal',[]],['sequential',['--sequential']],['same-content',['--same-content']]]) {
 if(!await run(name,[verifier,payload,...flags])) originalPassed=false;
 // Match the original wrapper: exit-zero allowances continue later modes,
 // but remain inconclusive rather than being represented as actual passes.
 if(stopOriginal(statuses.at(-1))) break;
}
// Separate fresh-profile observation follows even an original failure. Frozen runner preserves original rejection.
const probeOutput=resolve(product,'artifacts/hosted-evidence-probe.json');
await mkdir(resolve(product,'artifacts'),{recursive:true});
const probePassed=await run('probe-sequential',[resolve(here,'v3/run.mjs'),payload,'--sequential'],{LUMYTE_PROBE_SOURCE_ROOT:product,LUMYTE_PROBE_OUTPUT:probeOutput});
let decoded=false;
try {
 await writeFile(resolve(out,'webgpu-probe-v3.json'),await readFile(probeOutput),{flag:'wx'});
 decoded=await run('decode',[resolve(here,'v3/decode.mjs'),probeOutput,resolve(out,'webgpu-probe-v3.decoded.json')]);
} catch(error) {await writeFile(resolve(out,'probe-export-error.txt'),String(error));}
await writeFile(resolve(out,'verdict.json'),JSON.stringify({originalPassed,probePassed,decoded,directNodeNotDotnetWrapper:true},null,2));
if(!originalPassed||!probePassed||!decoded) process.exitCode=1;
