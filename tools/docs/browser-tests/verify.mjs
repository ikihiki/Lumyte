import { verifyObservatoryResponsive } from './observatory-responsive.mjs';
import { verifyObservatoryInput } from './observatory-input.mjs';
import assert from 'node:assert/strict';
import { spawn } from 'node:child_process';
import { once } from 'node:events';
import { mkdir, mkdtemp, readFile, rm, writeFile } from 'node:fs/promises';
import { createServer } from 'node:http';
import { tmpdir } from 'node:os';
import { extname, join, resolve, sep } from 'node:path';
import { setTimeout as delay } from 'node:timers/promises';
import { PNG } from 'pngjs';
import { createBrowserWait } from './browser-wait.mjs';
import { verifyObservatory } from './observatory.mjs';
import { verifyChartPlaygrounds } from './chart-playground.mjs';
import { verifySourceCopy } from './copy-source.mjs';
import { verifyGuideLinks } from './guide-links.mjs';
import { verifyComponentCatalog } from './component-catalog.mjs';
import { verifyDrawingGuides } from './drawing-guides.mjs';
import { verifyTouchPreviews } from './touch-previews.mjs';
import { verifyAnimationGuides } from './animation-guides.mjs';
import { verifyAudioGuides } from './audio-guides.mjs';
import { verifyInputGuides } from './input-guides.mjs';
import { verifyEngineGuides } from './engine-guides.mjs';
import { capturePreviews } from './capture-previews.mjs';
import { browserGpuArguments, installBrowserGpuAudit, verifySoftwareWebGpu } from '../../graphics/browser-gpu.mjs';

if (process.platform === 'linux' && !process.env.DISPLAY) throw new Error('Canvas presentation screenshots require DISPLAY: run xvfb-run -a node tools/docs/browser-tests/verify.mjs <site>.');

const root = resolve(process.argv[2] || 'artifacts/documentation-site');
await verifyGuideLinks(root);
const output = resolve('artifacts/documentation-browser-tests');
if (root === output || root.startsWith(output + sep)) throw new Error('Evidence output must not contain the site root.');
await rm(output, { recursive: true, force: true });
await mkdir(output, { recursive: true });
const policy = (await readFile(join(root, '_headers'), 'utf8')).split('\n').slice(1).filter(line => line.includes(':'));
const headers = Object.fromEntries(policy.map(line => { const at = line.indexOf(':'); return [line.slice(0, at).trim(), line.slice(at + 1).trim()]; }));
const types = { '.html':'text/html', '.js':'text/javascript', '.mjs':'text/javascript', '.css':'text/css', '.json':'application/json', '.wasm':'application/wasm', '.svg':'image/svg+xml', '.ico':'image/x-icon', '.woff':'font/woff', '.woff2':'font/woff2' };
const server = createServer(async (request, response) => {
    try {
        let pathname = decodeURIComponent(new URL(request.url, 'http://localhost').pathname);
        if (pathname.endsWith('/')) pathname += 'index.html';
        const file = resolve(root, '.' + pathname);
        if (!file.startsWith(root + sep)) { response.writeHead(403).end(); return; }
        const bytes = await readFile(file);
        response.writeHead(200, { ...headers, 'Content-Type': types[extname(file)] || 'application/octet-stream', 'Cache-Control':'no-store' }).end(bytes);
    } catch { if (!response.headersSent) response.writeHead(404); response.end(); }
});
await new Promise(resolve => server.listen(0, '127.0.0.1', resolve));
const origin = `http://127.0.0.1:${server.address().port}`;
const profile = await mkdtemp(join(tmpdir(), 'lumyte-docs-browser-'));
let browser, socket;
const errors = [];
const signalResults = [];
const previewOnly = process.argv.includes('--preview-only');
const reuse = process.argv.includes('--reuse-previews');

async function verify() {
    if (previewOnly || reuse) assert.ok(process.argv.includes('--capture-previews'), 'Preview modes require --capture-previews');
    browser = spawn(process.env.CHROME || '/opt/google/chrome/chrome', ['--headless', '--enable-gpu', '--ignore-gpu-blocklist', '--no-sandbox', '--disable-dev-shm-usage', ...browserGpuArguments().filter(argument => argument !== '--disable-vulkan-surface'), '--remote-debugging-port=0', `--user-data-dir=${profile}`, 'about:blank'], { stdio:['ignore','ignore','pipe'] });
    let diagnostics = '', launchError;
    browser.on('error', error => { launchError = error; });
    browser.stderr.on('data', data => { diagnostics = (diagnostics + data).slice(-64000); });
    const until = Date.now() + 30000;
    let port;
    while (!port && Date.now() < until) { if (launchError) throw launchError; port = /DevTools listening on ws:\/\/127\.0\.0\.1:(\d+)/u.exec(diagnostics)?.[1]; if (!port) await delay(100); }
    assert.ok(port, diagnostics);
    const tabs = await (await fetch(`http://127.0.0.1:${port}/json/list`)).json();
    socket = new WebSocket(tabs.find(tab => tab.type === 'page').webSocketDebuggerUrl);
    await new Promise((resolve, reject) => { socket.addEventListener('open', resolve, {once:true}); socket.addEventListener('error', reject, {once:true}); });
    let id = 0;
    let mainFrameUrl = '';
    const pending = new Map();
    socket.addEventListener('message', event => {
        const message = JSON.parse(event.data);
        if (message.method === 'Page.frameNavigated' && !message.params.frame.parentId) mainFrameUrl = message.params.frame.url;
        if (message.id) {
            const promise = pending.get(message.id); pending.delete(message.id);
            if (message.error) promise?.reject(new Error(JSON.stringify(message.error))); else promise?.resolve(message.result);
        }
        if (message.method === 'Runtime.exceptionThrown') errors.push(message.params.exceptionDetails.exception?.description || message.params.exceptionDetails.text);
        if (message.method === 'Runtime.consoleAPICalled' && message.params.type === 'error') errors.push(message.params.args.map(value => value.description || value.value).join(' '));
        if (message.method === 'Log.entryAdded' && message.params.entry.level === 'error' && !message.params.entry.text.includes('404')) errors.push(message.params.entry.text);
    });
    async function call(method, params = {}) {
        const requestId = ++id;
        return await new Promise((resolve, reject) => {
            const timer = setTimeout(() => { pending.delete(requestId); reject(new Error(`CDP timeout: ${method}`)); }, 120000);
            pending.set(requestId, {
                resolve: value => { clearTimeout(timer); resolve(value); },
                reject: error => { clearTimeout(timer); reject(error); },
            });
            socket.send(JSON.stringify({id:requestId,method,params}));
        });
    }
    async function evaluate(expression) {
        const result = await call('Runtime.evaluate', {expression, awaitPromise:true, returnByValue:true});
        if (result.exceptionDetails) throw new Error(result.exceptionDetails.exception?.description || result.exceptionDetails.text);
        return result.result.value;
    }
    const wait = createBrowserWait({ evaluate, currentUrl: () => mainFrameUrl, errors: () => errors });
    async function verifySourceCode(source) {
        const markdown = await readFile(source, 'utf8');
        const expected = [...markdown.matchAll(/^```csharp\r?\n([\s\S]*?)^```/gmu)].map(match => match[1].replace(/\r\n/gu, '\n').trimEnd());
        assert.ok(expected.length > 0, 'Source fixture must contain C# fences');
        const actual = await evaluate(`Array.from(document.querySelectorAll('article pre code.language-csharp, article pre code.lang-csharp'), code => code.textContent.replace(/\\r\\n/g, '\\n').trimEnd())`);
        assert.deepEqual(actual, expected, 'Rendered C# must match every original Markdown fence: ' + source);
        assert.equal(await evaluate(`document.querySelector('article').textContent.includes('\\x60\\x60\\x60csharp')`), false, 'No literal fences may leak into the page');
    }
    async function verifyPlayground(component) {
        const code = `document.querySelector('.pg-source code').textContent`;
        const canvas = `document.querySelector('.pg-stage canvas')`;
        const idle = `!document.querySelector('.pg-stage').hasAttribute('aria-busy')`;
        await wait("document.querySelector('.pg-jump[href=\"#playground\"]')", component + ' property editor');
        await wait("document.querySelector('.playground > button, .pg-stage canvas')", component + ' Controls initialized');
        if (await evaluate("!!document.querySelector('.playground > button')")) await evaluate("document.querySelector('.playground > button').click()");
        await wait("document.querySelector('.pg-stage canvas')", component + ' generated schema');
        const original = await evaluate(code);
        const devices = await evaluate('globalThis.documentationDeviceCount || 0');
        const color = component === 'button' ? 'fill' : 'accentColor';
        assert.equal(await evaluate("document.querySelector('.pg-row[data-name=width] .pg-default').textContent"), 'null');
        assert.ok(await evaluate("document.querySelector('.pg-row[data-name=onEntered]') && !document.querySelector('.pg-editor [name=onEntered]')"));
        await wait(`document.querySelector('.pg-row[data-name="${color}"] .pg-colors button:nth-child(2)')`, component + ' editable story color');
        await evaluate(`document.querySelector('.pg-jump').click(); document.querySelector('.pg-row[data-name="${color}"] .pg-colors button:nth-child(2)').click()`);
        await wait(`${idle} && !${canvas}.hidden`, component + ' live preview');
        assert.match(await evaluate(code), /0\.17f, 0\.39f, 0\.79f/, 'Accent and C# are synchronized');
        if (component !== 'button') {
            const generated = await evaluate(code);
            assert.match(generated, /style: new (Slider|Switch|CheckBox)Style/);
            assert.doesNotMatch(generated, /(?:thumbColor|trackColor|accentColor):|Story\.Color|__LUMYTE_/);
        }
        const clickCanvas = async (x = 0.5) => {
            await evaluate(`(() => {
                const canvas = ${canvas}, b = canvas.getBoundingClientRect();
                canvas.dispatchEvent(new MouseEvent('click', { detail: 1, clientX: b.left + b.width * ${x}, clientY: b.top + b.height / 2 }));
            })()`);
            await wait(idle, 'C# pointer input');
        };
        if (component === 'button') {
            await evaluate(`document.querySelector('.pg-panel [name="hasIcon"]').click()`);
            await wait(idle, 'Icon rendered');
            assert.match(await evaluate(code), /UiPreview\.ButtonLabel\(font, "保存", true,/);
            const { x, y } = await evaluate(`(async () => {
                const node = ${canvas};
                node.scrollIntoView({block:'center', behavior:'instant'});
                await new Promise(r => requestAnimationFrame(() => requestAnimationFrame(r)));
                const b = node.getBoundingClientRect();
                return { x: b.left + b.width / 2, y: b.top + b.height * 0.42 };
            })()`);
            const { data } = await call('Page.captureScreenshot', {format:'png',fromSurface:true});
            const image = PNG.sync.read(Buffer.from(data, 'base64'));
            const offset = 4 * (Math.floor(y) * image.width + Math.floor(x));
            const [red, green, blue] = image.data.subarray(offset, offset + 3);
            assert.ok(red < 60 && green > 80 && green < 115 && blue > 180, `Expected blue fill, got ${red}, ${green}, ${blue}`);
        } else if (component === 'switch') {
            await clickCanvas();
            assert.match(await evaluate(code), /isOn: false/);
            await evaluate(`document.querySelector('.pg-panel [name="isEnabled"]').click()`);
            await wait(idle, 'Disable switch');
            await clickCanvas();
            assert.equal(await evaluate(`document.querySelector('.pg-panel [name="isOn"]').checked`), false);
        } else if (component === 'check-box') {
            await evaluate(`document.querySelector('.pg-panel [name="threeState"]').click()`);
            await wait(idle, 'Three states');
            await clickCanvas();
            assert.match(await evaluate(code), /isChecked: \(bool\?\)null/);
        } else {
            assert.equal(await evaluate("document.querySelector('[name=orientation]').tagName"), 'SELECT');
            assert.equal(await evaluate("document.querySelector('.pg-row[data-name=step] .pg-default').textContent"), '0.01');
            await clickCanvas(0.3);
            const value = await evaluate(`document.querySelector('.pg-panel [name="value"]').valueAsNumber`);
            assert.ok(value > 0 && value < 0.5);
            assert.ok((await evaluate(code)).includes(`value: ${value},`));
        }
        await evaluate("document.querySelector('.pg-bar [aria-controls=pg-code]').click()");
        await evaluate(`document.querySelector('.pg-toolbar button:nth-of-type(2)').click()`);
        assert.match(await evaluate(code), /return UiPreview\./);
        await evaluate(`document.querySelector('.pg-toolbar button').click(); document.querySelector('.pg-reset').click()`);
        await wait(idle, 'Playground reset');
        assert.equal(await evaluate(code), original);
        await evaluate(`(() => {
            const filter = document.querySelector('.pg-filter');
            filter.value = 'hitTestVisible';
            filter.dispatchEvent(new Event('input'));
            document.querySelector('[name=hitTestVisible]').click();
        })()`);
        await wait(idle, 'Inherited control');
        assert.equal(await evaluate("document.querySelectorAll('.pg-row:not([hidden])').length"), 1);
        assert.match(await evaluate(code), /hitTestVisible: false/);
        await evaluate(`(() => {
            const filter = document.querySelector('.pg-filter');
            filter.value = '';
            filter.dispatchEvent(new Event('input'));
            document.querySelector('.pg-bar button[aria-pressed]').click();
        })()`);
        assert.deepEqual(await evaluate("Array.from(document.querySelectorAll('.pg-row:not([hidden])'), row => row.dataset.name)"), ['hitTestVisible']);
        await evaluate("document.querySelector('.pg-row[data-name=hitTestVisible] > button').click()");
        await wait(idle, 'Individual reset');
        assert.equal(await evaluate(code), original);
        assert.equal(await evaluate('globalThis.documentationDeviceCount'), devices + 1, 'Edits reuse the GPU device');
    }

    async function verifySignals() {
        for (const [page, id] of [['getting-started','counter'],['values','equality'],['computed','lazy'],['effects','observation'],['batching','coalesce']]) {
            await call('Page.navigate', {url:origin+'/guides/signals/overview/'});
            await wait(`location.pathname==='/guides/signals/overview/' && document.readyState==='complete' && document.querySelector('button[data-example-src]')`, 'Signal page ' + page);
            await verifySourceCode('docs/features/signals/README.md');
            assert.deepEqual(await evaluate(`Array.from(document.querySelectorAll('article a[href^="#"]')).filter(a => a.hash.length > 1 && !document.getElementById(decodeURIComponent(a.hash.slice(1)))).map(a => a.getAttribute('href'))`), [], 'Signals section links must resolve on the same page');
            assert.equal(await evaluate(`document.querySelectorAll('details.example-verification').length`), 5, 'All five scenarios must be folded on the same page');
            assert.equal(await evaluate(`document.querySelector('details.example-verification')?.open`), false, 'Verification must be collapsed by default');
            assert.equal(await evaluate(`document.querySelector('details.example-verification pre')?.checkVisibility()`), false, 'Verification code must not occupy reading space');
            await evaluate(`document.querySelector('details.example-verification summary').click()`);
            assert.ok(await evaluate(`document.querySelector('details.example-verification pre').checkVisibility()`), 'Verification remains available on request');
            await evaluate(`document.querySelector('details.example-verification summary').click()`);
            await wait(`Boolean(document.querySelector('.example-header'))`, 'Signals playground');
            await evaluate(`document.querySelector('button[data-example-src*="%23${id}"]').closest('.example').scrollIntoView({block:'center'}); document.querySelector('button[data-example-src*="%23${id}"]').click()`);
            const f = `document.querySelector('iframe')`;
            const s = `${f}.contentWindow.signalDocumentationState`;
            await wait(`(()=>{const status=${f}?.contentDocument?.querySelector('#status');if(status?.dataset.result==='failed')throw new Error(status.textContent);return status?.dataset.result==='ready';})()`, 'Signal runtime ' + id);
            assert.equal(await evaluate(`${f}.contentWindow.navigator.gpu === undefined`), true, 'Signal examples must work without WebGPU');
            async function activate(action) {
                action = ({same:'同じ値を代入', increment:page === 'computed' ? 'count +1' : '+1', read:'派生値を読む', unsubscribe:'購読を解除', separate:'個別に更新', batch:'Batchで更新'})[action] || action;
                await evaluate(`(()=>{const w=${f}.contentWindow; w.document.querySelector('button[data-action="${action}"]').click(); return w.documentationPending;})()`);
            }
            async function value(key) { return await evaluate(`${s}.Values[${JSON.stringify(key)}]`); }
            if (page === 'getting-started') {
                assert.equal(await value('count'),'0');
                await activate('increment'); assert.equal(await value('count'),'1');
                if (previewOnly) return;
                await evaluate(`document.querySelector('button[data-example-src*="%23${id}"]').closest('.example').scrollIntoView({block:'center'}); document.querySelector('button[data-example-src*="%23${id}"]').click()`);
                await wait(`${s}?.Values.count==='0'`, 'Signal restart creates fresh state');
                await call('Emulation.setDeviceMetricsOverride', {width:390,height:844,deviceScaleFactor:2,mobile:true});
                assert.ok(await evaluate(`document.documentElement.scrollWidth<=innerWidth+1`), 'Signal card must fit mobile');
                await call('Emulation.setDeviceMetricsOverride', {width:1024,height:900,deviceScaleFactor:1,mobile:false});
            } else if (page === 'values') {
                assert.equal(await value('Effect実行回数'),'1');
                await activate('same'); assert.equal(await value('Effect実行回数'),'1');
                await activate('increment'); assert.equal(await value('Effect実行回数'),'2');
            } else if (page === 'computed') {
                assert.equal(await value('計算回数'),'0');
                await activate('read'); await activate('read'); assert.equal(await value('計算回数'),'1');
                await activate('increment'); assert.equal(await value('計算回数'),'1');
                await activate('read'); assert.equal(await value('計算回数'),'2'); assert.equal(await value('最後に読んだ派生値'),'4');
            } else if (page === 'effects') {
                await activate('increment'); await activate('unsubscribe'); await activate('increment');
                assert.equal(await value('count'),'2'); assert.equal(await value('Effect実行回数'),'2');
                assert.deepEqual(await evaluate(`${s}.Log`), ['count = 0','count = 1']);
            } else {
                await activate('separate'); await activate('batch');
                assert.equal(await value('total'),'4');
                assert.deepEqual(await evaluate(`${s}.Log`), ['total = 0','total = 1','total = 2','total = 4']);
            }
            assert.equal(await evaluate(`${f}.contentDocument.querySelector('canvas') === null`), true, 'Signals must not create a drawing surface');
            signalResults.push({page, values:await evaluate(`${s}.Values`), webgpuAvailable:false});
            console.log('Signals page verified without WebGPU:', page);
        }
        await call('Page.navigate', {url:origin+'/guides/signals/overview/'});
        await wait(`document.readyState==='complete' && document.querySelectorAll('.example-header').length===5`, 'Five examples on one Signals page');
        for (const id of ['counter', 'equality']) {
            await evaluate(`document.querySelector('button[data-example-src*="%23${id}"]').closest('.example').scrollIntoView({block:'center'}); document.querySelector('button[data-example-src*="%23${id}"]').click()`);
            await wait(`(()=>{const f=document.querySelector('button[data-example-src*="%23${id}"]').closest('.example').querySelector('iframe');return f?.contentWindow?.signalDocumentationState?.Values?.count==='0';})()`, 'Independent Signal example ' + id);
        }
        await evaluate(`(()=>{const f=document.querySelectorAll('.example iframe')[0];f.contentDocument.querySelector('button[data-action="+1"]').click();return f.contentWindow.documentationPending;})()`);
        assert.equal(await evaluate(`document.querySelectorAll('.example iframe')[0].contentWindow.signalDocumentationState.Values.count`), '1');
        assert.equal(await evaluate(`document.querySelectorAll('.example iframe')[1].contentWindow.signalDocumentationState.Values.count`), '0', 'Examples on one page must not share state');
    }
    const frame = index => `document.querySelectorAll('iframe')[${index}]`;
    const state = index => evaluate(`${frame(index)}.contentWindow.documentationState`);
    async function ready(index) {
        await wait(`Boolean(${frame(index)})`, `iframe ${index} creation`);
        await wait(`!${frame(index)}.closest('.example').querySelector('button[data-example-src]').disabled`, `example ${index} launch/reset completion`);
        await evaluate(`${frame(index)}.scrollIntoView({block:'center',behavior:'instant'})`);
        await wait(`(()=>{const f=${frame(index)};const s=f?.contentDocument?.querySelector('#status');if(s?.dataset.result==='failed')throw new Error(s.textContent);return f?.contentWindow?.documentationState?.Frames>0;})()`, `example ${index}`);
    }
    async function bounds(index, selector = 'canvas') {
        await evaluate(`${frame(index)}.scrollIntoView({block:'center',behavior:'instant'})`);
        return evaluate(`(()=>{const f=${frame(index)}, a=f.getBoundingClientRect(), b=f.contentDocument.querySelector(${JSON.stringify(selector)}).getBoundingClientRect();return {x:a.left+f.clientLeft+b.left,y:a.top+f.clientTop+b.top,width:b.width,height:b.height,scrollX,scrollY};})()`);
    }
    async function move(index, x, y) {
        const b = await bounds(index);
        await call('Input.dispatchMouseEvent', {type:'mouseMoved', x:b.x + x*b.width/320, y:b.y + y*b.height/180});
    }
    async function click(index, selector, x = 160, y = 90) {
        const b = await bounds(index, selector);
        const point = {x:b.x+b.width*x/320,y:b.y+b.height*y/180};
        await call('Input.dispatchMouseEvent', {type:'mouseMoved',...point});
        await call('Input.dispatchMouseEvent', {type:'mousePressed',button:'left',clickCount:1,...point});
        await call('Input.dispatchMouseEvent', {type:'mouseReleased',button:'left',clickCount:1,...point});
    }
    async function capture(index, name) {
        const b = await bounds(index);
        await evaluate(`new Promise(resolve=>requestAnimationFrame(()=>requestAnimationFrame(resolve)))`);
        const result = await call('Page.captureScreenshot', {format:'png',fromSurface:true});
        const bytes = Buffer.from(result.data, 'base64');
        await writeFile(join(output, name + '-viewport.png'), bytes);
        const viewport = PNG.sync.read(bytes);
        const css = await evaluate(`({width:innerWidth,height:innerHeight})`);
        const ratio = viewport.width/css.width;
        assert.ok(b.x>=0 && b.y>=0 && b.x+b.width<=css.width+1 && b.y+b.height<=css.height+1, JSON.stringify({bounds:b,viewport:css}));
        const png = new PNG({width:Math.round(b.width*ratio),height:Math.round(b.height*ratio)});
        PNG.bitblt(viewport,png,Math.round(b.x*ratio),Math.round(b.y*ratio),png.width,png.height,0,0);
        await writeFile(join(output,name+'.png'),PNG.sync.write(png));
        console.log(name, JSON.stringify({bounds:b,state:await state(index),errors}));
        return (x,y) => [...png.data.subarray((Math.floor(y*png.height/180)*png.width+Math.floor(x*png.width/320))*4, (Math.floor(y*png.height/180)*png.width+Math.floor(x*png.width/320))*4+4)];
    }
    await call('Page.enable'); await call('Runtime.enable'); await call('Log.enable');
    async function preparePreviews() {
        await call('Emulation.setDeviceMetricsOverride', {width:1024,height:900,deviceScaleFactor:1,mobile:false});
        await call('Page.addScriptToEvaluateOnNewDocument', {source:`(${installBrowserGpuAudit.toString()})(globalThis); if(globalThis.GPUAdapter){const original=GPUAdapter.prototype.requestDevice;GPUAdapter.prototype.requestDevice=function(...args){globalThis.documentationDeviceCount=(globalThis.documentationDeviceCount||0)+1;const pending=Reflect.apply(original,this,args);pending.then(device=>device.addEventListener('uncapturederror',event=>console.error('WebGPU validation: '+event.error.message)));return pending;};}`});
        await call('Page.addScriptToEvaluateOnNewDocument', {source: `
            {
                const audit = globalThis.documentationCanvasAudit = {webgpu:0,configure:0,acquire:0,readback:0,canvas2d:0};
                const getContext = HTMLCanvasElement.prototype.getContext;
                HTMLCanvasElement.prototype.getContext = function(type, ...args) {
                    if (type === '2d' && globalThis.lumyteDocumentationKey) { audit.canvas2d++; throw new Error('Canvas2D fallback is forbidden'); }
                    if (type === 'webgpu') audit.webgpu++;
                    return Reflect.apply(getContext, this, [type, ...args]);
                };
                if (globalThis.GPUCanvasContext) {
                    for (const [method, counter] of [['configure','configure'],['getCurrentTexture','acquire']]) {
                        const original = GPUCanvasContext.prototype[method];
                        GPUCanvasContext.prototype[method] = function(...args) { audit[counter]++; return Reflect.apply(original,this,args); };
                    }
                }
                if (globalThis.GPUCommandEncoder) GPUCommandEncoder.prototype.copyTextureToBuffer = function() { audit.readback++; throw new Error('CPU texture readback is forbidden'); };
            }
        `});
        await call('Page.addScriptToEvaluateOnNewDocument', {source:`
            try { if (parent !== window && ['/guides/signals/overview/', '/guides/animation/overview/'].includes(parent.location.pathname)) Object.defineProperty(navigator,'gpu',{value:undefined,configurable:true}); } catch {}
        `});
        if (process.argv.includes('--capture-previews')) {
            await call('Page.navigate', {url:origin+'/'});
            await wait("location.pathname==='/' && typeof window.lumytePreviewRuntime==='function'", 'preview host');
            await capturePreviews({ root, call, evaluate, reuse });
        }
    }
    if (process.argv.includes('--observatory-responsive-only')) {
        await verifyObservatoryResponsive({origin,call,evaluate,wait,output});
        assert.deepEqual(errors, []);
        return;
    }
    if (process.argv.includes('--touch-previews-only')) {
        await preparePreviews();
        await verifyTouchPreviews({origin,call,evaluate,wait});
        assert.deepEqual(errors, []);
        return;
    }
    if (process.argv.includes('--observatory-input-only')) {
        await call('Emulation.setDeviceMetricsOverride', {width:1024,height:900,deviceScaleFactor:1,mobile:false});
        await verifyObservatoryInput({origin,call,evaluate,wait,ready,capture,state,move});
        assert.deepEqual(errors, []);
        return;
    }
    if (process.argv.includes('--observatory-only') || process.argv.includes('--observatory-after-animation')) {
        await call('Emulation.setDeviceMetricsOverride', {width:1024,height:900,deviceScaleFactor:1,mobile:false});
        if (process.argv.includes('--observatory-after-animation')) {
            await verifyAnimationGuides({ origin, call, evaluate, wait, ready, capture, state });
            await verifyObservatoryInput({origin,call,evaluate,wait,ready,capture,state,move});
        }
        await verifyObservatory({ origin, call, evaluate, wait, ready, capture, state, move });
        assert.deepEqual(errors, [], 'Observatory must not emit runtime or GPU errors');
        return;
    }
    if (previewOnly) {
        await preparePreviews();
        // Exercise both real runtime paths with the same CSP, GPU audit and
        // pixels as the full suite. Do not mistake a static poster for a frame.
        await call('Page.navigate', {url:origin+'/guides/graphics/drawing2d/shapes/'});
        await wait(`location.pathname==='/guides/graphics/drawing2d/shapes/' && document.readyState==='complete' && document.querySelector('.example-header')`, 'drawing launcher');
        await evaluate(`document.querySelector('button[data-example-src]').click()`);
        await ready(0);
        const pixel = await capture(0, 'preview-rectangle');
        const color = pixel(60,50);
        assert.ok(color[2]>180 && color[0]<80, `Expected blue rectangle: ${color}`);
        verifySoftwareWebGpu(await evaluate('globalThis.__lumyteBrowserGpuAudit'));
        await verifySignals();
        assert.deepEqual(errors, []);
        console.log('PASS: PR preview, real Wasm/WebGPU pixels and non-GPU counter under CSP');
        return;
    }

    await call('Page.navigate', {url:origin+'/'});
    await wait(`document.readyState==='complete' && document.querySelector('article h1')`, 'documentation home');
    for (const route of ['/guides/', '/samples/', '/development/', '/design/']) {
        assert.ok(await evaluate(`Boolean(document.querySelector('article a[href="${route}"]'))`), 'Home must link to ' + route);
    }
    await call('Page.navigate', {url:origin+'/guides/ui/'});
    await wait(`document.readyState==='complete' && document.querySelector('article a[href="layout/index.html"]')`, 'UI category landing');
    await call('Page.navigate', {url:origin+'/guides/ui/components/'});
    await wait(`document.querySelector('.component-count') && !document.querySelector('#search-query').disabled`, 'UI catalog and search');
    const entries = await evaluate(`[...document.querySelectorAll('.component-grid a')].map(a => a.pathname)`);
    verifyComponentCatalog(entries, await readFile(new URL('../../../docs/features/ui/components.md', import.meta.url), 'utf8'));
    assert.ok(entries.includes('/guides/ui/map-view/'));
    assert.ok(entries.includes('/guides/ui/components/button/'));
    assert.equal(new Set(entries).size, entries.length, 'Each component appears once');
    for (const [term, path] of [['音量', '/guides/ui/components/slider/'], ['地図', '/guides/ui/map-view/'], ['MAP', '/guides/ui/map-view/'], ['MapView', '/guides/ui/map-view/']]) {
        const first = await evaluate(`(() => {
            const filter = document.querySelector('article input[type=search]');
            filter.value = ${JSON.stringify(term)};
            filter.dispatchEvent(new Event('input'));
            return document.querySelector('.component-grid li:not([hidden]) a')?.pathname;
        })()`);
        assert.equal(first, path, term);
    }
    const componentQueries = [
        ['ボタン','button'], ['Button','button'], ['チェックボックス','check-box'], ['ラジオボタン','radio-group'],
        ['すいっち','switch'], ['ｽﾗｲﾀﾞｰ','slider'], ['音量 確定','slider'], ['トースト','toast'],
    ];
    for (const [term, route] of [
        ...componentQueries.map(([term, slug]) => [term, 'ui/components/' + slug]),
        ['状態を残す','ui/concepts/lifecycle'], ['状態の共有','ui/concepts/sharing'], ['商品検索','ui/tutorial/products'],
        ['音声を再生する','audio/lessons/first'], ['音を鳴らす','audio/lessons/first'], ['効果音','audio/lessons/first'], ['Web Audio','audio/browser'],
        ['オーディオ','audio'], ['音声 シーク','audio/lessons/seek'], ['音声 ループ','audio/lessons/loop'],
        ['BGM','audio/lessons/mixer'], ['SetBusGain','audio/lessons/mixer'], ['ボイスプール','audio/lessons/pool'],
        ['音声 クロスフェード','audio/lessons/crossfade'], ['WaveAudioDecoder','audio/lessons/wave'],
        ['入力 Hold','input/hold'], ['アニメーション Hold','animation/hold'], ['入力 Sequence','input/sequence'],
        ['入力モニター','input/monitor'], ['ゲームパッド','input/gamepad'], ['長押し','input/hold'],
        ['マルチタッチ','input/touch'], ['デッドゾーン','input/correction'], ['入力バッファ','input/buffer'],
        ['同時押し','input/chord'], ['RecognitionKind.Sequence','input/sequence'], ['キーコンフィグ','input/rebind'],
        ['キー割り当て','input/overview'], ['画像を読み込む','resources/images'], ['設定を保存','resources/settings'],
        ['Signals','signals/overview'], ['コインラン','game/overview'], ['当たり判定','game/collection'],
        ['ゲームメニュー','ui/tutorial/game'], ['ポーズの仕組み','game/worlds'], ['更新を止める','game/worlds'],
        ['アニメーション','animation'], ['アニメーション 繰り返し','animation/reverse'], ['アニメーション 一時停止','animation/controls'],
        ['キーフレーム','animation/keyframes'], ['逆再生','animation/reverse'], ['ブレンド','animation/blend'],
        ['Hermite','animation/hermite'], ['足音','animation/markers'], ['優先順位','animation/transitions'],
        ['シーク','animation/player'], ['線の太さ','graphics/drawing2d/strokes'], ['塗り規則','graphics/drawing2d/paths'],
        ['クリッピング','graphics/drawing2d/clip'], ['グラデーション','graphics/drawing2d/gradients'],
        ['FillRoundedRect','graphics/drawing2d/rounded-rect'], ['DrawLine','graphics/drawing2d/line'],
        ['DrawImage','graphics/drawing2d/image'], ['DrawPacket','graphics/drawing2d/packets'],
        ['文字システム','graphics/text-browser'], ['DrawText','graphics/drawing2d/text'],
        ['フォールバック','graphics/drawing2d/text-fonts'], ['折り返し','graphics/drawing2d/text-wrap'],
        ['字間','graphics/drawing2d/text-spacing'], ['縁取り','graphics/drawing2d/text-run'],
        ['キャレット','graphics/drawing2d/text-selection'], ['MTSDF','graphics/drawing2d/text-quality'],
        ['SVG','graphics/drawing2d/svg'], ['SvgDocument2D','graphics/drawing2d/svg'],
        ['MAP','graphics/drawing2d/map'], ['2D 地図','graphics/drawing2d/map'],
        ['MapView','ui/map-view'], ['UI 地図','ui/map-view'], ['地図 パン','ui/map-view'], ['地図 タイル切り替え','maps/browser'],
        ['RenderGraph','graphics/render-graph'], ['シェーダー','graphics/shaders'],
        ['メモリ管理','execution/ownership'], ['完了通知','pipelines/overview'], ['バッファの返却','execution/overview'],
        ['イージング','animation/easing'], ['東京駅','maps/openfreemap'], ['スプライト','graphics/rendering'],
    ]) {
        await evaluate(`(() => {
            const input = document.querySelector('#search-query');
            input.value = ${JSON.stringify(term)};
            input.dispatchEvent(new Event('input'));
        })()`);
        await wait(`document.querySelector('.search-list')?.textContent.includes(${JSON.stringify(term)})`, 'search for ' + term);
        assert.equal(await evaluate(`document.querySelector('.sr-item a')?.pathname`), '/guides/' + route + '/index.html', term);
    }
    for (const [category, first] of [['graphics', 'drawing2d/shapes'], ['animation', 'overview'], ['audio', 'lessons/first'], ['maps', 'browser'], ['game', 'overview']]) {
        await call('Page.navigate', {url:origin+'/guides/'+category+'/'});
        await wait(`location.pathname==='/guides/${category}/' && document.readyState==='complete' && document.querySelector('article li a')`, category+' guide order');
        assert.equal(await evaluate("document.querySelector('article li a').pathname"), '/guides/'+category+'/'+first+'/index.html');
    }
    await call('Page.navigate', {url:origin+'/guides/maps/overview/'});
    await wait(`location.pathname==='/guides/maps/overview/' && document.querySelector('#local-example')`, 'map appendix');
    assert.equal(await evaluate("document.querySelector('#local-example').open"), false);
    assert.ok(!await evaluate("document.querySelector('article').textContent.includes('samples/Lumyte.Samples')"));
    for (const url of await evaluate("[...document.querySelectorAll('article a')].map(a=>a.href)")) {
        assert.doesNotMatch(url, /\/docs\/(docs|src|tests)\//, 'Map references must resolve from the Markdown source');
    }
    const tutorial = origin + '/guides/ui/tutorial/';
    await call('Page.navigate', {url:tutorial});
    await wait(`document.querySelector('#example-settings-tour .example-header')`, 'working example before the first lesson');
    for (const step of ['screen','layout','actions','state','inputs','reuse','draft','navigation','launch']) {
        assert.ok(await evaluate(`Boolean(document.querySelector('article a[href="/guides/ui/tutorial/${step}/"]'))`), step);
    }
    await call('Page.navigate', {url:tutorial+'draft/'});
    await wait(`document.querySelector('.lesson-answer #example-settings-draft .example-header')`, 'runnable solution');
    assert.equal(await evaluate(`document.querySelector('.lesson-hint').open`), false);
    await evaluate(`document.querySelector('.lesson-hint summary').click()`);
    assert.ok(await evaluate(`document.querySelector('.lesson-hint').open && !document.querySelector('.lesson-answer').open`));
    await evaluate(`document.querySelector('.lesson-answer summary').click()`);
    assert.ok(await evaluate(`document.querySelector('#example-settings-draft button[data-example-src]').getClientRects().length > 0`));
    for (const [page, example] of [['products','products-detail'],['game','game-settings']]) {
        await call('Page.navigate', {url:tutorial+page+'/#example-'+example});
        await wait(`document.querySelector('.lesson-answer[open] #example-${example} .example-header')`, page + ' solution deep link');
    }
    await call('Page.navigate', {url:origin+'/guides/ui/tutorial/launch/'});
    await wait("document.querySelector('article a[href$=\"?settings\"]')", 'settings application', tutorial + 'launch/');
    assert.ok(!await evaluate("document.querySelector('#example-settings-launch')"), 'Use the real host in the launch chapter');
    assert.ok(await evaluate(`document.querySelector('details.lesson-source:not([open]) code')?.textContent.includes('class SettingsScreen')`));
    assert.ok(await evaluate(`!document.querySelector('article a[href$="?settings"]').closest('details')`));
    assert.equal(await evaluate(`document.querySelector('article a[href$="?settings"]')?.href`),
        origin+'/interactive/ui/application-browser/index.html?settings', 'Launch the published settings app, not the source page');
    await call('Page.navigate', {url:origin+'/features/signals/?from=legacy#最初のsignal'});
    await wait(`location.pathname==='/guides/signals/overview/' && document.readyState==='complete' && document.querySelector('article h1')`, 'legacy URL migration', origin + '/guides/signals/overview/');
    assert.equal(await evaluate('location.search'), '?from=legacy');
    assert.equal(await evaluate('decodeURIComponent(location.hash)'), '#最初のsignal');
    assert.ok(await evaluate(`Boolean(document.getElementById(decodeURIComponent(location.hash.slice(1))))`), 'Legacy anchor must exist on the destination');
    await preparePreviews();
    await verifyDrawingGuides({ origin, call, evaluate, wait, output });
    await verifyEngineGuides({ origin, call, evaluate, wait, ready, click, move, capture, state });
    await verifyAnimationGuides({ origin, call, evaluate, wait, ready, capture, state });
    await verifyObservatoryInput({origin,call,evaluate,wait,ready,capture,state,move});
    await verifyObservatory({ origin, call, evaluate, wait, ready, capture, state, move });
    await verifyAudioGuides({ origin, call, evaluate, wait });
    await verifyInputGuides({ origin, call, evaluate, wait });
    await verifyTouchPreviews({ origin, call, evaluate, wait });
    await verifySignals();
    await evaluate(`document.querySelector('iframe').scrollIntoView({block:'center',behavior:'instant'})`);
    const signalScreenshot = await call('Page.captureScreenshot', {format:'png',fromSurface:true});
    await writeFile(join(output, 'signals-playground.png'), Buffer.from(signalScreenshot.data,'base64'));
    await call('Page.navigate', {url:origin+'/guides/graphics/drawing2d/shapes/'});
    await wait(`document.readyState==='complete' && document.querySelectorAll('button[data-example-src]').length===2`, 'two runnable blocks with the module loaded');
    await verifySourceCode('docs/features/graphics/drawing2d/shapes.md');
    await wait(`document.querySelectorAll('.example-header').length===2`, 'unified source and preview cards');
    assert.ok(await evaluate(`Array.from(document.querySelectorAll('.example')).every(card => card.querySelector('.example-code pre code') && card.querySelector('.example-preview') && card.querySelector('.example-preview-header button[data-example-src]'))`), 'Each example must own its source, actions and preview');
    assert.equal(await evaluate(`document.querySelectorAll('.example iframe').length`), 0, 'Creating an iframe requires explicit execution');
    await evaluate(`document.querySelector('.example-code-toggle').click()`);
    assert.equal(await evaluate(`document.querySelector('.example-code-toggle').getAttribute('aria-expanded')`), 'true');
    await evaluate(`document.querySelector('.example-code-toggle').click()`);
    assert.equal(await evaluate(`document.querySelector('.example-code-toggle').getAttribute('aria-expanded')`), 'false');
    await verifySourceCode('docs/features/graphics/drawing2d/shapes.md');

    await verifySourceCopy({ call, evaluate, wait });
    await wait(`document.querySelector('#toc a') && !document.querySelector('#search-query').disabled`, 'DocFX navigation and search initialization');
    assert.ok(await evaluate(`document.querySelector('#affix a') !== null`), 'DocFX must generate a page table of contents');
    assert.ok(await evaluate(`['light','dark'].includes(document.documentElement.dataset.bsTheme)`), 'DocFX theme must initialize under CSP');
    await evaluate(`document.querySelectorAll('button[data-example-src]')[0].click()`);
    await ready(0);
    assert.equal(await evaluate(`${frame(0)}.contentDocument.documentElement.dataset.theme`), await evaluate(`document.documentElement.dataset.bsTheme`), 'Preview theme must match the documentation');
    await evaluate(`window.savedExampleFrame = document.querySelector('.example iframe'); document.querySelector('.example-code-toggle').click(); document.querySelector('.example-code-toggle').click()`);
    assert.ok(await evaluate(`window.savedExampleFrame === document.querySelector('.example iframe')`), 'Folding code must not restart the running example');
    await evaluate(`document.querySelector('.example').scrollIntoView({block:'start',behavior:'instant'})`);
    const playgroundScreenshot = await call('Page.captureScreenshot', {format:'png',fromSurface:true});
    await writeFile(join(output, 'playground-card.png'), Buffer.from(playgroundScreenshot.data, 'base64'));
    let pixel = await capture(0, 'rectangle-initial');
    let color = pixel(60,50); assert.ok(color[2]>180 && color[0]<80, `Expected blue rectangle: ${color}`);
    await move(0,140,90);
    await wait(`${frame(0)}.contentWindow.documentationState.X>139 && ${frame(0)}.contentWindow.documentationState.Y>89`, 'C# pointer state');
    pixel = await capture(0, 'rectangle-moved');
    color = pixel(180,120); assert.ok(color[2]>180 && color[0]<80, `Moved rectangle pixel: ${color}`);
    color = pixel(60,50); assert.ok(color[0]<100 && color[1]<100 && color[2]<100, `Old rectangle pixel must clear: ${color}`);
    await evaluate(`document.querySelectorAll('button[data-example-src]')[1].click()`);
    await ready(1);
    pixel = await capture(1, 'circle-initial');
    color = pixel(80,80); assert.ok(color[0]>245 && Math.abs(color[1]-165)<=3 && color[2]<5, `Expected sRGB orange without double/missing gamma: ${color}`);
    await click(1,'canvas');
    await wait(`${frame(1)}.contentWindow.documentationState.Revision===1`, 'C# click state');
    pixel = await capture(1, 'circle-clicked');
    color = pixel(80,80); assert.ok(color[0]>180 && color[1]<80 && color[2]<80, `Expected red circle: ${color}`);
    assert.equal(await evaluate(`${frame(1)}.contentDocument.querySelectorAll('button').length`), 0, 'Preview must not show reset or stop controls');
    const rectangleBefore = await state(0);
    await evaluate('window.savedCircle = document.querySelectorAll(".example iframe")[1]');
    await evaluate(`document.querySelectorAll('button[data-example-src]')[1].click()`);
    await ready(1);
    await wait(`${frame(1)}.contentWindow.documentationState.Revision===0`, 'circle restart');
    assert.ok(await evaluate('window.savedCircle === document.querySelectorAll(".example iframe")[1]'), 'Reset must keep the iframe');
    assert.deepEqual(await state(0),rectangleBefore,'Restarting circle must not alter rectangle');
    await evaluate(`${frame(1)}.contentDocument.querySelector('canvas').focus()`);
    await call('Input.dispatchKeyEvent',{type:'keyDown',key:'Enter',code:'Enter',windowsVirtualKeyCode:13});
    await call('Input.dispatchKeyEvent',{type:'keyUp',key:'Enter',code:'Enter',windowsVirtualKeyCode:13});
    await wait(`${frame(1)}.contentWindow.documentationState.Revision===1`, 'keyboard activation');
    const beforeResize = (await state(1)).Frames;
    await call('Emulation.setDeviceMetricsOverride', {width:390,height:844,deviceScaleFactor:2,mobile:true});
    await wait(`${frame(1)}.contentWindow.documentationState.Frames>${beforeResize}`, 'DPR/resize frame completion');
    assert.ok(await evaluate(`document.documentElement.scrollWidth <= innerWidth + 1`), 'Mobile page must not overflow horizontally');
    assert.ok(await evaluate(`Array.from(document.querySelectorAll('.example')).every(card => card.getBoundingClientRect().width <= innerWidth)`), 'Playground cards must fit a mobile viewport');
    pixel = await capture(1,'circle-dpr2');
    color = pixel(80,80); assert.ok(color[0]>180 && color[1]<80 && color[2]<80, `DPR2 red circle: ${color}`);
    assert.ok(await evaluate(`${frame(1)}.contentDocument.querySelector('canvas').width/${frame(1)}.contentDocument.querySelector('canvas').getBoundingClientRect().width>1.8`),'Backing resolution must follow DPR');
    await call('Emulation.setDeviceMetricsOverride', {width:1024,height:900,deviceScaleFactor:1,mobile:false});
    const devices = await evaluate('globalThis.documentationDeviceCount');
    assert.equal(devices, 1, 'Both canvases and reset must share one GPU device');
    verifySoftwareWebGpu(await evaluate('globalThis.__lumyteBrowserGpuAudit'));
    assert.equal(await evaluate('globalThis.documentationCanvasAudit.readback'), 0);
    for (const index of [0,1]) {
        const audit = await evaluate(`${frame(index)}.contentWindow.documentationCanvasAudit`);
        assert.ok(audit.webgpu > 0 && audit.configure > 0 && audit.acquire > 0, 'Each example must render through its GPUCanvasContext');
        assert.equal(audit.canvas2d, 0, 'Canvas2D must never be requested');
        assert.equal(audit.readback, 0, 'Normal presentation must never read GPU pixels back to CPU');
        console.log('GPUCanvasContext presentation verified:', JSON.stringify(audit));
    }
    await evaluate(`${frame(1)}.contentWindow.postMessage({type:'lumyte-docs-stop',request:'verify-disposal'}, location.origin)`);
    await wait(`${frame(1)}.contentDocument.querySelector('#status').dataset.result==='stopped'`, 'explicit disposal');
    await evaluate(`document.querySelectorAll('button[data-example-src]')[1].click()`);
    await ready(1);
    assert.ok(await evaluate('window.savedCircle !== document.querySelectorAll(".example iframe")[1]'), 'Explicit stop must allow a new iframe');
    assert.equal((await state(1)).Revision,0,'Restart must create new C# state');
    assert.deepEqual(errors,[],'No JS/.NET/WebGPU errors are allowed');
    const result = {status:'passed',signals:signalResults,rectangle:await state(0),circle:await state(1),source:await evaluate(`document.querySelector('footer').textContent`),errors:[...errors]};
    await call('Page.navigate', {url:origin+'/guides/ui/charts/line-chart/'});
    await wait(`document.readyState==='complete' && document.querySelectorAll('.example-header').length===4`, 'four chart cards');
    await verifySourceCode('docs/features/ui/charts/line-chart.md');
    assert.equal(await evaluate(`document.querySelectorAll('iframe').length`), 0, 'Chart sessions must remain on demand');
    const chartResults = [];
    for (const [index, id] of ['first-line','gaps-and-order','shared-dashboard','viewport-navigation'].entries()) {
        await evaluate(`document.querySelectorAll('button[data-example-src]')[${index}].click()`);
        await ready(index);
        const pixel = await capture(index, 'chart-' + id);
        let colored = 0;
        for (let y=0;y<180;y++) for (let x=0;x<320;x++) {
            const p = pixel(x,y);
            if (Math.max(...p.slice(0,3))-Math.min(...p.slice(0,3))>100 && Math.max(...p.slice(0,3))>150) colored++;
        }
        assert.ok(colored>100, 'Chart must present actual colored line pixels: ' + id + ', ' + colored);
        const audit = await evaluate(`${frame(index)}.contentWindow.documentationCanvasAudit`);
        assert.ok(audit.configure>0 && audit.acquire>0);
        assert.equal(audit.canvas2d,0);
        assert.equal(audit.readback,0);
        chartResults.push({id,colored,state:await state(index)});
    }
    await click(3, 'canvas');
    await wait(`${frame(3)}.contentWindow.documentationState.Revision===1`, 'chart wheel zoom replay');
    const zoomedRange = await state(3);
    assert.ok(zoomedRange.Y < 30 && zoomedRange.X > 0, 'Wheel replay must zoom the owned X range');
    await click(3, 'canvas');
    await wait(`${frame(3)}.contentWindow.documentationState.Revision===2`, 'chart drag pan replay');
    assert.ok((await state(3)).X < zoomedRange.X, 'Drag replay must pan the X range');
    await capture(3, 'chart-navigation-pan');
    await click(3, 'canvas');
    await wait(`${frame(3)}.contentWindow.documentationState.Revision===3`, 'chart zoom out replay');
    assert.ok(Math.abs((await state(3)).Y - 30) < 0.001, 'Inverse wheel must restore the span');
    await click(3, 'canvas');
    await wait(`${frame(3)}.contentWindow.documentationState.Revision===0`, 'chart explicit range reset');
    assert.equal((await state(3)).X, 0);
    assert.equal((await state(3)).Y, 30);
    await move(2,319,0);
    await wait(`${frame(2)}.contentWindow.documentationState.X>29`, 'shared chart range movement');
    await evaluate(`${frame(2)}.contentDocument.querySelector('canvas').focus()`);
    await call('Input.dispatchKeyEvent',{type:'keyDown',key:'Enter',code:'Enter',windowsVirtualKeyCode:13});
    await call('Input.dispatchKeyEvent',{type:'keyUp',key:'Enter',code:'Enter',windowsVirtualKeyCode:13});
    await wait(`${frame(2)}.contentWindow.documentationState.Y===90`, 'Wrap narrow chart layout');
    const narrowPixel = await capture(2, 'chart-dashboard-narrow');
    let lowerLines = 0;
    for (let y=91;y<168;y++) for (let x=1;x<148;x++) {
        const p = narrowPixel(x,y);
        if (p[2]>180 && p[2]-p[0]>100) lowerLines++;
    }
    assert.ok(lowerLines>20, 'The second chart must be rendered in the lower Wrap row');
    assert.equal((await state(0)).Revision,0,'Dashboard input must not alter the first chart');
    await evaluate(`document.querySelectorAll('button[data-example-src]')[2].click()`);
    await ready(2);
    assert.equal((await state(2)).Revision,0,'Chart restart must create fresh state');
    assert.equal((await state(2)).Y,0,'Chart restart must restore side-by-side layout');
    await call('Emulation.setDeviceMetricsOverride', {width:390,height:844,deviceScaleFactor:2,mobile:true});
    assert.ok(await evaluate(`document.documentElement.scrollWidth<=innerWidth+1`),'Chart guide must fit mobile');
    await call('Emulation.setDeviceMetricsOverride', {width:1024,height:900,deviceScaleFactor:1,mobile:false});
    await call('Page.navigate', {url:origin+'/guides/ui/getting-started/'});
    await wait(`document.querySelector('#example-light .example-header')`, 'first UI example');
    await verifySourceCode('docs/features/ui/getting-started.md');
    await evaluate(`document.querySelector('#example-light button[data-example-src]').click()`);
    await ready(0);
    const before = (await capture(0, 'button-before'))(40, 30);
    assert.ok(before[2]>240 && before[0]<10, 'Button starts blue: ' + before);
    await click(0, 'canvas', 40, 30);
    await wait(`${frame(0)}.contentWindow.documentationState.Revision===1`, 'UI pointer input');
    const after = (await capture(0, 'button-after'))(40, 30);
    assert.ok(after[0]>240 && Math.abs(after[1]-165)<=3 && after[2]<10, 'Button turns orange: ' + after);
    await call('Page.navigate', {url:tutorial+'navigation/#example-settings-navigation'});
    await wait("location.hash === '#example-settings-tour' && document.querySelector('#example-settings-tour .example-header')", 'shared settings screen', tutorial);
    await evaluate(`document.querySelector('#example-settings-tour button[data-example-src]').click()`);
    await ready(0);
    const initial = await capture(0, 'settings-saved');
    const saved = initial(20, 145);
    async function clickLesson(x, y, revision) {
        await click(0, 'canvas', x, y);
        await wait(`${frame(0)}.contentWindow.documentationState.Revision===${revision}`, 'lesson click ' + revision);
    }
    await clickLesson(30, 51, 1);
    const dirty = (await capture(0, 'settings-edited'))(20, 145);
    assert.notDeepEqual(dirty, saved, 'Changing the switch enables the review button');
    await clickLesson(210, 150, 2);
    assert.deepEqual((await capture(0, 'settings-cancelled'))(20, 145), saved, 'Cancelling discards the draft');
    await clickLesson(250, 115, 3);
    await clickLesson(50, 150, 4);
    await clickLesson(50, 119, 5);
    const committed = await capture(0, 'settings-committed');
    assert.deepEqual(committed(20, 145), saved, 'Saving finishes editing');
    assert.notDeepEqual(committed(189, 115), initial(189, 115), 'Saving keeps the edited volume');
    // Repeat real clicks past the point where .NET 10.0.14's optimized traces
    // lost glyphs. Checking selectedKey or the background alone misses this.
    await call('Page.navigate', {url:tutorial+'products/#example-products-detail'});
    await wait(`document.querySelector('.lesson-answer[open] #example-products-detail .example-header')`, 'product lesson');
    await evaluate(`document.querySelector('#example-products-detail button[data-example-src]').click()`);
    await ready(0);
    let action = 0;
    for (const [x,y] of [[56,22],[150,54],[264,22],[264,150],[76,122],[56,22],[150,86],[56,22],[56,22]]) {
        await clickLesson(x, y, ++action);
    }
    function listTextPixels(pixel) {
        let count = 0;
        for (let y = 40; y < 132; y++) {
            for (let x = 20; x < 300; x++) {
                const [r,g,b] = pixel(x,y);
                if (r > 205 && g > 205 && b > 205) count++;
            }
        }
        return count;
    }
    const selectedRow = await capture(0, 'products-selected');
    const textPixels = listTextPixels(selectedRow);
    assert.ok(textPixels > 250, 'Item names, prices and stock must be legible');
    assert.ok(selectedRow(12, 80)[1] > selectedRow(12, 48)[1], 'Second row remains selected after filtering');
    for (let round = 0; round < 6; round++) {
        await clickLesson(264, 150, ++action);
        await clickLesson(76, 122, ++action);
    }
    const returned = await capture(0, 'products-returned');
    assert.deepEqual(returned(12, 80), selectedRow(12, 80), 'Keep the selected product');
    assert.ok(listTextPixels(returned) >= textPixels * 0.95, 'Keep the labels after repeatedly rebuilding the list');

    // Bookmarked article anchors and standalone runner URLs must still open a usable editor.
    for (const [old, slug] of [
        ['/guides/ui/components/button/#example-look-basic', 'button'],
        ['/interactive/index.html?kind=drawing2d&example=features%2Fui%2Fcomponents%2Fslider.md%23look-vertical', 'slider'],
    ]) {
        const page = origin + '/guides/ui/components/' + slug + '/';
        await call('Page.navigate', { url: origin + old });
        await wait("location.hash === '#playground' && document.querySelector('.playground')", 'Retired swatch → ' + slug, page);
    }
    await call('Page.navigate', { url: origin + '/guides/ui/components/stack/' });
    await wait("document.querySelector('#example-try-stack .playground')", 'Single Stack Playground', origin + '/guides/ui/components/stack/');
    if (process.argv.includes('--capture-previews')) {
        await wait("document.querySelector('#example-try-stack .pg-source code')", 'Editable Stack source');
        assert.ok(!await evaluate("document.querySelector('#example-try-stack > pre')"), 'Retire the static copy only after editor initialization');
    }

    for (const component of ['button', 'switch', 'check-box', 'slider']) {
        await call('Page.navigate', {url:origin+'/guides/ui/components/'+component+'/'});
        const comparisons = component === 'slider' ? 3 : 4;
        await wait(`document.querySelectorAll('.swatch').length===${comparisons} && document.readyState==='complete'`, component + ' comparisons');
        assert.ok(await evaluate(`[...document.querySelectorAll('.swatch')].every(card =>
            !card.querySelector('pre').checkVisibility() && !card.querySelector('iframe, .example-preview-header')
            && card.previousElementSibling.querySelector('code'))`), 'Code hidden and property captions visible');
        assert.equal(await evaluate("document.querySelector('article').textContent.includes('Signal.Create')"), false);
        await evaluate("document.querySelector('.swatch-code').click()");
        assert.ok(await evaluate("document.querySelector('.swatch pre').checkVisibility()"));
        await evaluate("document.querySelector('.swatch-code').click()");
        if (process.argv.includes('--capture-previews')) {
            await wait(`document.querySelectorAll('.swatch img').length===${comparisons} && [...document.querySelectorAll('.swatch img')].every(i=>i.naturalWidth===320)`, component + ' posters');
            const swatches = await evaluate(`[...document.querySelectorAll('.swatch img')].map(image => {
                const clip = image.closest('.example-preview').getBoundingClientRect();
                const rect = image.getBoundingClientRect();
                return { id: image.closest('.example').id, src: image.src,
                    top: (clip.top - rect.top) * 180 / rect.height, bottom: (clip.bottom - rect.top) * 180 / rect.height };
            })`);
            for (const { id, src, top, bottom } of swatches) {
                const poster = PNG.sync.read(Buffer.from(src.split(',')[1], 'base64'));
                let first = poster.height, last = -1;
                for (let y = 0; y < poster.height; y++) {
                    const start = y * poster.width * 4;
                    if (poster.data.subarray(start, start + poster.width * 4).some(channel => channel < 245)) {
                        first = Math.min(y, first);
                        last = y;
                    }
                }
                assert.ok(last >= first && first > top && last < bottom - 1, component + ' ' + id + ' must fit the visible row');
            }
            assert.equal(await evaluate('globalThis.documentationDeviceCount || 0'), 0);
        }
        if (component === 'switch') {
            await evaluate("document.querySelector('#example-look-size button[data-example-src]').click()");
            await ready(0);
            assert.equal((await state(0)).Revision, 1, 'First activation reaches the C# switch');
            await evaluate(`(() => {
                const id = document.querySelector('#example-look-size .example-code').id;
                document.querySelector('.swatch-code[aria-controls="' + id + '"]').click();
            })()`);
            await click(0, 'canvas', 160, 90);
            await wait(`${frame(0)}.contentWindow.documentationState.Revision===2`, 'second switch click');
            await evaluate("document.querySelector('#example-look-size .example-stop').click()");
            await wait("!document.querySelector('#example-look-size iframe')", 'restore swatch');
            assert.equal(await evaluate("document.querySelector('#example-look-size .example-placeholder').hidden"), false);
        }
        await verifyPlayground(component);
    }
    // Exercise controls whose schema depends on a generic type, a parent story,
    // a required parameter, a popup host or a value with two coordinates.
    for (const [component, name, value, fragment] of [
        ['list-box', 'selectedKey', '大阪', 'selectedKey: "大阪"'],
        ['combo-box', 'selectedKey', '福岡', 'selectedKey: "福岡"'],
        ['range-slider', 'value', '0.35', 'new SliderRange(0.35, 0.8)'],
        ['tree-view', 'expandedKeys', '資料', 'new string[] { "資料" }'],
        ['tab-item', 'label', '設定', 'value: "設定"'],
        ['popup', 'placement', 'TopStart', 'placement: PopupPlacement.TopStart'],
        ['dialog', 'initialClientSize', '200', 'new Vector2(200f, 96f)'],
        ['text-box', 'text', '保存', 'text: "保存"'],
        ['numeric-box', 'value', '68', 'value: 68'],
    ]) {
        const path = '/guides/ui/components/' + component + '/';
        await call('Page.navigate', {url:origin + path});
        await wait(`location.pathname === '${path}' && document.querySelector('.playground > button, .pg-stage')`, component + ' playground');
        await evaluate("document.querySelector('.playground > button')?.click()");
        await wait("document.querySelector('.pg-stage')", component + ' controls');
        const code = "document.querySelector('.pg-source code').textContent";
        const initial = await evaluate(code);
        if (process.argv.includes('--capture-previews')) {
            await wait("document.querySelector('.pg-start img')?.naturalWidth === 320", component + ' initial image');
        }
        await evaluate(`(() => {
            const field = document.querySelector('.pg-editor [name="${name}"]');
            field.value = ${JSON.stringify(value)};
            field.dispatchEvent(new Event(field.tagName === 'SELECT' || field.type === 'number' ? 'change' : 'input'));
        })()`);
        const idle = "!document.querySelector('.pg-stage').hasAttribute('aria-busy')";
        await wait(idle, component + ' update');
        assert.equal(await evaluate("document.querySelector('.pg-stage canvas').hidden"), false, component);
        assert.ok((await evaluate(code)).includes(fragment), component + ' edited C#');
        const tap = async (x, y) => {
            await evaluate(`(() => {
                const canvas = document.querySelector('.pg-stage canvas'), rect = canvas.getBoundingClientRect();
                canvas.dispatchEvent(new MouseEvent('click', { detail: 1,
                    clientX: rect.left + rect.width * ${x} / 320, clientY: rect.top + rect.height * ${y} / 180 }));
            })()`);
            await wait(idle, component + ' pointer');
        };
        if (component === 'combo-box') {
            await tap(158, 38);
            await tap(144, 105);
            assert.equal(await evaluate("document.querySelector('.pg-editor [name=selectedKey]').value"), '大阪');
            assert.match(await evaluate(code), /selectedKey: "大阪"/);
        } else if (component === 'range-slider') {
            await tap(206, 90);
            const upper = await evaluate("document.querySelectorAll('.pg-pair input')[1].value");
            assert.ok(Number(upper) > 0.65 && Number(upper) < 0.75, 'Upper thumb moved');
            assert.equal(upper, String(Number(Number(upper).toFixed(2))), 'Use the 0.01 tick precision');
            assert.ok((await evaluate(code)).includes(`new SliderRange(0.35, ${upper})`));
        }
        await evaluate("document.querySelector('.pg-row[data-name=\"" + name + "\"] > button').click()");
        await wait(idle, component + ' individual reset');
        assert.equal(await evaluate(code), initial, component + ' initial C#');
    }
    await verifyChartPlaygrounds({call, evaluate, wait, origin, output});
    await verifyObservatoryResponsive({origin,call,evaluate,wait,output});
    await call('Page.navigate', {url:origin+'/guides/ui/concepts/state/'});
    await wait(`document.querySelector('#example-save .example-header')`, 'labelled button');
    if (process.argv.includes('--capture-previews')) {
        await wait("document.querySelector('#example-save .example-poster')?.naturalWidth===320", 'initial Button image');
        assert.equal(await evaluate("document.querySelectorAll('.example iframe').length"), 0);
        assert.equal(await evaluate('globalThis.documentationDeviceCount || 0'), 0, 'Preload must not create GPU devices');
    }
    await evaluate("document.querySelector('#example-save button[data-example-src]').click()");
    await ready(0);
    const savedLabel = await capture(0, 'label-before');
    if (process.argv.includes('--capture-previews')) {
        const source = await evaluate("document.querySelector('#example-save .example-poster').src");
        const poster = PNG.sync.read(Buffer.from(source.split(',')[1], 'base64'));
        const live = PNG.sync.read(await readFile(join(output, 'label-before.png')));
        assert.equal(live.width, poster.width);
        assert.equal(live.height, poster.height);
        // Ignore the iframe canvas's rounded corners and border.
        for (let y = 5; y < live.height - 5; y++) {
            const start = (y * live.width + 5) * 4;
            const end = ((y + 1) * live.width - 5) * 4;
            assert.ok(live.data.subarray(start, end).equals(poster.data.subarray(start, end)), 'Static and live Button differ at row ' + y);
        }
    }
    await click(0, 'canvas', 52, 32);
    await wait(`${frame(0)}.contentWindow.documentationState.Revision===1`, 'save button activation');
    const updatedLabel = await capture(0, 'label-after');
    let ink = 0, changed = 0;
    for (let y = 65; y < 100; y++) {
        for (let x = 16; x < 140; x++) {
            if (savedLabel(x,y)[0] > 160) ink++;
            if (Math.abs(savedLabel(x,y)[0] - updatedLabel(x,y)[0]) > 80) changed++;
        }
    }
    assert.ok(ink > 20 && changed > 20, 'Japanese status label must be drawn and updated');
    await evaluate("document.querySelector('#example-save .example-stop').click()");
    await wait("!document.querySelector('#example-save iframe')", 'stop and restore placeholder');
    assert.equal(await evaluate("document.querySelector('#example-save .example-placeholder').hidden"), false);
    await call('Page.navigate', {url:origin+'/guides/animation/overview/'});
    await wait(`document.querySelector('#example-fade .example-header')`, 'animation without WebGPU');
    await evaluate(`document.querySelector('#example-fade button[data-example-src]').click()`);
    await wait(`${frame(0)}?.contentWindow?.signalDocumentationState?.Values['透明度']==='0'`, 'fresh animation');
    assert.equal(await evaluate(`${frame(0)}.contentWindow.navigator.gpu === undefined`), true);
    await evaluate(`${frame(0)}.contentDocument.querySelector('#actions button').click()`);
    await wait(`${frame(0)}.contentWindow.signalDocumentationState.Values['透明度']==='0.25'`, 'manual clock step');
    result.ui = { before, after };
    result.charts = chartResults;
    assert.deepEqual(errors,[],'No chart JS/.NET/WebGPU errors are allowed');
    errors.length = 0;
    await call('Page.addScriptToEvaluateOnNewDocument', {source:`
        // Exercise both forms of unavailable WebGPU: missing API and missing adapter.
        Object.defineProperty(navigator, 'gpu', {
            value: location.pathname === '/guides/graphics/drawing2d/strokes/' ? {requestAdapter:async () => null} : undefined,
            configurable: true,
        });
    `});
    await verifyDrawingGuides({ origin, call, evaluate, wait, output }, true);
    // Collision, world and UI contracts can also run as value-only examples without a GPU.
    for (const [page, id, initial, changed, last = changed] of [
        ['execution/overview', 'buffer-return', {'返却済み':'0 / 2', '計上額（バイト）':'65536'},
            {'返却済み':'1 / 2', '計上額（バイト）':'65536'}, {'返却済み':'2 / 2', '計上額（バイト）':'0'}],
        ['game/collection', 'hit', {'中心の距離':'16', 'コイン':'残り 1 枚', '得点':'0'},
            {'中心の距離':'15', 'コイン':'残り 1 枚', '得点':'0'}, {'中心の距離':'14', 'コイン':'取得済み', '得点':'1'}],
        ['game/worlds', 'pause', {'ゲームの更新':'進む', 'ゲームの描画':'表示', 'ゲームの入力':'受け取る'},
            {'ゲームの更新':'停止', 'ゲームの描画':'表示', 'ゲームの入力':'遮断'}, {'ゲームの更新':'進む', 'ゲームの描画':'表示', 'ゲームの入力':'受け取る'}],
        ['ui/headless', 'hit-test', {'クリック数':'0', 'ボタンの幅':'80'}, {'クリック数':'1', 'ボタンの幅':'160'}],
        ['ui/webview', 'ready', {'状態':'Creating', '送信数':'0'}, {'状態':'Ready', '送信数':'1'}],
        ['ui/concepts/input', 'focus-order', {'フォーカス':'なし', '実行結果':'未実行'},
            {'フォーカス':'保存', '実行結果':'未実行'}, {'フォーカス':'保存', '実行結果':'保存'}],
        ['ui/tutorial/game', 'game-commands', {'状態':'プレイ中'}, {'状態':'ポーズ中'}, {'状態':'プレイ中'}],
    ]) {
        await call('Page.navigate', {url:origin+'/guides/'+page+'/'});
        await wait(`document.querySelector('#example-${id} .example-header')`, page, origin + '/guides/' + page + '/');
        await evaluate(`document.querySelector('#example-${id} button[data-example-src]').click()`);
        const preview = `${frame(0)}.contentWindow`;
        await wait(`${frame(0)}?.contentWindow?.signalDocumentationState?.Values`, page+' initial state');
        assert.equal(await evaluate(`${preview}.navigator.gpu === undefined`), true);
        assert.deepEqual(await evaluate(`${preview}.signalDocumentationState.Values`), initial);
        for (const [button, expected] of [['first-child', changed], ['last-child', last]]) {
            await evaluate(`${preview}.document.querySelector('#actions button:${button}').click(); ${preview}.documentationPending`);
            assert.deepEqual(await evaluate(`${preview}.signalDocumentationState.Values`), expected, page + ' ' + button);
        }
    }
    assert.deepEqual(errors, [], 'Value-only samples must not require a graphics adapter');
    // WebKit may not deliver a stopped message from a hidden, failed frame.
    // Retry without that reply; neither attempt should wait for the 15s timeout.
    await call('Page.navigate', {url:origin+'/guides/graphics/drawing2d/shapes/'});
    const retry = "document.querySelector('#example-rectangle button[data-example-src]')";
    await wait(`document.querySelector('#example-rectangle .example-status')`, 'Unsupported drawing');
    await evaluate(`window.addEventListener('message', event => {
        if (event.data?.type === 'lumyte-docs-stopped') event.stopImmediatePropagation();
    })`);
    for (let attempt = 1; attempt <= 2; attempt++) {
        const start = Date.now();
        await evaluate(retry + '.click()');
        await wait(`!${retry}.disabled && !document.querySelector('#example-rectangle iframe')
            && document.querySelector('#example-rectangle .example-status').textContent.includes('WebGPU')`, 'Drawing retry ' + attempt);
        assert.ok(Date.now() - start < 15000, 'Failed frame must not wait for a postMessage timeout');
    }
    await call('Page.navigate', {url:origin+'/interactive/index.html?example='+encodeURIComponent('features/graphics/drawing2d/shapes.md#rectangle')});
    await wait(`document.querySelector('#status')?.dataset.result==='failed'`, 'explicit unsupported-WebGPU message');
    result.unavailable = await evaluate(`document.querySelector('#status').textContent`);
    assert.match(result.unavailable,/WebGPU/u);
    assert.equal(await evaluate(`Boolean(globalThis.documentationState)`),false,'No fake fallback state may be reported');
    assert.ok(errors.every(error=>error.includes('WebGPU')),errors.join('\n'));
    await writeFile(join(output,'result.json'),JSON.stringify(result,null,2));
    console.log('PASS: actual C# Wasm/WebGPU pixels, pointer, click, keyboard, independent restart, disposal, iframe restart, and explicit unsupported message; CSP enabled.');

}

try {
    await verify();
} finally {
    socket?.close();
    if (browser?.pid && browser.exitCode === null) { browser.kill('SIGTERM'); await once(browser,'exit').catch(()=>{}); }
    await new Promise(resolve => server.close(resolve));
    await rm(profile,{recursive:true,force:true,maxRetries:5,retryDelay:100});
}
