import assert from 'node:assert/strict';
import { spawn } from 'node:child_process';
import { readFile, writeFile, mkdir, mkdtemp, rm } from 'node:fs/promises';
import { createServer } from 'node:http';
import { resolve, join, extname, sep } from 'node:path';
import { tmpdir } from 'node:os';
import { setTimeout as delay } from 'node:timers/promises';
import { PNG } from 'pngjs';
import { auditEntry, compareThemes } from './gallery-audit.mjs';
import { browserGpuArguments, installBrowserGpuAudit, verifySoftwareWebGpu } from '../../graphics/browser-gpu.mjs';

const root = resolve(process.argv[2] || 'artifacts/component-gallery-browser/wwwroot');
const output = resolve(process.argv[3] || 'artifacts/real-component-gallery');
assert.ok(root !== output && !root.startsWith(output + sep), 'Evidence output must not contain the app root.');
await mkdir(output, {recursive:true});
for (const file of ['all-components-light.png','all-components-dark.png','evidence.json']) {
    await rm(join(output,file),{force:true});
}
const entries = JSON.parse(await readFile(join(root, 'gallery-catalog.json'), 'utf8'));
assert.equal(entries.length, 58);
assert.equal(new Set(entries.map(entry => entry.slug)).size, 58);
const catalog = await readFile('docs/features/ui/components.md', 'utf8');
const expected = [...catalog.matchAll(/^- \[[^\]]+\]\((?:components\/)?([^/)]+)\.md\)/gm)].map(match => match[1]).sort();
assert.deepEqual(entries.map(entry => entry.slug).sort(), expected);
const types = {'.html':'text/html','.js':'text/javascript','.css':'text/css','.json':'application/json','.wasm':'application/wasm','.png':'image/png'};
const server = createServer(async (req,res) => {
    try {
        const url = new URL(req.url, 'http://localhost');
        const file = resolve(root, '.' + decodeURIComponent(url.pathname === '/' ? '/component-gallery.html' : url.pathname));
        if (!file.startsWith(root + sep)) return res.writeHead(403).end();
        const data = await readFile(file);
        res.writeHead(200, {'Content-Type':types[extname(file)] || 'application/octet-stream','Cache-Control':'no-store'}).end(data);
    } catch { res.writeHead(404).end(); }
});
await new Promise(resolve => server.listen(0,'127.0.0.1',resolve));
const origin = 'http://127.0.0.1:' + server.address().port;
const profile = await mkdtemp(join(tmpdir(),'lumyte-gallery-'));
let socket, browser;
try {
    browser = spawn(process.env.CHROME || '/usr/bin/google-chrome', [
        '--headless','--enable-gpu','--ignore-gpu-blocklist','--no-sandbox','--disable-dev-shm-usage',
        ...browserGpuArguments().filter(value => value !== '--disable-vulkan-surface'),
        '--remote-debugging-port=0','--user-data-dir=' + profile,'about:blank',
    ],{stdio:['ignore','ignore','pipe']});
    let log = '';
    browser.stderr.on('data',data => { log=(log+data).slice(-64000); });
    const deadline=Date.now()+30000; let port;
    while (!port && Date.now()<deadline) { port=/DevTools listening on ws:\/\/127\.0\.0\.1:(\d+)/u.exec(log)?.[1]; if(!port) await delay(100); }
    assert.ok(port,log);
    const tabs=await(await fetch('http://127.0.0.1:'+port+'/json/list')).json();
    socket=new WebSocket(tabs.find(tab=>tab.type==='page').webSocketDebuggerUrl);
    await new Promise((resolve,reject)=>{socket.addEventListener('open',resolve,{once:true});socket.addEventListener('error',reject,{once:true});});
    let id=0; const pending=new Map(); const errors=[];
    socket.addEventListener('message',event=>{
        const data=JSON.parse(event.data);
        if(data.id){const request=pending.get(data.id);pending.delete(data.id);data.error?request?.reject(new Error(JSON.stringify(data.error))):request?.resolve(data.result);}
        if(data.method==='Runtime.exceptionThrown') errors.push(data.params.exceptionDetails.exception?.description || data.params.exceptionDetails.text);
    });
    async function call(method,params={}) {
        const requestId=++id;
        return new Promise((resolve,reject)=>{
            const timer=setTimeout(()=>{pending.delete(requestId);reject(new Error('CDP timeout '+method));},180000);
            pending.set(requestId,{resolve:data=>{clearTimeout(timer);resolve(data);},reject:error=>{clearTimeout(timer);reject(error);}});
            socket.send(JSON.stringify({id:requestId,method,params}));
        });
    }
    async function evaluate(expression){
        const result=await call('Runtime.evaluate',{expression,awaitPromise:true,returnByValue:true});
        if(result.exceptionDetails)throw new Error(result.exceptionDetails.exception?.description || result.exceptionDetails.text);
        return result.result.value;
    }
    await call('Page.enable');await call('Runtime.enable');
    await call('Page.addScriptToEvaluateOnNewDocument',{source:'(' + installBrowserGpuAudit.toString() + ')();'});
    await call('Emulation.setDeviceMetricsOverride',{width:2400,height:1100,deviceScaleFactor:1,mobile:false});
    const evidence=[]; const audited=[];
    for(const theme of ['light','dark']) {
        await call('Page.navigate',{url:origin+'/component-gallery.html?theme='+theme});
        const until=Date.now()+60000;
        while(!await evaluate('Boolean(window.componentGallery)')){assert.ok(Date.now()<until,'Gallery did not load: '+errors.join('\n'));await delay(100);}
        await evaluate("document.body.classList.add('capturing')");
        const folder=join(root,'gallery-previews',theme);await mkdir(folder,{recursive:true});
        for(const [index,entry] of entries.entries()){
            const state=await evaluate('window.componentGallery.open('+JSON.stringify(entry.slug)+')');
            assert.equal(state.slug,entry.slug);
            const capture=await call('Page.captureScreenshot',{format:'png',fromSurface:true,clip:{x:0,y:0,width:320,height:180,scale:1}});
            const bytes=Buffer.from(capture.data,'base64');
            const png=PNG.sync.read(bytes);assert.deepEqual([png.width,png.height],[320,180]);
            const colors=new Set();
            for(let at=0;at<png.data.length;at+=4)colors.add(png.data.readUInt32LE(at));
            assert.ok(colors.size>1,'Blank component capture: '+theme+'/'+entry.slug);
            await writeFile(join(folder,entry.slug+'.png'),bytes);
            evidence.push({theme,slug:entry.slug,vector:state.vector,colors:colors.size,note:entry.note});
            if(process.argv.includes('--audit')) {
                const folder=join(output,'states',theme,entry.slug);await mkdir(folder,{recursive:true});
                const audit=await auditEntry({
                    entry,opened:state,theme,evaluate,
                    capture:async name=>{
                        const shot=await call('Page.captureScreenshot',{format:'png',fromSurface:true,clip:{x:0,y:0,width:320,height:180,scale:1}});
                        const bytes=Buffer.from(shot.data,'base64');
                        await writeFile(join(folder,name+'.png'),bytes);return bytes;
                    },
                });
                audited.push(audit);
                await writeFile(join(output,'audit-partial.json'),JSON.stringify(audited,null,2));
                console.log('Audited '+theme+' '+entry.slug+': '+audit.states.join(','));
            }
            if(entry.slug==='switch') {
                await evaluate('window.componentGallery.open('+JSON.stringify(entry.slug)+')');
                const down={kind:'pointer',phase:'Down',id:1,device:'Mouse',x:160,y:90};
                const up={...down,phase:'Up'};
                await evaluate('window.componentGallery.input('+JSON.stringify(down)+')');
                const state=JSON.parse(await evaluate('window.componentGallery.input('+JSON.stringify(up)+')'));
                assert.equal(state.isOn,'false','The real Switch must toggle through the gallery input path.');
                console.log(theme+' Switch pointer input verified');
            }
            console.log(theme+' '+(index+1)+'/58 '+entry.slug+' '+colors.size+' colors');
        }
        await evaluate("window.componentGallery.close().then(()=>{document.body.classList.remove('capturing');for(const img of document.querySelectorAll('.card img')){img.src=img.src+'?captured=1';}})");
        await evaluate("Promise.all(Array.from(document.querySelectorAll('.card img'),img=>img.decode()))");
        const height=await evaluate('Math.ceil(document.documentElement.scrollHeight)');
        const sheet=await call('Page.captureScreenshot',{format:'png',fromSurface:true,captureBeyondViewport:true,clip:{x:0,y:0,width:2400,height,scale:1}});
        await writeFile(join(output,'all-components-'+theme+'.png'),Buffer.from(sheet.data,'base64'));
        assert.equal(await evaluate('document.querySelectorAll(".card").length'),58);
        const gpu=await evaluate('window.__lumyteBrowserGpuAudit');
        verifySoftwareWebGpu(gpu);
        await writeFile(join(output,'gpu-'+theme+'.json'),JSON.stringify(gpu,null,2));
        if(process.argv.includes('--audit')) {
            await call('Emulation.setDeviceMetricsOverride',{width:1072,height:1000,deviceScaleFactor:1,mobile:false});
            await evaluate(`(() => {
                const order=['text-box','numeric-box','password-box','autocomplete','date-picker','time-picker','text-area'];
                const cards=order.map(slug=>document.querySelector('.card[data-slug="'+slug+'"]'));
                const grid=document.createElement('div');grid.className='grid';grid.style.gridTemplateColumns='repeat(3,320px)';
                grid.append(...cards);document.querySelector('main').replaceChildren(grid);
                document.querySelector('h1').textContent='LUMYTE / INPUT SPACING';
                document.querySelector('header p').textContent='左右10・上下6の内側余白 / 一行は上下中央 / 複数行は上揃え';
                document.querySelector('header .note').textContent='実C#部品の描画キャプチャ / '+window.componentGallery.theme;
                document.querySelector('nav').hidden=true;
            })()`);
            const detailHeight=await evaluate('Math.ceil(document.documentElement.scrollHeight)');
            const detail=await call('Page.captureScreenshot',{format:'png',fromSurface:true,captureBeyondViewport:true,clip:{x:0,y:0,width:1072,height:detailHeight,scale:1}});
            await writeFile(join(output,'input-components-'+theme+'.png'),Buffer.from(detail.data,'base64'));
            await call('Emulation.setDeviceMetricsOverride',{width:2400,height:1100,deviceScaleFactor:1,mobile:false});
        }
        assert.equal(errors.length,0,errors.join('\n'));
    }
    await writeFile(join(output,'evidence.json'),JSON.stringify(evidence,null,2));
    assert.equal(evidence.length,116);
    if(process.argv.includes('--audit')) {
        assert.equal(audited.length,116);
        const results=[];
        for(const entry of entries) {
            const pair=audited.filter(row=>row.slug===entry.slug);
            assert.equal(pair.length,2);
            const light=await readFile(join(root,'gallery-previews/light',entry.slug+'.png'));
            const dark=await readFile(join(root,'gallery-previews/dark',entry.slug+'.png'));
            results.push({...entry,themeDiff:compareThemes(light,dark),checks:pair,status:entry.slug==='web-view'?'limited-cef-unconnected':entry.slug==='map-view'?'limited-offline-vector-fixture':'verified-gallery-scope'});
        }
        await writeFile(join(output,'audit.json'),JSON.stringify(results,null,2));
        const lines=['# 全58部品の実描画・テーマ監査','',
            '検証範囲：実C#部品の識別、両テーマの描画、有限レイアウト、実要素への無効・非表示状態反映。該当部品は選択・ホバー・押下・入力フォーカスも確認。','',
            'WebViewは未接続の配置のみ。CEFの実ページ描画は未検証。MapViewはオフラインのC#ベクター見本。通常の入力ホスト／IMEやオンラインタイルの検証ではない。',''];
        for(const [index,row] of results.entries()) {
            lines.push('## '+(index+1)+'. '+row.name, '', '- 判定: '+row.status,
                '- テーマ間の内容画素変化: '+row.themeDiff.changedContentPixels+' / '+row.themeDiff.contentPixels);
            for(const check of row.checks)lines.push('- '+check.theme+': '+check.states.join(' / '));
            for(const limit of new Set(row.checks.flatMap(check=>check.limits)))lines.push('- 制限: '+limit);
            lines.push('');
        }
        await writeFile(join(output,'audit.md'),lines.join('\n'));
        console.log('Audited all 58 catalog entries in both themes; CEF limitation is explicit.');
    }
    console.log('Verified 116 real component captures; both contact sheets saved to '+output);
} finally {
    socket?.close();browser?.kill();server.close();
    await rm(profile,{recursive:true,force:true,maxRetries:5,retryDelay:100});
}
