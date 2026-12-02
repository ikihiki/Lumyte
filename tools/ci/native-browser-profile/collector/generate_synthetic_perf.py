"""Write five fabricated perf-format samples. Does not record or attach to processes."""
import argparse,struct
from pathlib import Path

def record(kind,body):
    size=(8+len(body)+7)//8*8
    return struct.pack('<IHH',kind,2,size)+body+bytes(size-8-len(body))

def generate(module='/synthetic/libvk_swiftshader.so'):
    pid=4242
    comm=record(3,struct.pack('<II',pid,pid)+b'fixture'+bytes([0]))
    mapping=record(1,struct.pack('<IIQQQ',pid,pid,0x400000,0x1000000,0)+module.encode()+bytes([0]))
    samples=b''.join(record(9,struct.pack('<QIIQQ',0x403000+i*16,pid,pid,1000000000+i*100000000,1)) for i in range(5))
    data=comm+mapping+samples;attr=bytearray(128)
    struct.pack_into('<IIQQQQQ',attr,0,1,128,0,1,263,0,(1<<5)|(1<<6)|(1<<25))
    struct.pack_into('<i',attr,92,1)
    header=struct.pack('<8sQQQQQQQQQQQQ',b'PERFILE2',104,144,104,144,256,len(data),0,0,0,0,0,0)
    return header+attr+struct.pack('<QQ',248,8)+struct.pack('<Q',1)+data

if __name__=='__main__':
    p=argparse.ArgumentParser(description=__doc__);p.add_argument('output',type=Path);a=p.parse_args()
    with a.output.open('xb') as f:f.write(generate())
