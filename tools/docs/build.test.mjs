import assert from 'node:assert/strict';
import test from 'node:test';
import { page } from './build.mjs';
const sha = 'a'.repeat(40);
test('Markdown renders headings and C# while keeping directives hidden', () => {
    const html = page('# Example\n\n<!-- lumyte:run -->\n```csharp\nint value = 1;\n```', sha);
    assert.match(html, /id="example"/u);
    assert.match(html, /language-csharp/u);
    assert.doesNotMatch(html, /lumyte:run/u);
    assert.match(html, /int/u);
});
test('raw HTML cannot inject script, frames or executable handlers', () => {
    const html = page('# Example\n<script>alert(1)</script>\n\n<img src=x onerror=alert(1)>\n\n[bad](javascript:alert(1))', sha);
    assert.doesNotMatch(html, /<script|<img|href="javascript:/u);
});

test('links inside C# code are never rewritten', () => {
    const html = page('```csharp\n// [Signals](features/signals/README.md)\n```', sha);
    assert.match(html, /features\/signals\/README\.md/u);
});
