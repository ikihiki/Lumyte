// Hidden or relaid-out canvases and capture-loss events may have no usable coordinates.
export function previewCoordinates(canvas, event) {
    const rect = canvas.getBoundingClientRect();
    if (![rect.left, rect.top, rect.width, rect.height, event.clientX, event.clientY].every(Number.isFinite)
        || rect.width <= 0 || rect.height <= 0) return null;
    const x = (event.clientX - rect.left) * 320 / rect.width;
    const y = (event.clientY - rect.top) * 180 / rect.height;
    return Number.isFinite(x) && Number.isFinite(y) ? {x, y} : null;
}

// DOM input capabilities are independent of Controls editors and drawing/timeline playback.
export function bindPreviewInput(canvas, values, queue, activate) {
    let acceptsInput = false;
    const contacts = new Map();
    const nativeTouch = typeof window.TouchEvent === 'function';
    canvas.onclick = event => { if (!acceptsInput || !event.isTrusted || event.detail === 0) activate(event); };
    function pointer(event, phase) {
        if (!Number.isSafeInteger(event.pointerId) || event.pointerId < 0) return;
        const position = previewCoordinates(canvas, event);
        if (!acceptsInput) {
            if (position && 'step' in values && 'value' in values) {
                if (phase === 'Down') { canvas.setPointerCapture(event.pointerId); activate(event); }
                else if (phase === 'Move' && canvas.hasPointerCapture(event.pointerId)) activate(event);
            }
            return;
        }
        const previous = contacts.get(event.pointerId);
        if (phase === 'Cancel' && !previous) return;
        if (!position && phase !== 'Up' && phase !== 'Cancel') return;
        if (!position && !previous) return;
        const point = position ?? previous.position;
        const device = previous?.device ?? (event.pointerType === 'touch' ? 'Touch' : event.pointerType === 'pen' ? 'Pen' : 'Mouse');
        if (phase === 'Down') {
            if (event.button !== 0) return;
            canvas.focus({preventScroll:true});
            if (!event.nativeTouch) canvas.setPointerCapture(event.pointerId);
            contacts.set(event.pointerId, {position:point, device});
        } else if (phase === 'Up' || phase === 'Cancel') {
            contacts.delete(event.pointerId);
            if (!position) phase = 'Cancel';
        } else if (previous) {
            contacts.set(event.pointerId, {position:point, device});
        }
        queue({kind:'pointer', phase, id:event.pointerId, device, ...point});
    }
    const pointerEvent = (event, phase) => {
        if (nativeTouch && event.pointerType === 'touch') return;
        pointer(event, phase);
    };
    canvas.onpointerdown = event => pointerEvent(event, 'Down');
    canvas.onpointermove = event => pointerEvent(event, 'Move');
    canvas.onpointerup = event => pointerEvent(event, 'Up');
    canvas.onpointercancel = event => pointerEvent(event, 'Cancel');
    const touchListeners = [];
    if (nativeTouch) {
        for (const [type, phase] of [['touchstart','Down'], ['touchmove','Move'], ['touchend','Up'], ['touchcancel','Cancel']]) {
            const listener = event => {
                if (!acceptsInput) return;
                event.preventDefault();
                for (const touch of event.changedTouches) {
                    pointer({pointerId:touch.identifier, pointerType:'touch', button:0,
                        clientX:touch.clientX, clientY:touch.clientY, nativeTouch:true}, phase);
                }
            };
            canvas.addEventListener(type, listener, {passive:false});
            touchListeners.push([type, listener]);
        }
    }
    canvas.onlostpointercapture = event => pointerEvent(event, 'Cancel');
    canvas.onpointerleave = event => { if (!contacts.has(event.pointerId)) pointerEvent(event, 'Move'); };
    canvas.addEventListener('wheel', event => {
        if (!acceptsInput) return;
        const position = previewCoordinates(canvas, event);
        const factor = event.deltaMode === 1 ? 16 : event.deltaMode === 2 ? 180 : 1;
        const dx = event.deltaX * factor, dy = event.deltaY * factor;
        if (!position || !Number.isFinite(dx) || !Number.isFinite(dy)) return;
        if (values.mapZoom != null || (values.navigation != null && values['navigation.zoomAxes'] !== 'None')) event.preventDefault();
        queue({kind:'wheel', ...position, dx, dy});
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
            canvas.style.touchAction = acceptsInput || navigation || values.mapZoom != null || ('step' in values && 'value' in values) ? 'none' : 'auto';
            return navigation;
        },
        cancel,
        dispose() {
            window.removeEventListener('blur', blur);
            for (const [type, listener] of touchListeners) canvas.removeEventListener(type, listener);
        },
    };
}
