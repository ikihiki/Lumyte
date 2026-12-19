import assert from 'node:assert/strict';
import { writeFile } from 'node:fs/promises';
import { join } from 'node:path';

// Exercise generated Controls through the actual Browser input bridge and C# chart.
export async function verifyChartPlaygrounds({call, evaluate, wait, origin, output}) {
    for (const slug of ['line-chart','scatter-chart']) {
        await call('Page.navigate', {url:origin + '/guides/ui/components/' + slug + '/'});
        await wait(`location.pathname === '/guides/ui/components/${slug}/' && document.readyState === 'complete' && document.querySelector('.playground > button, .pg-stage')`, slug + ' playground');
        await evaluate("document.querySelector('.playground > button')?.click()");
        await wait("document.querySelector('.pg-editor [name=navigation]')", slug + ' optional settings');
        assert.equal(await evaluate("document.querySelector('.pg-editor [name=navigation]').checked"), false);
        await evaluate("document.querySelector('.pg-editor [name=navigation]').click()");
        const idle = "!document.querySelector('.pg-stage').hasAttribute('aria-busy')";
        await wait(idle + " && !document.querySelector('.pg-stage canvas').hidden", slug + ' running');
        await evaluate("document.querySelector('.pg-stage canvas').scrollIntoView({block:'center',behavior:'instant'})");
        assert.match(await evaluate("document.querySelector('.pg-source code').textContent"), /navigation: new ChartNavigation\(panAxes: ChartNavigationAxes.Both/);
        async function field(name,value) {
            await evaluate(`(() => { const input = document.querySelector('.pg-editor [name="${name}"]'); input.value = ${JSON.stringify(value)}; input.dispatchEvent(new Event('change')); })()`);
            await wait(idle, slug + ' configuration');
        }
        async function point(x,y) {
            return evaluate(`(() => { const r = document.querySelector('.pg-stage canvas').getBoundingClientRect(); return {x:r.left+r.width*${x}/320,y:r.top+r.height*${y}/180}; })()`);
        }
        async function range() {
            const text = await evaluate("document.querySelector('.pg-events').textContent");
            const values = [...text.matchAll(/(?:MinimumX|MaximumX|MinimumY|MaximumY) = ([^,}]+)/gu)].map(match => Number(match[1]));
            assert.equal(values.length,4,text);
            assert.ok(values.every(Number.isFinite),text);
            return values;
        }
        async function wheel() {
            const at = await point(160,90);
            assert.equal(await evaluate(`document.elementFromPoint(${at.x},${at.y}) === document.querySelector('.pg-stage canvas')`),true,slug + ' wheel target');
            await call('Input.dispatchMouseEvent',{type:'mouseWheel',...at,deltaX:0,deltaY:-120});
            await wait(idle + " && document.querySelector('.pg-events').textContent.includes('onViewportChanged')",slug + ' wheel');
            return range();
        }
        await field('navigation.zoomAxes','X');
        await field('navigation.panAxes','X');
        const zoomed = await wheel();
        const at = await point(130,90), to = await point(180,90);
        await call('Input.dispatchMouseEvent',{type:'mousePressed',...at,button:'left',buttons:1,clickCount:1});
        await call('Input.dispatchMouseEvent',{type:'mouseMoved',...to,button:'left',buttons:1});
        await call('Input.dispatchMouseEvent',{type:'mouseReleased',...to,button:'left',buttons:0,clickCount:1});
        await wait(idle,slug + ' drag');
        const panned = await range();
        assert.ok(panned[0] < zoomed[0],slug + ' native mouse pan');
        assert.equal(panned[2],zoomed[2],slug + ' X-only Y minimum');
        assert.equal(panned[3],zoomed[3],slug + ' X-only Y maximum');
        const left = await point(115,90), right = await point(205,90);
        const touch = (id,point) => ({id,...point,radiusX:2,radiusY:2,force:1});
        await call('Input.dispatchTouchEvent',{type:'touchStart',touchPoints:[touch(11,left)]});
        await call('Input.dispatchTouchEvent',{type:'touchStart',touchPoints:[touch(11,left),touch(22,right)]});
        await call('Input.dispatchTouchEvent',{type:'touchMove',touchPoints:[touch(11,await point(85,90)),touch(22,await point(235,90))]});
        await call('Input.dispatchTouchEvent',{type:'touchEnd',touchPoints:[]});
        await wait(idle,slug + ' pinch');
        const pinched = await range();
        assert.ok(pinched[1]-pinched[0] < panned[1]-panned[0],slug + ' native pinch zoom');
        assert.equal(pinched[2],panned[2],slug + ' pinch axis mask');
        const screenshot = await call('Page.captureScreenshot',{format:'png',fromSurface:true});
        await writeFile(join(output,slug + '-playground-navigation.png'),Buffer.from(screenshot.data,'base64'));
        await evaluate("document.querySelector('.pg-bar button').focus()");
        await wait(idle,slug + ' focus lost');
        await evaluate("Array.from(document.querySelectorAll('.pg-bar button')).find(b => b.textContent.includes('表示範囲を戻す')).click()");
        await wait(idle + " && !document.querySelector('.pg-events').textContent",slug + ' reset range');
        assert.equal(await evaluate("document.querySelector('.pg-editor [name=\"navigation.panAxes\"]').value"),'X');
        await evaluate("document.querySelector('.pg-stage canvas').scrollIntoView({block:'center',behavior:'instant'})");
        const resetZoom = await wheel();
        assert.deepEqual(resetZoom,zoomed,slug + ' reset preserved settings and restored initial range');
        await evaluate("document.querySelector('.pg-reset').click()");
        await wait(idle,slug + ' reset all');
        assert.equal(await evaluate("document.querySelector('.pg-editor [name=navigation]').checked"),false);
        assert.ok(!(await evaluate("document.querySelector('.pg-source code').textContent")).includes('new ChartNavigation'));
    }
}
