import { lstat, readdir, writeFile } from 'node:fs/promises';
import { resolve, basename, extname } from 'node:path';
import { fileURLToPath } from 'node:url';

export async function validate(directory) {
    let count = 0, bytes = 0, entries = 0;
    if (!(await lstat(directory)).isDirectory() || (await lstat(directory)).isSymbolicLink()) throw new Error('Expected static artifact directory.');
    async function walk(path, depth = 0) {
        if (depth > 12) throw new Error('Artifact directory nesting exceeds limit.');
        for (const item of await readdir(path, { withFileTypes: true })) {
            if (++entries > 150) throw new Error('Too many artifact entries.');
            const file = resolve(path, item.name);
            if (item.isSymbolicLink() || !/^[A-Za-z0-9.-]+$/u.test(item.name) || item.name.startsWith('.')) throw new Error('Unsafe artifact path.');
            if (item.isDirectory()) { await walk(file, depth + 1); continue; }
            const info = await lstat(file);
            if (!info.isFile() || !['.html', '.css'].includes(extname(file)) || basename(file).startsWith('_')) throw new Error('Only static HTML and CSS are accepted.');
            bytes += info.size;
            if (++count > 100 || bytes > 30 * 1024 * 1024 || info.size > 20 * 1024 * 1024) throw new Error('Artifact exceeds static preview limits.');
        }
    }
    await walk(directory);
    if (!(await lstat(resolve(directory, 'index.html'))).isFile()) throw new Error('Missing index.html.');
    // Trusted policy, never take redirects, Workers code or headers from a PR artifact.
    await writeFile(resolve(directory, '_headers'), '/*\n  Content-Security-Policy: default-src \'none\'; style-src \'self\' \'unsafe-inline\'; img-src \'self\' data:; base-uri \'none\'; frame-ancestors \'none\'; form-action \'none\'\n  X-Content-Type-Options: nosniff\n  Referrer-Policy: strict-origin-when-cross-origin\n');
    return { count, bytes };
}

if (process.argv[1] && resolve(process.argv[1]) === fileURLToPath(import.meta.url)) console.log(await validate(resolve(process.argv[2])));
