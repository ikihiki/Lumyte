import { setTimeout as delay } from 'node:timers/promises';

export const interactionTimeoutMs = 120000;
// Cold SwiftShader pipeline execution can exceed two minutes on hosted CPUs.
// This budget applies only to the first drawing frame, never subsequent input.
export const drawingStartupTimeoutMs = 300000;

export function createBrowserWait({ evaluate, currentUrl, errors, now = Date.now, pause = delay }) {
    return async function wait(expression, label, destination = '', { timeoutMs = interactionTimeoutMs } = {}) {
        const deadline = now() + timeoutMs;
        while (now() < deadline) {
            // A redirect destroys the old JS context: observe its destination first.
            if (currentUrl().startsWith(destination) && await evaluate(expression)) return;
            await pause(100);
        }
        throw new Error('Timed out: ' + label + ' after ' + timeoutMs + 'ms; url: ' + currentUrl() + '; errors: ' + errors().join('\n'));
    };
}
