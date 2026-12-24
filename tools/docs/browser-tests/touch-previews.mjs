import assert from 'node:assert/strict';

// Use actual touch dispatch (not element.click) for launch and for the
// first gesture. A page reload would lose the sentinel, even at the same URL.
export async function verifyTouchPreviews({ origin, call, evaluate, wait }) {
    const viewport = await evaluate('({width: innerWidth, height: innerHeight, deviceScaleFactor: devicePixelRatio, mobile: false})');
    const view = "document.querySelector('.example-inline')";
    const run = "document.querySelector('button[data-example-src]')";
    const ready = `${view}?.shadowRoot?.querySelector('#status')?.dataset.result === 'ready' && !${run}.disabled`;
    const state = view + '.documentationState';
    const inside = selector => view + '.shadowRoot.querySelector(' + JSON.stringify(selector) + ')';
    async function open(path, selector) {
        const url = origin + '/guides/' + path + '/';
        await call('Page.navigate', { url });
        await wait(`document.readyState === 'complete' && document.querySelector('${selector}')`, path, url);
        assert.ok(await evaluate('navigator.maxTouchPoints > 0'));
        await evaluate(`(() => {
            window.pageIntact = true;
            new MutationObserver(records => {
                if (records.some(record => [...record.addedNodes].some(n => n.tagName === 'IFRAME'))) window.pageIntact = false;
            }).observe(document.body, { childList: true, subtree: true });
        })()`);
    }
    async function tap(target, fractionX = 0.5, fractionY = 0.5) {
        const point = await evaluate(`(async () => {
            const el = ${target};
            el.scrollIntoView({block:'center', behavior:'instant'});
            await new Promise(resolve => requestAnimationFrame(() => requestAnimationFrame(resolve)));
            const r = el.getBoundingClientRect();
            return { x: r.x + r.width * ${fractionX}, y: r.y + r.height * ${fractionY} };
        })()`);
        await call('Input.dispatchTouchEvent', { type: 'touchStart', touchPoints: [point] });
        await call('Input.dispatchTouchEvent', { type: 'touchEnd', touchPoints: [] });
    }
    async function intact() {
        assert.ok(await evaluate("window.pageIntact && !document.querySelector('.example iframe')"), 'No new window or reloaded page');
    }
    await call('Emulation.setTouchEmulationEnabled', { enabled: true, maxTouchPoints: 5 });
    try {
        await call('Emulation.setDeviceMetricsOverride', {width:838, height:1100, deviceScaleFactor:2, mobile:true});
        for (const [page, element, expected] of [
            ['graphics/drawing2d/svg', 'degrees', '45'],
            ['graphics/drawing2d/map', 'outline', 'false'],
            ['ui/map-view', 'mapZoom', '0'],
        ]) {
            await open(page, '.playground > button, .pg-start');
            if (await evaluate("!!document.querySelector('.playground > button')")) {
                await tap("document.querySelector('.playground > button')");
                await wait("document.querySelector('.pg-start')", page + ' controls');
            }
            const preview = "document.querySelector('.pg-stage canvas')";
            const hasPoster = await evaluate("!!document.querySelector('.pg-start img')");
            const idle = `!${preview}.hidden && !document.querySelector('.pg-stage').hasAttribute('aria-busy')`;
            await tap("document.querySelector('.pg-start')");
            await wait(idle, page + ' tap');
            // A plain start button draws the initial frame without forwarding a tap.
            if (!hasPoster) {
                await tap(preview);
                await wait(idle, page + ' canvas tap');
            }
            assert.equal(await evaluate(`(() => {
                const el = document.getElementById('pg-${element}');
                return el.type === 'checkbox' ? String(el.checked) : el.value;
            })()`), expected);
            if (element === 'mapZoom') {
                const point = await evaluate(`(() => {
                    const r = ${preview}.getBoundingClientRect();
                    return {x:r.x + r.width / 2, y:r.y + r.height / 2};
                })()`);
                await call('Input.dispatchTouchEvent', {type:'touchStart', touchPoints:[point]});
                await call('Input.dispatchTouchEvent', {type:'touchMove', touchPoints:[{x:point.x + 45, y:point.y}]});
                await call('Input.dispatchTouchEvent', {type:'touchEnd', touchPoints:[]});
                await wait("Number(document.querySelector('#pg-longitude').value) < 0", 'Tablet map pan');
                await tap("document.getElementById('pg-mapZoom')");
                await wait("Number(document.querySelector('#pg-mapZoom').value) > 0", 'Tablet map zoom');
            }
            await intact();
            assert.equal(await evaluate('documentationCanvasAudit.webgpu'), 0);
            console.log('Tablet vector: ' + page);
        }

        await open('ui/components/switch', '.pg-start');
        await evaluate(`(() => {
            const load=window.lumytePreviewRuntime;
            window.playgroundSessionOpens=0;
            window.lumytePreviewRuntime=async () => {
                const runtime=await load();
                return {...runtime,drawing:async (...args) => {
                    window.playgroundSessionOpens++;
                    return runtime.drawing(...args);
                }};
            };
        })()`);
        await wait("document.querySelector('.pg-start img')?.naturalWidth === 320", 'Tablet Switch poster');
        assert.match(await evaluate("document.querySelector('.pg-start-label').textContent"), /静止画/u);
        await tap("document.querySelector('.pg-start')");
        const switchIdle="document.querySelector('.pg-stage')?.dataset.previewState === 'running' && !document.querySelector('.pg-stage').hasAttribute('aria-busy')";
        await wait(switchIdle,'Tablet Switch running');
        assert.equal(await evaluate("getComputedStyle(document.querySelector('.pg-start')).display"),'none');
        assert.equal(await evaluate('window.playgroundSessionOpens'),1);
        for(let index=0;index<3;index++) {
            const before=await evaluate("document.querySelector('[name=isOn]').checked");
            await tap("document.querySelector('.pg-stage canvas')");
            await wait(switchIdle+" && document.querySelector('[name=isOn]').checked !== "+before,'Tablet Switch live tap '+index);
            assert.equal(await evaluate('window.playgroundSessionOpens'),1,'Live taps reuse the original session');
        }
        await evaluate(`(() => {
            const canvas=document.querySelector('.pg-stage canvas');
            const bounds=canvas.getBoundingClientRect;
            canvas.getBoundingClientRect=()=>({left:0,top:0,width:0,height:0});
            try {
                canvas.dispatchEvent(new PointerEvent('pointerleave',{pointerId:55,pointerType:'touch',clientX:100,clientY:90}));
            } finally { canvas.getBoundingClientRect=bounds; }
        })()`);
        // A real touch after transient hidden geometry must still use the live session.
        const afterLayout=await evaluate("document.querySelector('[name=isOn]').checked");
        await tap("document.querySelector('.pg-stage canvas')");
        await wait(switchIdle+" && document.querySelector('[name=isOn]').checked !== "+afterLayout,'Tablet Switch after hidden geometry');
        assert.equal(await evaluate('window.playgroundSessionOpens'),1);
        assert.equal(await evaluate("document.querySelector('.pg-status').textContent"),'');
        console.log('Tablet Switch: three live taps reuse one session');

        await open('ui/components/text-box', '.pg-start');
        await evaluate(`(() => {
            const load = window.lumytePreviewRuntime;
            window.editorSessionOpens = 0;
            window.lumytePreviewRuntime = async () => {
                const runtime = await load();
                return {...runtime, drawing: async (...args) => {
                    window.editorSessionOpens++;
                    const session = await runtime.drawing(...args);
                    return {...session, interact: async (...input) => {
                        const json = await session.interact(...input);
                        window.editorTouchState = JSON.parse(json);
                        return json;
                    }};
                }};
            };
        })()`);
        await tap("document.querySelector('.pg-start')");
        await wait(switchIdle, 'Tablet TextBox running');
        const editorCanvas = "document.querySelector('.pg-stage canvas')";
        // The preview centers a 208px editor in the 320px canvas. Tap
        // either end of its text, not the outer canvas margins.
        await tap(editorCanvas, 0.2);
        await wait(switchIdle + " && window.editorTouchState?._editorSelectionActive === '0'", 'Tablet TextBox caret at start');
        await tap(editorCanvas, 0.7);
        await wait(switchIdle + " && Number(window.editorTouchState?._editorSelectionActive) > 0", 'Tablet TextBox caret moves right');
        await tap(editorCanvas, 0.2);
        await wait(switchIdle + " && window.editorTouchState?._editorSelectionActive === '0'", 'Tablet TextBox caret returns left');
        assert.equal(await evaluate('window.editorSessionOpens'), 1, 'Caret taps reuse the live editor');
        assert.equal(await evaluate("document.querySelector('.pg-status').textContent"), '');
        console.log('Tablet TextBox: live taps move the caret left and right');

        await open('animation/player', '#example-player .guide-source');
        await evaluate(`(() => {
            const load = window.lumytePreviewRuntime;
            const gate = new Promise(resolve => { window.finishLoading = resolve; });
            window.loadCount = 0;
            window.lumytePreviewRuntime = async () => {
                window.loadCount++;
                await gate;
                return load();
            };
        })()`);
        await tap(run);
        await wait(`${run}.disabled && window.loadCount === 1`, 'Tablet loading');
        await tap(run);
        await evaluate('window.finishLoading()');
        await wait(ready, 'Tablet player');
        assert.equal(await evaluate('window.loadCount'), 1);
        assert.equal(await evaluate("document.querySelectorAll('.example-inline').length"), 1);
        assert.equal(await evaluate('documentationCanvasAudit.webgpu'), 0);
        await evaluate(`window.savedMotion = ${view}; true`);
        await tap(inside('.timeline button:nth-child(2)'));
        await wait(`${state}.Position > 0 && Number(${inside('svg circle:last-of-type')}.getAttribute('cx')) > 40`, 'Tablet play');
        await tap(run);
        await wait(`!${run}.disabled && ${state}.Position === 0 && !${state}.Playing`, 'Tablet reset');
        assert.ok(await evaluate(`window.savedMotion === ${view}`));
        assert.equal(await evaluate(inside('svg circle[r="32"]') + ".getAttribute('cx')"), '40');
        await tap("document.querySelector('.example-stop')");
        await wait(`!${view} && !${run}.disabled`, 'Tablet stop');
        await tap(run);
        await wait(ready, 'Tablet restart');
        assert.ok(await evaluate(`window.savedMotion !== ${view}`));
        await call('Emulation.setDeviceMetricsOverride', {width:320, height:844, deviceScaleFactor:2, mobile:true});
        await wait(`${view}.clientWidth < 320 && ${view}.scrollWidth <= ${view}.clientWidth`, 'Narrow player');
        await intact();
        console.log('Tablet player: repeated tap, play, reset, stop, restart');

        await call('Emulation.setDeviceMetricsOverride', {width:838, height:1100, deviceScaleFactor:2, mobile:true});
        await open('audio/lessons/mixer', '.audio-lesson .guide-source');
        await tap(run);
        await wait(ready, 'Tablet mixer');
        const tracks = view + '.signalDocumentationState.Audio.Tracks';
        await tap(inside('[data-action="BGM を再生"]'));
        await wait(tracks + "[0].Position > 0", 'Tablet music advances');
        await tap(run);
        await wait(ready + ' && ' + tracks + '[0].Position === 0', 'Tablet music reset');
        await tap("document.querySelector('.example-stop')");
        await wait('!' + view + ' && !' + run + '.disabled', 'Tablet mixer stopped');
        await intact();
        console.log('Tablet mixer: play, reset and close without reloading');

        await open('input/chord', '.input-lesson .guide-source');
        await tap(run);
        await wait(ready, 'Tablet input');
        assert.equal(await evaluate("document.querySelectorAll('.playground, .pg-jump').length"), 0);
        const chord = view + ".signalDocumentationState.Values['認識回数']";
        await tap(inside('[data-action="重ねて押す"]'));
        await wait(chord + " === '1'", 'Tablet input chord');
        await tap(run);
        await wait(chord + " === '0' && !" + run + ".disabled", 'Tablet input reset');
        await tap(inside('[data-key="J"]'));
        await wait(view + ".signalDocumentationState.Log.some(line => line.endsWith('J ↑'))", 'Tablet key release');
        // Two independent pointers must be down together. A pair of click()
        // calls would only test two sequential taps.
        const points = await evaluate(`['J','K'].map((key, id) => {
            const box = ${view}.shadowRoot.querySelector('[data-key="' + key + '"]').getBoundingClientRect();
            return {x:box.left + box.width/2, y:box.top + box.height/2, id:id+1};
        })`);
        await call('Input.dispatchTouchEvent', { type:'touchStart', touchPoints:points });
        await wait(chord + " === '1'", 'Two fingers on J and K');
        await call('Input.dispatchTouchEvent', { type:'touchCancel', touchPoints:[] });
        await wait(view + ".signalDocumentationState.Values['J を押下中'] === 'False'", 'Tablet touch cancel');
        assert.ok(await evaluate(`!${inside('[data-key][aria-pressed=true]')}`));
        await intact();
        console.log('Tablet input: chord, reset, virtual keys, two fingers and cancel');

        await open('signals/overview', '#example-counter .example-header');
        await tap(run);
        await wait(ready, 'Tablet counter');
        await tap(inside('#actions button'));
        await wait(`${view}.signalDocumentationState.Values.count === '1'`, 'Counter increments');
        await tap(run);
        await wait(`${view}.signalDocumentationState.Values.count === '0'`, 'Counter resets');
        await intact();
        console.log('Tablet counter: update and reset');

        await open('graphics/drawing2d/shapes', '#example-rectangle .example-header');
        await tap(run);
        await wait(ready, 'Tablet rectangle');
        await tap("document.querySelector('#example-circle button[data-example-src]')");
        const circle = "document.querySelector('#example-circle .example-inline')";
        await wait(`${circle}?.documentationState?.Frames > 0`, 'Tablet circle');
        await tap(circle + ".shadowRoot.querySelector('canvas')");
        await wait(`${circle}.documentationState.Revision === 1`, 'Tablet circle input');
        await tap("document.querySelector('#example-rectangle .example-stop')");
        await wait("!document.querySelector('#example-rectangle .example-inline')", 'First surface released');
        assert.equal(await evaluate(circle + '.documentationState.Revision'), 1);
        await intact();
        console.log('Tablet drawing: independent graphics sessions');

        if (!process.argv.includes('--capture-previews')) return;
        await open('ui/components/switch', '#example-look-size .example-poster');
        const swatch = "document.querySelector('#example-look-size button[data-example-src]')";
        await tap(swatch);
        await wait(`${view}?.documentationState?.Revision === 1 && !${swatch}.disabled`, 'First touch reaches switch');
        await tap(inside('canvas'));
        await wait(`${state}.Revision === 2`, 'Second touch reaches switch');
        await intact();
        console.log('Tablet swatch: initial and second taps');

        await open('ui/components/switch', '.pg-start img');
        await tap("document.querySelector('.pg-start')");
        await wait("!document.querySelector('.pg-stage canvas').hidden && !document.querySelector('.pg-stage').hasAttribute('aria-busy')", 'Playground touch');
        assert.equal(await evaluate(`document.querySelector('.pg-panel [name="isOn"]').checked`), false);
        await intact();
        await open('ui/components/slider', '.pg-start img');
        await evaluate(`(() => {
            const input = document.querySelector('.pg-panel input[type="number"][aria-label="value を数値で指定"]');
            input.value = '0.25';
            input.dispatchEvent(new Event('change', {bubbles:true}));
        })()`);
        await wait("!document.querySelector('.pg-stage canvas').hidden && document.querySelector('.pg-source code').textContent.includes('0.25')", 'Playground numeric edit');
        await intact();
        console.log('Tablet Playground: poster touch and numeric edit');
    } finally {
        await call('Emulation.setDeviceMetricsOverride', viewport);
        await call('Emulation.setTouchEmulationEnabled', { enabled: false });
    }
}
