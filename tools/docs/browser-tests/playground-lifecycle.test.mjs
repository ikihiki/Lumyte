import assert from 'node:assert/strict';
import test from 'node:test';
import { applyPreviewState } from '../Lumyte.Documentation.Site/Assets/playground-lifecycle.js';

function ui() { return {stage:{dataset:{}},start:{},canvas:{},live:{},label:{},status:{}}; }
test('a launch poster is identified as a still image and replaced by the live surface', () => {
    const view=ui();
    applyPreviewState(view,'idle');
    assert.match(view.label.textContent,/静止画/u);
    assert.equal(view.canvas.hidden,true);
    applyPreviewState(view,'starting');
    applyPreviewState(view,'running');
    assert.equal(view.start.hidden,true);
    assert.equal(view.canvas.hidden,false);
    assert.equal(view.live.hidden,false);
    assert.equal(view.stage.dataset.previewState,'running');
});
test('an interaction error is not reported as another startup failure and preserves the reason', () => {
    const view=ui();
    applyPreviewState(view,'running');
    applyPreviewState(view,'failed-operation',new Error('device lost'));
    assert.match(view.status.textContent,/操作中/u);
    assert.match(view.status.textContent,/device lost/u);
    assert.doesNotMatch(view.status.textContent,/起動できません/u);
    assert.equal(view.start.hidden,false);
    assert.equal(view.canvas.hidden,true);
});
test('unavailable WebGPU leaves a labelled still image, not an apparent live control', () => {
    const view=ui();
    applyPreviewState(view,'unsupported');
    assert.equal(view.start.disabled,true);
    assert.match(view.label.textContent,/静止画/u);
    assert.match(view.status.textContent,/コードのみ編集/u);
});
test('startup error details are bounded and a retry returns to a live surface', () => {
    const view=ui();
    applyPreviewState(view,'failed-startup',new Error('x'.repeat(1000)));
    assert.ok(view.status.textContent.length<400);
    applyPreviewState(view,'starting');
    applyPreviewState(view,'running');
    assert.equal(view.status.textContent,'');
    assert.equal(view.start.hidden,true);
});
