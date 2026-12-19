import assert from 'node:assert/strict';
import { readFile, stat } from 'node:fs/promises';
import { join, resolve, sep } from 'node:path';

// Inspect the links after DocFX has rewritten Markdown paths and heading IDs.
export async function verifyGuideLinks(root) {
    const index = JSON.parse(await readFile(join(root, 'index.json'), 'utf8'));
    const pages = new Map();
    const samples = new Set();
    const origin = 'https://docs.test';
    const repo = resolve('.');
    for (const path of Object.keys(index)) {
        const html = await readFile(join(root, path), 'utf8');
        const article = /<article\b[^>]*>([\s\S]*?)<\/article>/u.exec(html)?.[1];
        assert.ok(article, 'Missing article: ' + path);
        pages.set(path, { article, ids: new Set(Array.from(html.matchAll(/\bid="([^"]+)"/gu), m => m[1])) });
    }
    for (const [path, { article }] of pages) {
        for (const [, href] of article.matchAll(/<a\b[^>]*\bhref="([^"]+)"/gu)) {
            const url = new URL(href.replaceAll('&amp;', '&'), origin + '/' + path);
            const label = path + ' → ' + href;
            if (url.origin === origin) {
                const file = decodeURIComponent(url.pathname.slice(1)) + (url.pathname.endsWith('/') ? 'index.html' : '');
                assert.ok(resolve(root, file).startsWith(root + sep), label);
                if (!pages.has(file)) assert.ok((await stat(join(root, file)).catch(() => null))?.isFile(), label);
                if (url.hash && pages.has(file)) assert.ok(pages.get(file).ids.has(decodeURIComponent(url.hash.slice(1))), label);
                if (path === 'samples/index.html') samples.add(file);
            } else if (url.origin === 'https://github.com') {
                const source = /^\/ikihiki\/Lumyte\/(?:blob|tree)\/[^/]+\/(.+)$/u.exec(url.pathname)?.[1];
                if (!source) continue;
                const file = resolve(repo, decodeURIComponent(source));
                assert.ok(file.startsWith(repo + sep) && await stat(file).catch(() => null), label);
            }
        }
    }
    // Two learning paths, one map application. Check the actual entry points, not just link validity.
    for (const [page, href] of [
        ['graphics', 'drawing2d/svg/index.html'],
        ['graphics', 'drawing2d/map/index.html'],
        ['ui', 'map-view/index.html'],
        ['graphics/drawing2d/map', '/guides/maps/browser/'],
        ['ui/map-view', '/guides/maps/browser/'],
        ['maps/browser', '/interactive/maps/browser/index.html'],
    ]) {
        assert.ok(pages.get(`guides/${page}/index.html`)?.article.includes(`href="${href}"`), `Missing guide link: ${page} → ${href}`);
    }
    let componentReferences = 0;
    for (const [path, { article }] of pages) {
        if (/^guides\/ui\/components\/[^/]+\/index\.html$/u.test(path)) {
            assert.ok(article.includes('テーマ・スタイルのリファレンス'), 'Missing component theme reference: ' + path);
            const slug = path.split('/').at(-2);
            const story = join(repo, 'samples/Lumyte.Documentation.Runner/Host/Browser/Drawing2D', slug + '.story');
            const hostBacked = await stat(story).catch(() => null);
            const markdown = await readFile(join(repo, 'docs/features/ui/components', slug + '.md'), 'utf8');
            const playground = markdown.split(/^## Playground\s*$/mu)[1]?.split(/^## /mu)[0] ?? '';
            const declared = [...playground.matchAll(/<!-- lumyte:example id=([a-z][a-z0-9-]*) kind=drawing2d -->/gu)];
            assert.ok(declared.length <= 1 && (hostBacked || declared.length === 1), 'Missing or duplicate component Playground source: ' + path);
            assert.equal((article.match(/class="component-story"/gu) || []).length, declared.length, path);
            assert.ok(!/id="example-look-(basic|vertical)"/u.test(article), 'Retired single-control swatch: ' + path);
            if (declared.length === 1) {
                assert.ok(samples.has(path), 'Missing from samples: ' + path);
                const id = /class="component-story" id="example-([^"]+)"/u.exec(article)?.[1];
                assert.equal(id, declared[0][1], path);
                assert.ok(id === 'try-' + slug || id === 'look-' + slug, path);
                assert.equal(article.split('id="example-' + id + '"').length, 2, 'Duplicate Playground: ' + path);
            }
            componentReferences++;
        }
        if (article.includes('data-drawing-key=')) {
            const slug = path.split('/').at(-2);
            const source = path.split('/').slice(1, -1).join('/');
            assert.ok(article.includes(`data-drawing-key="features/${source}.md#${slug}"`), path);
            assert.ok(!article.includes('data-example-src='), 'Duplicate launch card: ' + path);
            assert.equal((article.match(/class="drawing-story"/gu) || []).length, 1, path);
        }
        if (article.includes('data-example-src=') || article.includes('data-drawing-key=')) assert.ok(samples.has(path), 'Missing from samples: ' + path);
    }
    console.log('PASS: guide links, headings and sample index (' + pages.size + ' pages; ' + componentReferences + ' component theme references)');
}
