import { execFileSync } from 'node:child_process';
import { mkdir, readFile, rm, writeFile } from 'node:fs/promises';
import { dirname, resolve } from 'node:path';
import { fileURLToPath } from 'node:url';
import MarkdownIt from 'markdown-it';
import anchor from 'markdown-it-anchor';
import hljs from 'highlight.js/lib/core';
import csharp from 'highlight.js/lib/languages/csharp';
import bash from 'highlight.js/lib/languages/bash';
import { pages, prepare, root, rewriteLink } from './prepare.mjs';

hljs.registerLanguage('csharp', csharp);
hljs.registerLanguage('sh', bash);
export function renderer(source, commit) {
    const md = new MarkdownIt({
        html: true,
        highlight(code, language) {
            return hljs.getLanguage(language) ? hljs.highlight(code, { language }).value : '';
        },
    }).use(anchor);
    // Markdown is content, not Vue/MDX or an executable HTML template.
    md.renderer.rules.link_open = (tokens, index, options, environment, self) => {
        const token = tokens[index];
        token.attrSet('href', rewriteLink(token.attrGet('href'), source, commit));
        return self.renderToken(tokens, index, options);
    };
    md.renderer.rules.html_block = () => '';
    md.renderer.rules.html_inline = () => '';
    return md;
}

export function page(markdown, commit, source = 'docs/README.md') {
    const md = renderer(source, commit);
    const title = markdown.match(/^# (.+)$/mu)?.[1] || 'Lumyte Docs';
    return `<!doctype html><html lang="ja"><head><meta charset="utf-8"><meta name="viewport" content="width=device-width,initial-scale=1"><title>${md.utils.escapeHtml(title)} · Lumyte Docs</title><link rel="stylesheet" href="/site.css"></head><body><nav aria-label="ドキュメント"><a href="/">Lumyte Docs</a><a href="/features/signals/">Signals</a><a href="/features/graphics/drawing2d/shapes/">2D基本図形</a><a href="https://github.com/ikihiki/Lumyte/tree/${commit}">GitHub</a></nav><main>${md.render(markdown)}</main><footer>Source: ${commit}</footer></body></html>`;
}

export async function build(commit) {
    await prepare(commit);
    const output = resolve(root, 'artifacts/documentation-site');
    await rm(output, { recursive: true, force: true });
    for (const [source, destination] of pages) {
        const route = destination.endsWith('index.md') ? destination.replace(/index\.md$/u, 'index.html') : destination.replace(/\.md$/u, '/index.html');
        const target = resolve(output, route);
        await mkdir(dirname(target), { recursive: true });
        const markdown = await readFile(resolve(root, 'artifacts/documentation-source', destination), 'utf8');
        await writeFile(target, page(markdown, commit, source));
    }
    const syntax = await readFile(resolve(root, 'tools/docs/node_modules/highlight.js/styles/github-dark.css'), 'utf8');
    const layout = 'body{margin:0;background:#141821;color:#e2e8f0;font:16px/1.8 system-ui,sans-serif}nav{display:flex;flex-wrap:wrap;gap:1.5rem;padding:1rem 5%;border-bottom:1px solid #394050}main{max-width:960px;margin:auto;padding:2rem 1.5rem}a{color:#91c9ff}pre{overflow:auto;background:#0d1117;padding:1.2rem;border-radius:8px}code{font-family:ui-monospace,monospace}blockquote{margin:1rem 0;padding:.2rem 1rem;border-left:4px solid #91c9ff;background:#202b3d}h1,h2,h3{line-height:1.4;scroll-margin-top:1rem}footer{max-width:960px;margin:auto;padding:1.5rem;overflow-wrap:anywhere;color:#a1aec0}';
    await writeFile(resolve(output, 'site.css'), syntax + '\n' + layout);
    console.log(`Built ${pages.size} pages into ${output}`);
}

if (process.argv[1] && resolve(process.argv[1]) === fileURLToPath(import.meta.url)) {
    await build(process.env.DOCS_COMMIT || execFileSync('git', ['rev-parse', 'HEAD'], { cwd: root, encoding: 'utf8' }).trim());
}
