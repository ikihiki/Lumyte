import json,struct,hashlib,sys
from pathlib import Path

def scan(root):
 rows=[]
 for p in sorted(root.glob('src/**/obj/Release/net10.0/Slang/*.lshader')):
  blob=p.read_bytes(); at=0
  def u():
   nonlocal at
   v=struct.unpack_from('<I',blob,at)[0];at+=4;return v
  def s():
   nonlocal at
   n=0;shift=0
   while True:
    b=blob[at];at+=1;n|=(b&127)<<shift;shift+=7
    if b<128:break
    assert shift<=35
   v=blob[at:at+n].decode('utf-8');assert len(blob[at:at+n])==n;at+=n;return v
  assert u()==0x4448534c and u()==1
  stage=u();entry=s();compiler=s();layout=s();assert entry=='main' and layout=='row-major'
  assert u()==1 and u()==0
  n=u();code=blob[at:at+n];at+=n;assert n>0 and len(code)==n
  text=code.decode('utf-8');reflection=json.loads(s());assert isinstance(reflection,dict) and at==len(blob)
  assert '@vertex' in text or '@fragment' in text or '@compute' in text
  sibling=p.with_suffix('.wgsl');assert sibling.read_bytes()==code
  rows.append(dict(path=str(p.relative_to(root)),sha256=hashlib.sha256(blob).hexdigest(),codeSha256=hashlib.sha256(code).hexdigest(),codeBytes=len(code),stage=stage,entry=entry,compiler=compiler,targets=['wgsl']))
 assert len(rows)==20,len(rows)
 return rows
rows=scan(Path(sys.argv[1]));other=scan(Path(sys.argv[2]));assert rows==other
Path(sys.argv[3]).write_text(json.dumps(dict(freshSourceBuild=True,containers=20,byteIdentical=True,rows=rows),indent=2))
print('PASS:20 valid single-target WGSL containers, code matches .wgsl, all A/B bytes equal')
