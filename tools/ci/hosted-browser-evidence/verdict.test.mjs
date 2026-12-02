import test from 'node:test';
import assert from 'node:assert/strict';
import {classifyOutcome,stopOriginal} from './verdict.mjs';
test('normal pass remains pass and continues original group',()=>{const r={code:0,signal:null};assert.equal(classifyOutcome(r,'UI transitions WebGPU passed:','sequential').classification,'pass');assert.equal(stopOriginal(r),false);});
test('exit-zero known timeout is inconclusive but later original modes still run',()=>{const r={code:0,signal:null};assert.equal(classifyOutcome(r,'ignored known timeout','sequential').classification,'inconclusive-allowance');assert.equal(stopOriginal(r),false);});
test('nonzero signal and launch errors stop original group and cannot become passes',()=>{for(const r of [{code:1},{code:null,signal:'SIGTERM'},{code:0,error:'spawn failed'}]){assert.equal(stopOriginal(r),true);assert.equal(classifyOutcome(r,'UI transitions WebGPU passed:','sequential').classification,'failure');}});
