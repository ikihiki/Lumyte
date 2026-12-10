import { execFileSync } from 'node:child_process';
import { mkdir, readFile, rm, writeFile } from 'node:fs/promises';
import { dirname, relative, resolve, sep } from 'node:path';
import { fileURLToPath } from 'node:url';

export const root = resolve(dirname(fileURLToPath(import.meta.url)), '../..');
export const pages = new Map([
    ['docs/README.md', 'index.md'],
    ['docs/features/signals/README.md', 'features/signals/index.md'],
    ['docs/features/graphics/drawing2d/shapes.md', 'features/graphics/drawing2d/shapes.md'],
]);

export function rewriteLink(target, source, commit) {
    if (!/^[a-f0-9]{40}$/u.test(commit)) throw new Error('A full source commit SHA is required.');
    if (/^(?:https?:|mailto:|#)/u.test(target)) return target;
    const [path, anchor] = target.split('#');
    const local = resolve(root, dirname(source), path);
    const key = relative(root, local).split(sep).join('/');
    if (key.startsWith('../') || key === '..') throw new Error('Link escapes repository.');
    const destination = pages.get(key);
    const suffix = anchor ? `#${anchor}` : '';
    if (destination) return `/${destination.replace(/index\.md$/u, '').replace(/\.md$/u, '/')}${suffix}`;
    return `https://github.com/ikihiki/Lumyte/blob/${commit}/${key}${suffix}`;
}

export async function prepare(commit) {
    rewriteLink('#', 'docs/README.md', commit);
    const output = resolve(root, 'artifacts/documentation-source');
    await rm(output, { recursive: true, force: true });
    for (const [source, destination] of pages) {
        const target = resolve(output, destination);
        await mkdir(dirname(target), { recursive: true });
        const markdown = await readFile(resolve(root, source), 'utf8');
        await writeFile(target, '> **このプレビューについて**：文書とC#コードの静的プレビューです。ページ内でのWasm実行・2D操作はまだ未実装です。\n\n' + markdown);
    }
}

if (process.argv[1] && resolve(process.argv[1]) === fileURLToPath(import.meta.url)) {
    const commit = process.env.DOCS_COMMIT || execFileSync('git', ['rev-parse', 'HEAD'], { cwd: root, encoding: 'utf8' }).trim();
    await prepare(commit);
}
