"""Verify pinned original GitHub ZIP before copying its sole regular tar member."""
import argparse, hashlib, json, stat, zipfile
from pathlib import Path
ZIP_SHA='14e9de39b897a9dcc1bb4a53de175bddf758d209c1b5f32ca92b54cdc973a912'
ZIP_BYTES=1025717527
MAX_TAR=2*1024*1024*1024

def unpack(source, destination):
    if destination.exists() or destination.is_symlink(): raise ValueError('fresh tar output required')
    for p in (destination.parent,*destination.parent.parents):
        if p.is_symlink(): raise ValueError('symlink destination ancestor')
    with source.open('rb') as raw:
        if source.stat().st_size!=ZIP_BYTES: raise ValueError('ZIP size mismatch')
        h=hashlib.sha256()
        for b in iter(lambda:raw.read(1024*1024),b''): h.update(b)
        if h.hexdigest()!=ZIP_SHA: raise ValueError('ZIP SHA mismatch')
        raw.seek(0)
        with zipfile.ZipFile(raw) as z:
            members=z.infolist()
            if len(members)!=1: raise ValueError('expected exactly one ZIP member')
            m=members[0];mode=m.external_attr>>16
            if m.filename!='browser-linux-x64.tar.gz' or m.is_dir() or m.flag_bits&1 or (stat.S_IFMT(mode) not in (0,stat.S_IFREG)) or not 0<m.file_size<=MAX_TAR: raise ValueError('unsafe ZIP member')
            h=hashlib.sha256();size=0
            with z.open(m) as src,destination.open('xb') as dst:
                for b in iter(lambda:src.read(1024*1024),b''):
                    size+=len(b)
                    if size>MAX_TAR: raise ValueError('tar size cap')
                    h.update(b);dst.write(b)
            if size!=m.file_size: raise ValueError('ZIP member size mismatch')
    return dict(zipSha256=ZIP_SHA,zipBytes=ZIP_BYTES,tarSha256=h.hexdigest(),tarBytes=size)
if __name__=='__main__':
    p=argparse.ArgumentParser(description=__doc__);p.add_argument('zip',type=Path);p.add_argument('tar',type=Path);p.add_argument('report',type=Path);a=p.parse_args()
    result=unpack(a.zip,a.tar)
    with a.report.open('x') as f:json.dump(result,f,indent=2)
