import assert from 'node:assert/strict';
import test from 'node:test';
import { bindPreviewInput } from '../Lumyte.Documentation.Site/Assets/playground-input.js';

globalThis.window = new EventTarget();
class Canvas extends EventTarget {
    style = {};
    captures = new Set();
    getBoundingClientRect() { return {left:0,top:0,width:320,height:180}; }
    focus() { }
    setPointerCapture(id) { this.captures.add(id); }
    hasPointerCapture(id) { return this.captures.has(id); }
}
const pointer = (id,x = 100,y = 90) => ({pointerId:id,pointerType:'touch',button:0,clientX:x,clientY:y});
function wheel(canvas) {
    const event = new Event('wheel',{cancelable:true});
    Object.assign(event,{clientX:160,clientY:90,deltaMode:1,deltaX:0,deltaY:2});
    canvas.dispatchEvent(event);
    return event;
}
test('lifting one contact does not cancel the other; focus loss cancels the gesture', () => {
    const canvas = new Canvas(), inputs = [];
    const input = bindPreviewInput(canvas,{navigation:'true','navigation.panAxes':'Both','navigation.zoomAxes':'Both'},v => inputs.push(v),() => {});
    input.update({_acceptsInput:'true'});
    canvas.onpointerdown(pointer(11));
    canvas.onpointerdown(pointer(22,200));
    canvas.onpointerup(pointer(22,200));
    canvas.onlostpointercapture(pointer(22,200));
    canvas.onpointermove(pointer(11,120));
    assert.deepEqual(inputs.map(i => [i.id,i.phase]),[[11,'Down'],[22,'Down'],[22,'Up'],[11,'Move']]);
    assert.equal(inputs[0].device,'Touch');
    input.cancel();
    canvas.onlostpointercapture(pointer(11));
    assert.equal(inputs.at(-1).kind,'blur');
    input.dispose();
});
test('wheel delivery is generic but page scrolling is prevented only for enabled chart zoom', () => {
    const canvas = new Canvas(), inputs = [];
    const values = {navigation:null,'navigation.panAxes':'None','navigation.zoomAxes':'None'};
    const input = bindPreviewInput(canvas,values,v => inputs.push(v),() => {});
    input.update({_acceptsInput:'true'});
    assert.equal(canvas.style.touchAction,'none');
    assert.equal(wheel(canvas).defaultPrevented,false);
    values.navigation = 'true'; values['navigation.zoomAxes'] = 'X';
    input.update({_acceptsInput:'true'});
    assert.equal(canvas.style.touchAction,'none');
    assert.equal(wheel(canvas).defaultPrevented,true);
    assert.deepEqual(inputs.at(-1),{kind:'wheel',x:160,y:90,dx:0,dy:32});
    input.dispose();
});
test('legacy drawing clicks remain available without raw UI input', () => {
    const canvas = new Canvas(), inputs = [], clicks = [];
    const input = bindPreviewInput(canvas,{step:'0.01',value:'0.5'},v => inputs.push(v),v => clicks.push(v));
    input.update({_acceptsInput:'false'});
    canvas.onpointerdown(pointer(11));
    canvas.onpointermove(pointer(11,120));
    assert.equal(clicks.length,2);
    assert.equal(inputs.length,0);
    input.dispose();
});

test('zero-sized or coordinate-less pointer moves never serialize null numeric input', () => {
    const canvas=new Canvas(), inputs=[];
    const input=bindPreviewInput(canvas,{},v=>inputs.push(v),()=>{});
    input.update({_acceptsInput:'true'});
    canvas.getBoundingClientRect=()=>({left:0,top:0,width:0,height:0});
    canvas.onpointermove(pointer(1));
    canvas.getBoundingClientRect=()=>({left:0,top:0,width:320,height:180});
    canvas.onpointermove({...pointer(1),clientX:undefined});
    assert.deepEqual(inputs,[]);
    input.dispose();
});

test('capture loss without coordinates cancels at the last finite touch position', () => {
    const canvas=new Canvas(), inputs=[];
    const input=bindPreviewInput(canvas,{},v=>inputs.push(v),()=>{});
    input.update({_acceptsInput:'true'});
    canvas.onpointerdown(pointer(9,80,60));
    canvas.onpointermove(pointer(9,100,70));
    canvas.onlostpointercapture({pointerId:9});
    assert.deepEqual(inputs.at(-1),{kind:'pointer',phase:'Cancel',id:9,device:'Touch',x:100,y:70});
    assert.ok(!JSON.stringify(inputs).includes('null'));
    input.dispose();
});

test('an unlocatable release cancels rather than committing a click at a guessed position', () => {
    const canvas=new Canvas(), inputs=[];
    const input=bindPreviewInput(canvas,{},v=>inputs.push(v),()=>{});
    input.update({_acceptsInput:'true'});
    canvas.onpointerdown(pointer(3));
    canvas.getBoundingClientRect=()=>({left:0,top:0,width:0,height:0});
    canvas.onpointerup(pointer(3));
    assert.equal(inputs.at(-1).phase,'Cancel');
    assert.ok(!JSON.stringify(inputs).includes('null'));
    input.dispose();
});


test('native touch works without pointer events and compatibility pointers are not duplicated', () => {
    window.TouchEvent = class {};
    try {
        const canvas = new Canvas(), inputs = [];
        const input = bindPreviewInput(canvas, {}, v => inputs.push(v), () => {});
        input.update({_acceptsInput:'true'});
        for (const [type, phase] of [['touchstart','Down'], ['touchmove','Move'], ['touchend','Up']]) {
            canvas['onpointer' + ({Down:'down',Move:'move',Up:'up'}[phase])](pointer(7));
            const event = new Event(type, {cancelable:true});
            Object.assign(event, {changedTouches:[{identifier:7,clientX:100,clientY:90}]});
            canvas.dispatchEvent(event);
            assert.ok(event.defaultPrevented);
        }
        assert.deepEqual(inputs.map(v => v.phase), ['Down','Move','Up']);
        assert.ok(inputs.every(v => v.device === 'Touch'));
        assert.equal(canvas.captures.size, 0);
        input.dispose();
        const event = new Event('touchstart', {cancelable:true});
        Object.assign(event, {changedTouches:[{identifier:8,clientX:10,clientY:10}]});
        canvas.dispatchEvent(event);
        assert.equal(inputs.length, 3);
    } finally { delete window.TouchEvent; }
});
