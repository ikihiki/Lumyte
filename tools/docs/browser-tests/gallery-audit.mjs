import assert from 'node:assert/strict';
import { PNG } from 'pngjs';

export function pixels(bytes, background) {
    const png = PNG.sync.read(bytes);
    let foreground = 0;
    let left = png.width, top = png.height, right = -1, bottom = -1;
    for (let y = 0; y < png.height; y++) for (let x = 0; x < png.width; x++) {
        const at = (y * png.width + x) * 4;
        if (background.every((value, channel) => Math.abs(png.data[at + channel] - value) <= 1)) continue;
        foreground++; left = Math.min(left,x); top = Math.min(top,y); right = Math.max(right,x); bottom = Math.max(bottom,y);
    }
    return {foreground, bounds:foreground ? [left,top,right+1,bottom+1] : null};
}

export function compareThemes(light, dark) {
    const a=PNG.sync.read(light), b=PNG.sync.read(dark);
    assert.equal(a.data.length,b.data.length);
    const clearA=[246,248,250], clearB=[17,27,33];
    let changedContentPixels=0, contentPixels=0;
    for(let at=0;at<a.data.length;at+=4) {
        const clear=clearA.every((v,c)=>Math.abs(a.data[at+c]-v)<=1)&&clearB.every((v,c)=>Math.abs(b.data[at+c]-v)<=1);
        if(clear)continue;
        contentPixels++;
        if([0,1,2].some(c=>Math.abs(a.data[at+c]-b.data[at+c])>2))changedContentPixels++;
    }
    return {contentPixels,changedContentPixels};
}

export async function auditEntry({entry,opened,theme,evaluate,capture}) {
    const fields=opened.definition.Fields;
    assert.equal(new Set(fields.map(field=>field.Name)).size,fields.length,entry.slug+' repeated parameter');
    const result={slug:entry.slug,name:entry.name,theme,source:'actual C# Playground',states:[],limits:[]};
    if(entry.slug==='map-view') {
        assert.equal(opened.vector,true);
        result.states.push('offline-vector-fixture');
        result.limits.push('Offline map fixture; online tile providers are not covered.');
        return result;
    }
    assert.equal(opened.definition.Name,entry.name);
    const initial=opened.state;
    assert.ok(initial._targetType,entry.slug+' must expose the real marked element, not only a wrapper or a screenshot');
    const rect=initial._targetRect.split(',').map(Number);
    assert.equal(rect.length,4); assert.ok(rect.every(Number.isFinite),entry.slug+' non-finite geometry');
    assert.ok(rect[2]>=0 && rect[3]>=0,entry.slug+' negative geometry');
    result.element=initial._targetType; result.role=initial._targetRole; result.rect=rect;
    result.inViewport=rect[0]>=-0.01 && rect[1]>=-0.01 && rect[0]+rect[2]<=320.01 && rect[1]+rect[3]<=180.01;
    assert.ok(result.inViewport,entry.slug+' target extends beyond the sample viewport: '+rect.join(','));
    result.states.push('real-element-identity','normal-paint','finite-layout');
    if(initial._editorViewport) {
        const viewport=initial._editorViewport.split(',').map(Number);
        const origin=initial._editorOrigin.split(',').map(Number);
        const layout=initial._editorLayoutSize.split(',').map(Number);
        assert.ok(Math.abs(viewport[0]-Math.min(10,rect[2]/2))<0.05,entry.slug+' horizontal inset');
        assert.ok(viewport[1]>0 && viewport[1]<=6.05,entry.slug+' vertical inset');
        if(entry.slug!=='text-area')assert.ok(Math.abs(origin[1]-Math.max(0,(rect[3]-layout[1])/2))<0.05,entry.slug+' single-line vertical center');
        else assert.ok(Math.abs(origin[1]-viewport[1])<0.05,entry.slug+' multiline top alignment');
        result.states.push('inset-text-viewport',entry.slug==='text-area'?'multiline-top-alignment':'single-line-vertical-center');
    }

    const base=Object.fromEntries(fields.map(field=>[field.Name,field.Initial]));
    const configure=patch=>evaluate('window.componentGallery.configure('+JSON.stringify(patch)+')');
    async function restore(){return configure(base);}
    const enabled=fields.find(field=>field.Name==='isEnabled');
    assert.ok(enabled,entry.slug+' missing enabled control');
    let state=await configure({isEnabled:'false'});
    assert.equal(state._targetEnabled,'false',entry.slug+' disabled state did not reach the actual element');
    result.states.push('disabled');
    await capture('disabled');
    await restore();
    state=await configure({isVisible:'false'});
    assert.equal(state.isVisible,'false');
    if(state._targetVisible!==undefined)assert.equal(state._targetVisible,'false');
    const hidden=await capture('hidden');
    if(entry.slug==='image')assert.equal(pixels(hidden,theme==='light'?[246,248,250]:[17,27,33]).foreground,0,'Image visibility must update the real surface');
    result.states.push('hidden');
    state=await restore(); assert.equal(state._targetVisible,'true');
    for(const name of ['isChecked','isOn','isExpanded']) {
        const field=fields.find(field=>field.Name===name && field.Kind==='boolean');
        if(!field)continue;
        const value=base[name]==='true'?'false':'true';
        state=await configure({[name]:value});
        assert.equal(state[name],value);
        await capture(name+'-'+value);
        result.states.push(name+'='+value);await restore();
    }
    const choice=fields.find(field=>field.Name==='selectedKey'&&field.Choices?.some(value=>value!==field.Initial));
    if(choice){
        const value=choice.Choices.find(value=>value!==choice.Initial);
        state=await configure({selectedKey:value});assert.equal(state.selectedKey,value);
        await capture('alternate-selection');result.states.push('alternate-selection');await restore();
    }
    if(['slider','range-slider','progress-bar'].includes(entry.slug)) {
        const value=entry.slug==='range-slider'?'0.15,0.85':'0.3';
        state=await configure({value});assert.equal(state.value,value);
        await capture('alternate-value');result.states.push('alternate-value');await restore();
    }
    if(['button','check-box','switch','toggle-button','radio-button','slider','range-slider','scroll-bar'].includes(entry.slug) && initial._acceptsInput==='true') {
        const selected=entry.slug==='check-box'||entry.slug==='toggle-button'?{isChecked:'true'}:entry.slug==='switch'?{isOn:'true'}:{};
        await configure(selected);
        const [x,y,width,height]=rect;
        const pointer={kind:'pointer',phase:'Move',device:'Mouse',id:7,x:x+width/2,y:y+height/2};
        await evaluate('window.componentGallery.input('+JSON.stringify(pointer)+')');
        await capture('hover');result.states.push('hover');
        await evaluate('window.componentGallery.input('+JSON.stringify({...pointer,phase:'Down'})+')');
        await capture('pressed');result.states.push('pressed');
        await evaluate('window.componentGallery.input('+JSON.stringify({...pointer,phase:'Up'})+')');
        await evaluate('window.componentGallery.input('+JSON.stringify({...pointer,x:319,y:179,phase:'Move'})+')');
        await restore();
    }
    if(['text-box','text-area','password-box','numeric-box','date-picker','time-picker','autocomplete'].includes(entry.slug)) {
        const [x,y,width,height]=rect;
        const pointer={kind:'pointer',phase:'Down',device:'Mouse',id:9,x:x+width/2,y:y+height/2};
        await evaluate('window.componentGallery.input('+JSON.stringify(pointer)+')');
        await evaluate('window.componentGallery.input('+JSON.stringify({...pointer,phase:'Up'})+')');
        state=await evaluate('window.componentGallery.snapshot()');
        assert.equal(state._targetFocused,'true',entry.slug+' could not focus the real editor');
        const focused=PNG.sync.read(await capture('focused'));
        const primary=theme==='light'?[8,127,112]:[81,213,188];
        let borderPixels=0;
        for(let at=0;at<focused.data.length;at+=4)if(primary.every((v,c)=>Math.abs(focused.data[at+c]-v)<=1))borderPixels++;
        assert.ok(borderPixels>=Math.max(20,(width+height)/2),entry.slug+' is missing its actual focus frame');
        result.states.push('focused-editor','focus-frame-pixels');
        await evaluate('window.componentGallery.input({kind:"blur"})');await restore();
    }
    if(initial._acceptsInput!=='true')result.limits.push('Pointer activation uses the preview host click path; native text/IME integration is not covered.');
    if(entry.slug==='web-view')result.limits.push('Unconnected WebView layout only. Actual CEF page rendering is not verified.');
    return result;
}
