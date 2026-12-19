import assert from 'node:assert/strict';

// Exercise the standard example host, not a Playground or direct C# Dispatch.
export async function verifyObservatoryInput({ origin, call, evaluate, wait, ready, capture, state, move }) {
    await call('Page.navigate', {url:origin + '/guides/ui/charts/observatory/'});
    const run = "document.querySelector('#example-shop-observatory button[data-example-src]')";
    await wait(run, 'observatory input launcher');
    await evaluate(run + '.click()');
    await ready(0);
    const current = "document.querySelector('iframe').contentWindow.documentationState";
    assert.equal((await state(0)).AcceptsInput, true);
    assert.equal((await state(0)).CaptureNavigation, true);
    async function point(x,y) {
        return evaluate(`(() => { const f = document.querySelector('iframe'); const a = f.getBoundingClientRect(); const b = f.contentDocument.querySelector('canvas').getBoundingClientRect(); return {x:a.left+f.clientLeft+b.left+b.width*${x}/320,y:a.top+f.clientTop+b.top+b.height*${y}/180}; })()`);
    }
    async function wheel(x,y,delta) {
        const frames = (await state(0)).Frames;
        await call('Input.dispatchMouseEvent', {type:'mouseWheel',...await point(x,y),deltaX:0,deltaY:delta});
        await wait(`${current}.Frames > ${frames}`, 'observatory raw wheel bridge');
    }
    async function incident() {
        await evaluate("(() => { const d = document.querySelector('iframe').contentDocument; const s = d.querySelector('.timeline input'); s.value='480'; s.dispatchEvent(new Event('input')); })()");
        await wait(`${current}.Position === 480 && !${current}.Playing`, 'pause streaming for raw input');
    }
    await incident();
    const initialRevision = (await state(0)).Revision;
    await move(0,100,65);
    await wait(`${current}.Revision > ${initialRevision}`, 'observatory raw pointer settled');
    const before = await capture(0,'observatory-raw-initial');
    await wheel(100,65,120);
    assert.equal((await state(0)).Y,900);
    const clamped = await capture(0,'observatory-raw-clamped');
    let differences = 0;
    for (let y=62;y<73;y+=2) for (let x=40;x<140;x+=3) {
        if (before(x,y).some((value,k) => Math.abs(value-clamped(x,y)[k])>20)) differences++;
    }
    assert.equal(differences,0,'zoom-out clamped to the original range must not move the operated plot');
    await wheel(100,65,-120);
    await wait(`${current}.Y < 900`, 'observatory raw wheel zoom');
    const range = (await state(0)).Caption;
    const from = await point(100,65), to = await point(120,65);
    let frames = (await state(0)).Frames;
    await call('Input.dispatchMouseEvent',{type:'mousePressed',...from,button:'left',buttons:1,clickCount:1});
    await wait(`${current}.Frames > ${frames}`, 'observatory raw drag press');
    frames = (await state(0)).Frames;
    await call('Input.dispatchMouseEvent',{type:'mouseMoved',...to,button:'left',buttons:1});
    await wait(`${current}.Frames > ${frames} && ${current}.Caption.split(' | Cursor=')[0] !== ${JSON.stringify(range.split(' | Cursor=')[0])}`, 'observatory raw drag move pans');
    frames = (await state(0)).Frames;
    await call('Input.dispatchMouseEvent',{type:'mouseReleased',...to,button:'left',buttons:0,clickCount:1});
    await wait(`${current}.Frames > ${frames}`, 'observatory raw drag release');
    await evaluate(run + '.click()');
    await ready(0);
    await wait(`${current}.Y === 900`, 'restore full log range');
    await incident();
    const log = await capture(0,'observatory-log-before-scroll');
    const pageY = await evaluate('scrollY');
    await wheel(140,165,240);
    const scrolled = await capture(0,'observatory-log-after-scroll');
    differences=0;
    for(let y=157;y<175;y+=2) for(let x=10;x<290;x+=3) {
        if(log(x,y).some((value,k)=>Math.abs(value-scrolled(x,y)[k])>20)) differences++;
    }
    assert.ok(differences>3,'wheel must scroll the virtual log, not just the page');
    assert.equal(await evaluate('scrollY'),pageY);
    await evaluate("document.querySelector('#example-shop-observatory .example-stop').click()");
    await wait("!document.querySelector('#example-shop-observatory iframe')", 'raw example stop');
    console.log('PASS: standard Observatory raw wheel, bounded viewport, drag and virtual-log scroll');
}
