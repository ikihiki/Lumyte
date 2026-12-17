// Present the ordered, solid C# drawing commands. No animation math or
// example-specific values live in JS. Reuse nodes instead of rebuilding the DOM.
export function createMotionView(canvas) {
    const ns = 'http://www.w3.org/2000/svg';
    const svg = document.createElementNS(ns, 'svg');
    svg.setAttribute('viewBox', '0 0 320 180');
    svg.setAttribute('tabindex', '0');
    svg.setAttribute('role', 'button');
    svg.setAttribute('aria-label', 'アニメーションの再生・一時停止');
    canvas.replaceWith(svg);

    function set(node, attribute, value) {
        const text = String(value);
        if (node.getAttribute(attribute) !== text) node.setAttribute(attribute, text);
    }
    return shapes => {
        while (svg.childElementCount > shapes.length) svg.lastElementChild.remove();
        for (const [i, shape] of shapes.entries()) {
            const tag = shape.Circle ? 'circle' : 'rect';
            let node = svg.children[i];
            if (node?.localName !== tag) {
                const next = document.createElementNS(ns, tag);
                if (node) node.replaceWith(next);
                else svg.append(next);
                node = next;
            }
            set(node, 'fill', shape.Fill);
            if (shape.Circle) {
                set(node, 'cx', shape.X);
                set(node, 'cy', shape.Y);
                set(node, 'r', shape.Radius);
            } else {
                set(node, 'x', shape.X);
                set(node, 'y', shape.Y);
                set(node, 'width', shape.Width);
                set(node, 'height', shape.Height);
                set(node, 'rx', shape.Radius);
            }
        }
    };
}
