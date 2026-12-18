import sys, struct, zlib, os
data=open(sys.argv[1],'rb').read(); out=sys.argv[2]
sig=bytes([0x8b,0x12,0x02,0xb9,0x6a,0x61,0x20,0x38,0x72,0x7b,0x93,0x02,0x14,0xd7,0xa0,0x32,0x13,0xf5,0xb9,0xe6,0xef,0xae,0x33,0x18,0xee,0x3b,0x2d,0xce,0x24,0xb3,0x6a,0xae])
i=data.find(sig); hdr=struct.unpack_from('<q',data,i-8)[0]
p=hdr
def rstr():
    global p
    n=0;s=0
    while True:
        b=data[p];p+=1;n|=(b&0x7f)<<s;s+=7
        if b<0x80:break
    v=data[p:p+n].decode();p+=n;return v
maj,mnr,cnt=struct.unpack_from('<IIi',data,p);p+=12
bid=rstr()
if maj>=2: p+=8*4+8
print('ver',maj,mnr,cnt)
for _ in range(cnt):
    off,size=struct.unpack_from('<qq',data,p);p+=16
    csz=0
    if maj>=6: csz=struct.unpack_from('<q',data,p)[0];p+=8
    typ=data[p];p+=1
    path=rstr()
    raw=data[off:off+(csz or size)]
    if csz: raw=zlib.decompress(raw,-15)
    fp=os.path.join(out,path);os.makedirs(os.path.dirname(fp) or out,exist_ok=True)
    open(fp,'wb').write(raw)
    print(typ,size,csz,path)
