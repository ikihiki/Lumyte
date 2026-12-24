import { loadRuntime } from './preview-runtime.js';
const theme = new URLSearchParams(location.search).get('theme') === 'dark' ? 'dark' : 'light';
document.documentElement.dataset.theme = theme;
const entries = await (await fetch('./gallery-catalog.json')).json();
if (entries.length !== 58 || new Set(entries.map(entry => entry.slug)).size !== 58) throw new Error('Expected all 58 catalog components exactly once.');
let definition, settings, acceptsRaw = false;
let session, runtime, canvas = document.querySelector('canvas');
let serial = Promise.resolve();
async function select(entry) {
    runtime ??= await loadRuntime();
    definition = runtime.controls(entry.key);
    settings = Object.fromEntries(definition.Fields.map(field => [field.Name, field.Initial]));
    const nextCanvas = document.createElement('canvas');
    nextCanvas.width = 320; nextCanvas.height = 180;
    canvas.replaceWith(nextCanvas); canvas = nextCanvas;
    nextCanvas.tabIndex = 0;
    const send = data => {
        serial = serial.then(() => {
            if (acceptsRaw) return session?.interact(JSON.stringify(data), 320, 180);
            if (data.kind === 'pointer' && data.phase === 'Up') return session?.play('', data.x, data.y, 320, 180);
        })
            .catch(error => { document.querySelector('#status').textContent = String(error); });
    };
    for (const [event, phase] of [['pointerdown','Down'],['pointermove','Move'],['pointerup','Up'],['pointercancel','Cancel']]) {
        nextCanvas.addEventListener(event, pointer => {
            if (phase === 'Down') { nextCanvas.focus(); nextCanvas.setPointerCapture(pointer.pointerId); }
            const box = nextCanvas.getBoundingClientRect();
            send({kind:'pointer',phase,id:pointer.pointerId,device:pointer.pointerType === 'touch' ? 'Touch' : pointer.pointerType === 'pen' ? 'Pen' : 'Mouse',
                x:(pointer.clientX-box.left)*320/box.width,y:(pointer.clientY-box.top)*180/box.height});
        });
    }
    nextCanvas.addEventListener('wheel', event => {
        event.preventDefault(); const box=nextCanvas.getBoundingClientRect();
        send({kind:'wheel',x:(event.clientX-box.left)*320/box.width,y:(event.clientY-box.top)*180/box.height,dx:event.deltaX,dy:event.deltaY});
    },{passive:false});
    const keys={ArrowUp:'ArrowUp',ArrowDown:'ArrowDown',ArrowLeft:'ArrowLeft',ArrowRight:'ArrowRight',Enter:'Enter',' ':'Space',Home:'Home',End:'End',Escape:'Escape'};
    for(const [event,down] of [['keydown',true],['keyup',false]]) {
        nextCanvas.addEventListener(event,input=>{
            if(!keys[input.key])return;
            input.preventDefault();
            send({kind:'key',key:keys[input.key],down,repeat:input.repeat,modifiers:(input.shiftKey?1:0)|(input.ctrlKey?2:0)|(input.altKey?4:0)|(input.metaKey?8:0)});
        });
    }
    const next = await runtime.drawing('gallery:' + theme + ':' + entry.key, canvas.getContext(definition.Vector ? '2d' : 'webgpu'));
    await session?.stop();
    session = next;
    const state = JSON.parse(await session.play('', -1, -1, 320, 180));
    acceptsRaw = state._acceptsInput === 'true';
    document.querySelector('#live-title').textContent = entry.name;
    document.querySelector('#live').hidden = false;
    await new Promise(resolve => requestAnimationFrame(() => requestAnimationFrame(resolve)));
    return { slug: entry.slug, vector: definition.Vector, note: entry.note, definition, state };
}
function open(entry) {
    const run = serial.then(() => select(entry));
    serial = run.catch(error => { document.querySelector('#status').textContent = String(error); });
    return run;
}
let group, section;
for (const [index, entry] of entries.entries()) {
    if (entry.group !== group) {
        group = entry.group;
        const heading = document.createElement('h2');
        heading.textContent = group; document.querySelector('main').append(heading);
        section = document.createElement('div'); section.className = 'grid';
        document.querySelector('main').append(section);
    }
    const card = document.createElement('article'); card.className = 'card'; card.dataset.slug = entry.slug;
    const heading = document.createElement('h3'); heading.textContent = String(index + 1).padStart(2, '0') + '  ' + entry.name;
    const button = document.createElement('button'); button.type = 'button'; button.ariaLabel = entry.name + 'を実行';
    const img = document.createElement('img'); img.alt = entry.name + 'の実描画キャプチャ';
    img.src = './gallery-previews/' + theme + '/' + entry.slug + '.png';
    img.onerror = () => { img.alt = '未撮影 — カードを選択して実行'; };
    button.append(img); button.onclick = () => open(entry);
    const note = document.createElement('p'); note.className = 'note'; note.textContent = entry.note || '実部品 / C# Playground';
    card.append(heading,button,note); section.append(card);
}
document.querySelector('#count').textContent = entries.length + ' / 58';
function close() {
    const run = serial.then(async () => { await session?.stop(); session = undefined; document.querySelector('#live').hidden = true; });
    serial = run.catch(error => { document.querySelector('#status').textContent = String(error); });
    return run;
}
document.querySelector('#close').onclick = close;
window.componentGallery = {
    entries, theme,
    open: slug => { const entry = entries.find(entry => entry.slug === slug); if (!entry) throw new Error('Unknown component'); return open(entry); },
    close,
    async snapshot() { if (!session) throw new Error('Select a component first'); return JSON.parse(await session.play('', -1, -1, 320, 180)); },
    async configure(patch) {
        if (!session) throw new Error('Select a component first');
        settings = {...settings, ...patch};
        return JSON.parse(await session.play(JSON.stringify(settings), -1, -1, 320, 180));
    },
    async input(data) { if (!session) throw new Error('Select a component first'); return session.interact(JSON.stringify(data), 320, 180); },
};
