// DOM input capabilities are independent of Controls editors and drawing/timeline playback.
export function bindPreviewInput(canvas, values, queue, activate) {
    let acceptsInput = false;
    const contacts = new Map();
    canvas.onclick = event => { if (!acceptsInput || !event.isTrusted || event.detail === 0) activate(event); };
    function coordinates(event) {
        const rect = canvas.getBoundingClientRect();
        return {x:(event.clientX - rect.left) * 320 / rect.width, y:(event.clientY - rect.top) * 180 / rect.height};
    }
    function pointer(event, phase) {
        if (!acceptsInput) {
            if ('step' in values && 'value' in values) {
                if (phase === 'Down') { canvas.setPointerCapture(event.pointerId); activate(event); }
                else if (phase === 'Move' && canvas.hasPointerCapture(event.pointerId)) activate(event);
            }
            return;
        }
        if (phase === 'Down') {
            if (event.button !== 0) return;
            canvas.focus({preventScroll:true});
            canvas.setPointerCapture(event.pointerId);
            contacts.set(event.pointerId, event.pointerType);
        }
        if (phase === 'Cancel' && !contacts.has(event.pointerId)) return;
        if (phase === 'Up' || phase === 'Cancel') contacts.delete(event.pointerId);
        queue({kind:'pointer', phase, id:event.pointerId,
            device: event.pointerType === 'touch' ? 'Touch' : event.pointerType === 'pen' ? 'Pen' : 'Mouse', ...coordinates(event)});
    }
    canvas.onpointerdown = event => pointer(event, 'Down');
    canvas.onpointermove = event => pointer(event, 'Move');
    canvas.onpointerup = event => pointer(event, 'Up');
    canvas.onpointercancel = event => pointer(event, 'Cancel');
    canvas.onlostpointercapture = event => pointer(event, 'Cancel');
    canvas.onpointerleave = event => { if (!contacts.has(event.pointerId)) pointer(event, 'Move'); };
    canvas.addEventListener('wheel', event => {
        if (!acceptsInput) return;
        if (values.mapZoom != null || (values.navigation != null && values['navigation.zoomAxes'] !== 'None')) event.preventDefault();
        const factor = event.deltaMode === 1 ? 16 : event.deltaMode === 2 ? 180 : 1;
        queue({kind:'wheel', ...coordinates(event), dx:event.deltaX * factor, dy:event.deltaY * factor});
    }, {passive:false});
    const keyNames = new Set(['ArrowLeft','ArrowRight','ArrowUp','ArrowDown','Home','End','Escape','Enter','Space']);
    for (const type of ['keydown','keyup']) canvas.addEventListener(type, event => {
        const key = event.code;
        if (!acceptsInput || !keyNames.has(key)) return;
        event.preventDefault();
        queue({kind:'key', key, down:type === 'keydown', repeat:event.repeat,
            modifiers:(event.shiftKey ? 1 : 0) | (event.ctrlKey ? 2 : 0) | (event.altKey ? 4 : 0) | (event.metaKey ? 8 : 0)});
    });
    canvas.onfocus = () => {
        if (!acceptsInput) return;
        queue({kind:'key', key:'Tab', down:true, repeat:false, modifiers:0});
        queue({kind:'key', key:'Tab', down:false, repeat:false, modifiers:0});
    };
    canvas.onblur = () => cancel();
    const blur = () => cancel();
    window.addEventListener('blur', blur);

    function cancel() {
        contacts.clear();
        if (acceptsInput) queue({kind:'blur'});
    }
    return {
        update(state) {
            acceptsInput = state._acceptsInput === 'true';
            canvas.tabIndex = acceptsInput ? 0 : -1;
            const navigation = values.navigation != null
                && (values['navigation.panAxes'] !== 'None' || values['navigation.zoomAxes'] !== 'None');
            canvas.style.touchAction = navigation || values.mapZoom != null || ('step' in values && 'value' in values) ? 'none' : 'auto';
            return navigation;
        },
        cancel,
        dispose() { window.removeEventListener('blur', blur); },
    };
}
