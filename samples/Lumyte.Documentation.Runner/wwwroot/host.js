import { replacementFor } from './replaced-examples.js';

const parameters = new URLSearchParams(location.search);
const key = parameters.get('example');
// Older links predate explicit host selection. Never import a path from the query string.
const legacy = key?.startsWith('features/signals/') ? 'signals'
    : key?.startsWith('features/graphics/drawing2d/') || key?.startsWith('features/ui/charts/') ? 'drawing2d' : null;
const requested = parameters.get('kind') ?? legacy;
const kind = key && (requested === 'drawing2d' || requested === 'signals') ? requested : null;
const status = document.querySelector('#status');
const replacement = replacementFor(key);
if (replacement && location.pathname.startsWith('/interactive/')) {
    location.replace(replacement);
} else if (kind === null) {
    status.dataset.result = 'failed';
    status.textContent = 'Unknown documented sample ID.';
} else {
    // An inactive canvas is still a drawing surface in the DOM. Signals must
    // remain genuinely surface-free, not merely hide the graphics element.
    document.querySelector(kind === 'signals' ? '#drawing' : '#signals').remove();
    document.querySelector(kind === 'signals' ? '#signals' : '#drawing').hidden = false;
    const style = document.createElement('link');
    style.rel = 'stylesheet';
    style.href = new URL(`./${kind}/host.css`, import.meta.url).href;
    document.head.append(style);
    import(`./${kind}/host.js`).catch(error => {
        status.dataset.result = 'failed';
        status.textContent = String(error);
        console.error(error);
    });
}
