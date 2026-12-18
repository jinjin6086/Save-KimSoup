import oxipng, sys, os, glob, hashlib
from PIL import Image
root=sys.argv[1]; tot0=tot1=0
for f in sorted(glob.glob(os.path.join(root,'**','*.png'),recursive=True)):
    tmp=f+'.opt'
    oxipng.optimize(f, tmp, level=6, optimize_alpha=False, bit_depth_reduction=False, color_type_reduction=False,
        palette_reduction=False, grayscale_reduction=False, scale_16=False, strip=oxipng.StripChunks.none(), interlace=None)
    a=Image.open(f); b=Image.open(tmp)
    same = a.mode==b.mode and a.size==b.size and a.info==b.info and a.tobytes()==b.tobytes()
    s0=os.path.getsize(f); s1=os.path.getsize(tmp)
    if same and s1<s0:
        os.replace(tmp,f); tot0+=s0; tot1+=s1; print('OK',s0,s1,f,flush=True)
    else:
        os.remove(tmp); tot0+=s0; tot1+=s0; print('KEEP',same,s0,s1,f,flush=True)
print('TOTAL',tot0,tot1)
