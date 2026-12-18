import assert from 'node:assert/strict';
import { verifySourceCopy } from './copy-source.mjs';

// Exercise the published C# examples and native AudioBufferSourceNodes.
// The headless test observes the audio graph, not the user's speakers.
const lessons = {
    first: ['コインを拾う'], clips: ['前半', '後半', 'A を止める'],
    pcm: ['24 kHz'], stereo: ['左右を確認'], wave: ['WAVE を再生'],
    transport: ['再生', '一時停止'], seek: ['再生', '一時停止'], loop: ['再生', '今回で終わる'],
    endpoint: ['再生', '終端へ'], snapshot: ['再生して比較'],
    gain: ['再生'], mixer: ['BGM を再生', 'コイン'], overlap: ['A を再生', 'B を再生'],
    pool: ['鳴らす', '鳴らす', '鳴らす'], crossfade: ['2 曲を開始'],
    game: ['BGM を再生', 'メニューを開く', '決定音', 'ゲームに戻る'],
};

export async function verifyAudioGuides({origin, call, evaluate, wait}) {
    const base = origin + '/guides/audio/';
    const run = "document.querySelector('.audio-lesson button[data-example-src]')";
    const view = "document.querySelector('.audio-lesson iframe')?.contentWindow";
    const state = view + '?.signalDocumentationState';
    const source = "document.querySelector('.guide-source code').textContent";
    const {identifier} = await call('Page.addScriptToEvaluateOnNewDocument', {source:`
        Object.defineProperty(navigator, 'gpu', {value:undefined, configurable:true});
        window.starts = 0; window.closes = 0;
        const start = AudioBufferSourceNode.prototype.start;
        AudioBufferSourceNode.prototype.start = function(...args) {
            window.starts++;
            return Reflect.apply(start, this, args);
        };
        const close = AudioContext.prototype.close;
        AudioContext.prototype.close = function(...args) {
            window.closes++;
            return Reflect.apply(close, this, args);
        };
    `});
    try {
        await call('Page.navigate', {url:base});
        await wait("document.readyState==='complete' && document.querySelector('article input[type=search]')", 'audio catalog', base);
        await evaluate(`(() => {
            const filter = document.querySelector('article input[type=search]');
            filter.value = 'SetBusGain';
            filter.dispatchEvent(new Event('input'));
        })()`);
        assert.deepEqual(await evaluate("Array.from(document.querySelectorAll('.drawing-grid li:not([hidden]) a'), a=>a.pathname)"),
            ['/guides/audio/lessons/mixer/index.html']);
        for (const [name, actions] of Object.entries(lessons)) {
            const url = base + 'lessons/' + name + '/';
            await call('Page.navigate', {url});
            await wait(`document.readyState==='complete' && ${run}`, name, url);
            assert.equal(await evaluate("document.querySelectorAll('.example').length"), 1);
            assert.equal(await evaluate("document.querySelectorAll('.lesson-answer, .lesson-hint').length"), 2);
            await evaluate(run + '.click()');
            await wait(`!${run}.disabled && ${state}?.Audio`, name + ' ready');
            const initial = await evaluate(state + '.Audio');
            assert.ok(initial.Tracks.every(t => t.State === 'Stopped'));
            assert.equal(await evaluate('window.starts'), 0, 'No autoplay: ' + name);
            assert.equal(await evaluate("document.querySelectorAll('.playground, .pg-jump').length"), 0);
            const original = await evaluate(source);
            async function press(action) {
                const {exceptionDetails} = await call('Runtime.evaluate', {userGesture:true, awaitPromise:true, expression:`(async () => {
                    const frame = ${view};
                    frame.document.querySelector('[data-action="${action}"]').click();
                    await frame.documentationPending;
                })()`});
                assert.ok(!exceptionDetails, name + ': ' + action);
            }
            for (const action of actions) await press(action);
            assert.ok(await evaluate('window.starts > 0'), name + ' must start a Web Audio source');
            for (const setting of initial.Settings) {
                const value = setting.Name === 'music' ? 25 : setting.Max / 2;
                await evaluate(`(() => {
                    const input = ${view}.document.querySelector('input[data-name="${setting.Name}"]');
                    input.value = ${value};
                    input.dispatchEvent(new Event('input'));
                })()`);
                assert.ok((await evaluate(source)).includes(`int ${setting.Name} = ${value};`), name + ' code');
            }
            const {Audio:{Tracks:tracks}, Values:values} = await evaluate(state);
            switch (name) {
                case 'first':
                    await wait(state + ".Audio.Tracks[0].State === 'Completed'", 'natural completion');
                    assert.equal(await evaluate(state + '.Audio.Tracks[0].Position'), 17280);
                    await press('コインを拾う');
                    assert.equal(await evaluate('window.starts'), 2, 'Replay after natural completion');
                    break;
                case 'clips': assert.deepEqual(tracks.map(t=>t.State), ['Stopped','Playing']); break;
                case 'pcm': assert.equal(tracks[1].Frames / tracks[1].Rate, 2); break;
                case 'stereo': assert.equal(tracks[0].Frames, 72000); break;
                case 'wave': assert.equal(values['ファイル'], '34604 B'); break;
                case 'transport':
                    assert.equal(tracks[0].State, 'Paused');
                    await press('再生');
                    await wait(state + '.Audio.Tracks[0].Position > 0', 'advance after resume');
                    await press('止める');
                    assert.equal(await evaluate(state + '.Audio.Tracks[0].Position'), 0);
                    break;
                case 'seek':
                    assert.equal(tracks[0].State, 'Paused');
                    assert.equal(tracks[0].Position, 96000);
                    break;
                case 'loop': assert.equal(tracks[0].Loop, false); break;
                case 'endpoint': assert.equal(tracks[0].State, 'Completed'); break;
                case 'snapshot': assert.deepEqual(Object.values(values), ['Stopped','Playing']); break;
                case 'gain': assert.equal(tracks[0].Gain, 0.5); break;
                case 'mixer':
                    assert.equal(values['BGM の実効倍率'], '0.125');
                    assert.equal(values['コインの実効倍率'], '0.25');
                    await evaluate("document.querySelector('.guide-source summary').click()");
                    await verifySourceCopy({call, evaluate, wait});
                    break;
                case 'overlap': assert.ok(tracks.every(t => t.State === 'Playing')); break;
                case 'pool': assert.equal(values['割り当て'], 'A → B → A'); break;
                case 'crossfade':
                    assert.deepEqual(tracks.map(t=>t.Gain), [0.5,0.5]);
                    assert.ok(tracks.every(t => t.State === 'Playing'));
                    // Model a hidden document without backgrounding the test driver.
                    await evaluate(`(() => {
                        const doc = ${view}.document;
                        Object.defineProperty(doc, 'hidden', {value:true, configurable:true});
                        doc.dispatchEvent(new Event('visibilitychange'));
                        delete doc.hidden;
                    })()`);
                    assert.ok(await evaluate(state + ".Audio.Tracks.every(t => t.State === 'Stopped')"));
                    break;
                case 'game': assert.equal(tracks[0].State, 'Playing'); assert.equal(values['画面'], 'ゲーム'); break;
                default: assert.fail(name);
            }
            await evaluate(run + '.click()');
            await wait(`!${run}.disabled && window.closes === 1`, 'release on reset ' + name);
            assert.deepEqual(await evaluate(state + '.Audio.Tracks'), initial.Tracks, name);
            assert.equal(await evaluate(source), original, name + ' restore code');
            await evaluate("document.querySelector('.example-stop').click()");
            await wait(`!${view} && window.closes === 2`, 'release on stop ' + name);
            console.log('Audio: ' + name);
        }
    } finally {
        await call('Page.removeScriptToEvaluateOnNewDocument', {identifier});
    }
}
