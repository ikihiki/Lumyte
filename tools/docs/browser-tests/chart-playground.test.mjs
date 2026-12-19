import assert from 'node:assert/strict';
import test from 'node:test';
import { runInNewContext } from 'node:vm';
import { verifyChartPlaygrounds } from './chart-playground.mjs';

test('chart activation waits for the target document, not a previous playground', async () => {
    const stopped = new Error('stop after checking navigation readiness');
    let navigated = false;
    await assert.rejects(verifyChartPlaygrounds({
        origin: 'https://docs.example',
        call: async (method, {url}) => {
            assert.equal(method, 'Page.navigate');
            assert.equal(url, 'https://docs.example/guides/ui/components/line-chart/');
            navigated = true;
        },
        evaluate: async () => assert.fail('must not click before target readiness'),
        wait: async (expression) => {
            assert.ok(navigated);
            const ready = (pathname, readyState, hasPlayground = true) => runInNewContext(expression, {
                location: {pathname},
                document: {readyState, querySelector: () => hasPlayground},
            });
            assert.equal(ready('/guides/ui/components/list-box/', 'complete'), false);
            assert.equal(ready('/guides/ui/components/line-chart/', 'loading'), false);
            assert.equal(ready('/guides/ui/components/line-chart/', 'complete', false), false);
            assert.equal(ready('/guides/ui/components/line-chart/', 'complete'), true);
            throw stopped;
        },
    }), error => error === stopped);
});
