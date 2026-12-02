"""Limited static payload verification. NOT the same-run prebuilt consumer.
No SDK/native/NuGet payload is extracted or executed. No extractall.
"""
import argparse, gzip, hashlib, json, re, tarfile
from pathlib import Path
PREFIX = 'workspace/artifacts/browser/ui-transitions/wwwroot/'
MAX_TOTAL = 128 * 1024 * 1024
MAX_FILE = 64 * 1024 * 1024
MAX_MEMBERS = 200000

def require(ok, message):
    if not ok: raise ValueError(message)

def canonical(value):
    return json.dumps(value, sort_keys=True, separators=(',', ':')).encode()

def unique(pairs):
    out = {}
    for k, v in pairs:
        require(k not in out, 'duplicate JSON key')
        out[k] = v
    return out

def clean(name):
    require(isinstance(name, str) and name and len(name) <= 4096, 'invalid path')
    require(not name.startswith('/') and not any(c in name for c in ('\\', ':')) and all(ord(c) >= 32 for c in name), 'unsafe path')
    require(all(p not in ('', '.', '..') and not p.endswith((' ', '.')) for p in name.split('/')), 'unsafe path components')

def sha(stream):
    h = hashlib.sha256()
    for block in iter(lambda: stream.read(1024 * 1024), b''): h.update(block)
    return h.hexdigest()

def read_payload(archive, pins, output):
    require(re.fullmatch('[0-9a-f]{64}', pins['tarSha256']) is not None, 'unresolved tar pin')
    require(re.fullmatch('[0-9a-f]{64}', pins['manifestSha256']) is not None, 'unresolved manifest pin')
    require(not output.exists() and not output.is_symlink(), 'output must be fresh')
    for parent in (output.parent, *output.parent.parents): require(not parent.is_symlink(), 'symlink output ancestor')
    require(pins['identity'] == dict(head='ece1a436fc51ce7b95ff1bff69b0f4376aa65ce5', run='46678104118', sdk='10.0.403', rid='linux-x64', configuration='Release', kind='browser'), 'unexpected diagnostic identity pins')
    with archive.open('rb') as raw:
        require(sha(raw) == pins['tarSha256'], 'tar SHA mismatch')
        raw.seek(0)
        with gzip.GzipFile(fileobj=raw) as gz, tarfile.open(fileobj=gz, mode='r|') as tf:
            info = tf.next()
            require(info is not None and info.name == 'manifest.json' and info.isfile() and 0 < info.size <= 64*1024*1024 and info.mode == 0o644, 'invalid manifest member')
            raw_manifest = tf.extractfile(info).read()
            require(hashlib.sha256(raw_manifest).hexdigest() == pins['manifestSha256'], 'raw manifest SHA mismatch')
            manifest = json.loads(raw_manifest, object_pairs_hook=unique)
            require(manifest['version'] == 1, 'manifest version')
            identity = manifest['identity']
            for k, v in pins['identity'].items(): require(identity[k] == v, 'source identity mismatch: ' + k)
            entries = manifest['entries']
            require(isinstance(entries, dict) and 0 < len(entries) <= MAX_MEMBERS, 'entry count cap')
            folded = set()
            for name in entries:
                clean(name)
                require(name.casefold() not in folded and name.casefold() != 'manifest.json', 'manifest case collision')
                folded.add(name.casefold())
                require(not any('/'.join(name.split('/')[:i]) in entries for i in range(1,len(name.split('/')))), 'ancestor collision')
            selected = {n:e for n,e in entries.items() if n.startswith(PREFIX)}
            require(selected and len(selected) <= 10000, 'static count cap')
            total = 0
            for n,e in selected.items():
                require(e['kind'] == 'file' and type(e['size']) is int and 0 <= e['size'] <= MAX_FILE and type(e['mode']) is int and not e['mode'] & ~0o777, 'invalid selected metadata')
                require(re.fullmatch('[0-9a-f]{64}', e['sha256']) is not None, 'invalid selected SHA')
                total += e['size']
            require(total <= MAX_TOTAL, 'static byte cap')
            require(len(selected)==205 and total==27453229, 'original static count/bytes mismatch')
            require(PREFIX+'index.html' in selected and any(n.startswith(PREFIX+'_framework/') and n.endswith('.wasm') for n in selected), 'missing index/framework WASM')
            output.mkdir(mode=0o700, parents=False)
            seen = set()
            for info in iter(tf.next, None):
                n = info.name
                clean(n)
                require(len(seen) < MAX_MEMBERS and n not in seen and n in entries, 'duplicate/unknown member')
                seen.add(n)
                require(info.isfile(), 'non-regular archive member forbidden')
                if n not in selected: continue
                e = selected[n]
                require(info.isfile() and info.size == e['size'] and info.mode == e['mode'], 'selected member type/size/mode mismatch')
                p = output.joinpath(*n[len(PREFIX):].split('/'))
                p.parent.mkdir(parents=True, exist_ok=True)
                data = tf.extractfile(info).read(MAX_FILE+1)
                require(hashlib.sha256(data).hexdigest() == e['sha256'] and len(data) == e['size'], 'selected payload hash/size mismatch')
                with p.open('xb') as dest: dest.write(data)
                p.chmod(e['mode'] & 0o666) # static server reads only; never execute archive modes
            require(seen == set(entries), 'missing member')
            for block in iter(lambda: gz.read(1024*1024), b''): pass # gzip CRC/trailer
    report = dict(limitedStaticVerification=True, notNormalPrebuiltConsumer=True,
                  tarSha256=pins['tarSha256'], manifestSha256=pins['manifestSha256'],
                  identity=identity, count=len(selected), bytes=total, selected=selected)
    return report

def main():
    p = argparse.ArgumentParser(description=__doc__)
    p.add_argument('archive', type=Path); p.add_argument('pins', type=Path)
    p.add_argument('output', type=Path); p.add_argument('report', type=Path)
    p.add_argument('--verified-zip-report', type=Path)
    a=p.parse_args()
    pins=json.loads(a.pins.read_text(), object_pairs_hook=unique)
    if a.verified_zip_report:
        transport=json.loads(a.verified_zip_report.read_text(), object_pairs_hook=unique)
        require(transport['zipSha256']=='14e9de39b897a9dcc1bb4a53de175bddf758d209c1b5f32ca92b54cdc973a912' and transport['zipBytes']==1025717527, 'ZIP transport pins')
        require(pins['tarSha256']=='BOUND_TO_PINNED_ZIP', 'unexpected TAR binding')
        pins['tarSha256']=transport['tarSha256']
    result=read_payload(a.archive,pins,a.output)
    with a.report.open('x') as f: json.dump(result,f,sort_keys=True,indent=2)
if __name__ == '__main__': main()
