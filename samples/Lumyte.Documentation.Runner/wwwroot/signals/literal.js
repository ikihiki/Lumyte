// Update the original code, including its copy target, without flattening
// the syntax highlighter's spans. Standalone previews have no code pane.
export function bindLiteral(root, signal, type, setting) {
    const card = (root.host ?? window.frameElement)?.closest('.example');
    const code = card?.querySelector('.example-code code');
    if (!code || !setting) return;
    const prefix = type + ' ' + setting.Name + ' = ';
    const original = String(setting.Value);
    const index = code.textContent.indexOf(prefix + original + ';');
    if (index === -1) return;
    let offset = index + prefix.length;
    const walker = code.ownerDocument.createTreeWalker(code, NodeFilter.SHOW_TEXT);
    for (let node = walker.nextNode(); node; node = walker.nextNode()) {
        if (offset >= node.length) { offset -= node.length; continue; }
        if (!node.data.slice(offset).startsWith(original)) return;
        const literal = node.splitText(offset);
        literal.splitText(original.length);
        signal.addEventListener('abort', () => {
            literal.data = original;
            const parent = literal.parentNode;
            queueMicrotask(() => parent?.normalize());
        }, {once:true});
        return value => {
            if (literal.data !== String(value)) literal.data = String(value);
        };
    }
}
