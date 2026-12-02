import test from 'node:test';
import assert from 'node:assert/strict';
import { readFile } from 'node:fs/promises';
import { createHash } from 'node:crypto';
const read=p=>readFile(new URL(p,import.meta.url),'utf8');
test('frozen V3 sources and exact fixture remain unchanged',async()=>{
 const pins={'v3/run.mjs':'49f398f0bceaed692355db30cf90a173bf19e09c631cb5a436584c76b064627a','v3/probe.mjs':'f874148e6f2f31f6562102afc17290f239861f02542660ce8254d2cd1c5c54ca','v3/decode.mjs':'9a120b22d3d11fa03fae09d72a4d41fe0cd7f7e3484c9efc834e310084ed293d','fixtures/original-producer-manifest.json':'8507488282c5228363a1b47207a6f57a4c6efbb8a54ec9ee52bb17fef9de4932'};
 for(const [p,sha]of Object.entries(pins))assert.equal(createHash('sha256').update(await read(p)).digest('hex'),sha);
});
test('workflow bounds two host allocations behind a branch-only read-only guard',async()=>{
 const w=await read('../../../.github/workflows/browser-hosted-evidence.yml');
 assert.ok(w.includes('branches: [diag/browser-service-cgroup-20261202]'));
 assert.ok(w.includes("github.ref == 'refs/heads/diag/browser-service-cgroup-20261202'"));
 assert.ok(w.includes('actions: read'));assert.ok(w.includes('contents: read'));
 assert.ok(w.includes('timeout-minutes: 30'));
 assert.ok(w.includes('slot: [1, 2]'));
 assert.ok(w.includes('fail-fast: false'));
 assert.ok(w.includes('max-parallel: 2'));
 assert.ok(w.includes('name: browser-hosted-evidence-host-${{ matrix.slot }}'));
 assert.ok(!/continue-on-error|workflow_dispatch|pull_request:|dotnet run|sudo|mise|GITHUB_RUN_ID:/.test(w));
 for(const l of w.split(String.fromCharCode(10)).filter(l=>l.includes('uses: ')))assert.match(l.trim(),/@[a-f0-9]{40}$/);
});
test('mode orchestration preserves stop-first group and separate probe verdict',async()=>{
 const r=await read('run-evidence.mjs');
 assert.ok(r.indexOf("['normal',[]]")<r.indexOf("['sequential',['--sequential']]"));
 assert.ok(r.includes('if(stopOriginal(statuses.at(-1))) break;'));
 assert.ok(r.includes("if(!originalPassed||!probePassed||!decoded) process.exitCode=1"));
 assert.ok(r.includes('classifyOutcome(result,text,name)'));
 assert.ok(r.includes('finally { await stopPressure(); }'));
 assert.ok(!r.includes('taskset'));
});
