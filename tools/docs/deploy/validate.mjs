import { lstat, readdir, writeFile } from 'node:fs/promises';
import { resolve, basename, extname } from 'node:path';
import { fileURLToPath } from 'node:url';

export async function validate(directory) {
    let count = 0, bytes = 0, entries = 0;
    if (!(await lstat(directory)).isDirectory() || (await lstat(directory)).isSymbolicLink()) throw new Error('Expected static artifact directory.');
    async function walk(path, depth = 0) {
        if (depth > 16) throw new Error('Artifact directory nesting exceeds limit.');
        for (const item of await readdir(path, { withFileTypes: true })) {
            if (++entries > 4096) throw new Error('Too many artifact entries.');
            const file = resolve(path, item.name);
            if (item.isSymbolicLink() || !/^[A-Za-z0-9_.-]+$/u.test(item.name) || item.name.startsWith('.')) throw new Error('Unsafe artifact path.');
            if (['functions', '_worker.js', '_routes.json', '_headers', '_redirects', 'wrangler.json', 'wrangler.jsonc', 'wrangler.toml', 'package.json', 'package-lock.json'].includes(item.name.toLowerCase())) throw new Error('Server code, deployment configuration and PR headers are forbidden.');
            if (item.isDirectory()) { await walk(file, depth + 1); continue; }
            const info = await lstat(file);
            const name = basename(file).replace(/\.(?:gz|br)$/u, '');
            if (!info.isFile() || !['.html', '.css', '.js', '.mjs', '.json', '.wasm', '.dat', '.blat', '.pdb', '.symbols', '.svg', '.ico', '.woff', '.woff2'].includes(extname(name))) throw new Error('Only static site and .NET browser assets are accepted.');
            if (name.toLowerCase() === '_worker.js') throw new Error('Workers code is forbidden.');
            bytes += info.size;
            if (++count > 3072 || bytes > 200 * 1024 * 1024 || info.size > 24 * 1024 * 1024) throw new Error('Artifact exceeds static preview limits.');
        }
    }
    await walk(directory);
    if (!(await lstat(resolve(directory, 'index.html'))).isFile()) throw new Error('Missing index.html.');
    // Trusted policy, never take redirects, Workers code or headers from a PR artifact.
    await writeFile(resolve(directory, '_headers'), '/*\n  Content-Security-Policy: default-src \'none\'; script-src \'self\' \'wasm-unsafe-eval\'; connect-src \'self\'; worker-src \'self\' blob:; frame-src \'self\'; style-src \'self\' \'unsafe-inline\'; img-src \'self\' data:; font-src \'self\' data:; base-uri \'none\'; frame-ancestors \'self\'; form-action \'none\'\n  X-Content-Type-Options: nosniff\n  Referrer-Policy: strict-origin-when-cross-origin\n');
    return { count, bytes };
}

if (process.argv[1] && resolve(process.argv[1]) === fileURLToPath(import.meta.url)) console.log(await validate(resolve(process.argv[2])));
