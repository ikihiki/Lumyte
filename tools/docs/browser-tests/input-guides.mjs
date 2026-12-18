import assert from 'node:assert/strict';
import { verifySourceCopy } from './copy-source.mjs';

// Check state from Wasm, not just whether a virtual key changed color.
const cases = {
    overview: ['キー', 'J', 'キーを変更'],
    monitor: ['ジャンプ回数', '1', '両方を重ねる'],
    records: ['開始した回数', '1', '同じ更新で押して離す'],
    keyboard: ['押した回数', '1', 'リピート込み'],
    mouse: ['発射位置', '160, 80', '中心で発射'],
    touch: ['接触数', '1', '2 本から 1 本へ'],
    pen: ['補正後', '0.25', '筆圧 50%'],
    gamepad: ['右トリガー', '0.75', '@trigger'],
    actions: ['開始', '2', '順番に押す'],
    threshold: ['発射', 'True', '0.70', '0.50'],
    movement: ['X', '195', '斜めに 0.5 秒'],
    devices: ['決定回数', '1', 'パッドのみ', '@J', '@South'],
    contexts: ['決定', '1', 'メニューを開く', '@J'],
    menu: ['画面', 'ポーズ', '押したまま 1 秒'],
    press: ['認識回数', '1', '1 秒押し続ける'],
    hold: ['認識回数', '1', '499 ms', '500 ms'],
    'multi-tap': ['認識回数', '1', '200 ms 間隔', '400 ms 間隔'],
    chord: ['認識回数', '1', '交互に押す', 'K と L を切り替え', '重ねて押す'],
    sequence: ['認識回数', '1', 'K → J', 'J → K'],
    buffer: ['着地時の判定', 'ジャンプ', '199 ms 前に押す', '着地'],
    correction: ['補正後 (X, Y)', '0.50, 0.00', '右へ 60%'],
    smoothing: ['出力 X', '0.632', '右へ倒す', '100 ms 進める'],
    'virtual-stick': ['スワイプ', '1', '100 px スワイプ'],
    gestures: ['回転 / π', '0.50', '90 度回す'],
    rebind: ['ジャンプ', '1', '変更開始', '@J', '確定', '@J'],
    conflicts: ['変更案の J', 'jump / attack', 'J を候補にする', '共有'],
    settings: ['編集中', 'J', 'J に編集', 'JSON に保存', '初期値に戻す', '読み直す'],
    replay: ['前回の認識回数', '1', '200 ms 間隔を記録', '再生'],
    diagnostics: ['3 · 長押し成立', '1', '短く押す', '長く押す', '操作を無効にする', '長く押す'],
};

export async function verifyInputGuides({origin, call, evaluate, wait}) {
    const base = origin + '/guides/input/';
    const go = async slug => {
        const url = base + slug + '/';
        await call('Page.navigate', {url});
        await wait("document.readyState === 'complete' && document.querySelector('.input-lesson .guide-source')", slug, url);
    };
    const run = "document.querySelector('.example button[data-example-src]')";
    const frame = "document.querySelector('.example iframe')";
    const view = frame + '.contentWindow';
    const doc = frame + '.contentDocument';
    const values = view + '.signalDocumentationState.Values';
    const source = "document.querySelector('.guide-source code').textContent";
    const {identifier} = await call('Page.addScriptToEvaluateOnNewDocument', {source:
        "Object.defineProperty(navigator,'gpu',{value:undefined,configurable:true})"});
    try {
        await call('Page.navigate', {url:base});
        await wait("document.readyState==='complete' && document.querySelector('article li a')", 'input index', base);
        const links = await evaluate("Array.from(document.querySelectorAll('article li a'), a => a.pathname.split('/')[3])");
        assert.deepEqual(links, Object.keys(cases));
        await evaluate(`(() => {
            const filter = document.querySelector('article input[type=search]');
            filter.value = 'RecognitionKind.Hold';
            filter.dispatchEvent(new Event('input'));
        })()`);
        assert.deepEqual(await evaluate("Array.from(document.querySelectorAll('.drawing-grid li:not([hidden]) a'), a => a.pathname)"),
            ['/guides/input/hold/index.html']);
        for (const [slug, [key, expected, ...steps]] of Object.entries(cases)) {
            await go(slug);
            assert.equal(await evaluate("document.querySelectorAll('.example').length"), 1, slug);
            assert.equal(await evaluate("document.querySelectorAll('.lesson-hint, .lesson-answer').length"), 2, slug);
            await evaluate(run + '.click()');
            await wait(`${frame}?.contentWindow?.signalDocumentationState && !${run}.disabled`, 'run ' + slug);
            assert.ok(await evaluate(`!navigator.gpu && !${view}.navigator.gpu && !${doc}.querySelector('canvas')`));
            assert.equal(await evaluate("document.querySelectorAll('.playground, .pg-jump').length"), 0, slug + ' must not load widget Controls');
            const initial = await evaluate(values);
            for (const step of steps) {
                const command = step === '@trigger'
                    ? "const slider = d.querySelector('input'); slider.value='0.75'; slider.dispatchEvent(new Event('input'));"
                    : step.startsWith('@') ? `d.querySelector('[data-key="${step.slice(1)}"]').click();`
                    : `d.querySelector('[data-action="${step}"]').click();`;
                await evaluate(`(async () => { const d = ${doc}; ${command} await ${view}.documentationPending; })()`);
            }
            assert.equal((await evaluate(values))[key], expected, slug);
            if (slug === 'threshold') assert.equal(await evaluate(doc + ".querySelector('input').value"), '0.5');
            if (slug === 'correction') assert.equal(await evaluate(doc + ".querySelector('.input-field i').style.left"), '80%');
            if (slug === 'pen') assert.equal(await evaluate(doc + ".querySelector('.input-pen').style.getPropertyValue('--line-width')"), '3px');
            const range = await evaluate(view + '.signalDocumentationState.Range');
            if (range) {
                await evaluate("document.querySelector('.guide-source summary').click()");
                const before = await evaluate(source);
                if (slug === 'chord') assert.ok(before.includes('bool useL = true;'));
                const changed = range.Value === range.Min ? range.Max : range.Min;
                await evaluate(`(async () => {
                    const slider = ${doc}.querySelector('input[aria-label="${range.Label}"]');
                    slider.value = ${changed};
                    slider.dispatchEvent(new Event('input'));
                    await ${view}.documentationPending;
                })()`);
                assert.equal(await evaluate(view + '.signalDocumentationState.Range.Value'), changed, slug);
                const updated = await evaluate(source);
                assert.notEqual(updated, before, slug);
                assert.equal(updated, before.replace('int ' + range.Name + ' = ' + range.Value + ';',
                    'int ' + range.Name + ' = ' + changed + ';'), slug);
                if (slug === 'chord') await verifySourceCopy({ call, evaluate, wait });
            }
            await evaluate(run + '.click()');
            await wait('!' + run + '.disabled', 'reset ' + slug);
            assert.deepEqual(await evaluate(values), initial, slug);
            if (range) assert.ok((await evaluate(source)).includes('int ' + range.Name + ' = ' + range.Value + ';'), slug);
            if (slug === 'chord') assert.ok((await evaluate(source)).includes('bool useL = false;'));
            if (slug === 'monitor') {
                await evaluate(doc + ".querySelector('.input-pad').focus()");
                for (const code of ['D', 'J', 'K']) {
                    await call('Input.dispatchKeyEvent', {type:'keyDown', key:code.toLowerCase(), code:'Key' + code, windowsVirtualKeyCode:code.charCodeAt(0)});
                }
                await wait(values + ".dash === '1'", 'monitor running jump');
                const combined = await evaluate(values);
                assert.equal(combined['移動 (X, Y)'], '1, 0');
                assert.equal(combined.jump, '1');
                assert.equal(combined['ジャンプ回数'], '1');
                for (const code of ['K', 'J', 'D']) {
                    await call('Input.dispatchKeyEvent', {type:'keyUp', key:code.toLowerCase(), code:'Key' + code, windowsVirtualKeyCode:code.charCodeAt(0)});
                }
                await wait(values + "['移動 (X, Y)'] === '0, 0'", 'monitor release');
                assert.equal((await evaluate(values)).jump, '0');
            }
            if (slug === 'gamepad') {
                const connect = doc + ".querySelector('.input-keys button:not([data-key])')";
                assert.equal(await evaluate(connect + '.textContent'), '実機を使う');
                await evaluate(`(() => {
                    const w = ${view};
                    w.sampled = false;
                    const buttons = Array.from({length:10}, () => ({pressed:false, value:0}));
                    buttons[0].pressed = true;
                    buttons[7].value = 0.8;
                    w.devices = [{mapping:'standard', connected:true, axes:[0.5, -1], buttons}];
                    Object.defineProperty(w.navigator, 'getGamepads', {value:() => {
                        w.sampled = true;
                        return w.devices;
                    }});
                })()`);
                assert.equal(await evaluate(view + '.sampled'), false);
                await evaluate(connect + '.click()');
                await wait(`${values}['右トリガー'] === '0.80'`, 'gamepad poll');
                assert.equal((await evaluate(values))['左スティック'], '0.50, -1.00');
                assert.equal((await evaluate(values))['決定'], 'True');
                await evaluate(view + '.devices = []');
                await wait(`${values}['決定'] === 'False'`, 'gamepad unplug');
                assert.deepEqual(await evaluate(values), initial);
            }
            if (slug === 'hold') {
                await evaluate(doc + ".querySelector('.input-pad').focus()");
                const event = {key:'j',code:'KeyJ',windowsVirtualKeyCode:74};
                await call('Input.dispatchKeyEvent',{type:'keyDown', ...event});
                await wait(values + "['認識回数'] === '1'", 'clock advances while key is held');
                assert.equal((await evaluate(values))['J を押下中'], 'True');
                await call('Input.dispatchKeyEvent',{type:'keyUp', ...event});
                await wait(values + "['J を押下中'] === 'False'", 'hold release');
            }
            if (slug === 'keyboard') {
                await evaluate(doc + ".querySelector('.input-pad').focus()");
                const event = {key:'j',code:'KeyJ',windowsVirtualKeyCode:74};
                await call('Input.dispatchKeyEvent',{type:'keyDown', ...event});
                await wait(`${values}['押している'] === 'True'`, 'key down');
                await evaluate(doc + ".querySelector('.input-pad').blur()");
                await wait(`${values}['押している'] === 'False'`, 'cancel on blur');
                await call('Input.dispatchKeyEvent',{type:'keyUp', ...event});
            }
            console.log('Input OK:', slug);
        }
    } finally {
        await call('Page.removeScriptToEvaluateOnNewDocument', {identifier});
    }
}
