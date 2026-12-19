import assert from 'node:assert/strict';
import { writeFile } from 'node:fs/promises';
import { join } from 'node:path';
import { drawingStartupTimeoutMs } from './browser-wait.mjs';

export async function verifyObservatoryResponsive({origin, call, evaluate, wait, output}) {
    await call('Emulation.setDeviceMetricsOverride', {width:1280,height:900,deviceScaleFactor:1,mobile:false});
    const key = 'features/ui/charts/observatory.md#shop-observatory';
    await call('Page.navigate', {url:origin + '/interactive/index.html?kind=drawing2d&example=' + encodeURIComponent(key)});
    try {
        await wait("document.querySelector('#status')?.dataset.result === 'ready' && globalThis.documentationState?.Caption.includes('Columns=2')", 'standalone responsive dashboard', '', {timeoutMs:drawingStartupTimeoutMs});
    } catch (error) {
        console.log('standalone diagnostics', await evaluate("({status:document.querySelector('#status')?.outerHTML,state:globalThis.documentationState,root:document.documentElement.className,canvas:document.querySelector('canvas')?.getBoundingClientRect().toJSON(),body:document.body.innerHTML.slice(-1500)})"));
        throw error;
    }

    async function pause() {
        await evaluate("(() => {const s=document.querySelector('.timeline input');s.value='10';s.dispatchEvent(new Event('input'));})()");
        await wait("documentationState.Position === 10 && !documentationState.Playing", 'pause streaming while checking layout');
    }
    await pause();
    async function check(width, height, columns, name) {
        await call('Emulation.setDeviceMetricsOverride', {width,height,deviceScaleFactor:1,mobile:false});
        try {
        await wait(`(() => { const c = document.querySelector('canvas'); const r = c.getBoundingClientRect(); return documentationState.Caption.includes('Viewport=' + Math.round(r.width) + 'x' + Math.round(r.height)) && documentationState.Caption.includes('Columns=${columns}'); })()`, name + ' layout');
        } catch (error) {
            console.log(name, await evaluate("({status:document.querySelector('#status')?.outerHTML,state:globalThis.documentationState,bounds:document.querySelector('canvas').getBoundingClientRect().toJSON(),viewport:[innerWidth,innerHeight],frames:globalThis.documentationState?.Frames})"));
            throw error;
        }
        const bounds = await evaluate("(() => {const r=document.querySelector('canvas').getBoundingClientRect();return {width:r.width,height:r.height,available:document.documentElement.clientWidth,overflow:document.documentElement.scrollWidth>innerWidth};})()");
        assert.ok(bounds.width >= bounds.available - 20, name + ' fills available width');
        assert.ok(bounds.height >= height - 160, name + ' fills available height');
        assert.equal(bounds.overflow,false,name + ' no horizontal overflow');
        const screenshot = await call('Page.captureScreenshot',{format:'png',fromSurface:true});
        const bytes = Buffer.from(screenshot.data,'base64');
        assert.ok(bytes.length > 10000, name + ' real rendered content');
        await writeFile(join(output,name + '.png'),bytes);
        console.log(name, bounds, await evaluate('documentationState.Caption'));
    }
    await check(1280,900,2,'observatory-desktop');
    await check(1280,1100,2,'observatory-height-only');
    await check(390,844,1,'observatory-portrait');
    await evaluate("globalThis.resetDocumentationExample()");
    await wait("documentationState.Position < 5 && documentationState.Playing && documentationState.Caption.includes('Columns=1')", 'responsive reset keeps narrow layout');
    await pause();
    await check(900,700,2,'observatory-landscape');
    await call('Emulation.setDeviceMetricsOverride', {width:1024,height:900,deviceScaleFactor:1,mobile:false});
    console.log('PASS: standalone Observatory fills viewport, height-only resize, portrait reflow and reset');
}
