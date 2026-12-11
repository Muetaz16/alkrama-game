# The hero body sheets' skin mask (owner, 11 Dec 2026): skin is a texel skin coloured in all three outfit sheets of a sleeve
# length and the same in each (the cloth is a different camouflage in each sheet). Used by HeroOutfit.Apply.
import numpy as np, sys
from PIL import Image, ImageFilter
N=1024
def load(n): return np.asarray(Image.open(n+'.png').convert('RGB').resize((N,N),Image.BILINEAR),dtype=np.float32)/255
def sm(a,b,x): t=np.clip((x-a)/(b-a),0,1); return t*t*(3-2*t)
def test(c):
    r,g,b=c[...,0],c[...,1],c[...,2]; mx=c.max(-1); mn=c.min(-1); sat=(mx-mn)/np.maximum(mx,1e-3); hue=(g-b)/np.maximum(mx-mn,1e-3)
    return sm(0,0.015,r-np.maximum(g,b))*sm(-0.08,0.06,hue)*(1-sm(0.56,0.68,hue))*sm(0.14,0.24,sat)*(1-sm(0.9,0.97,sat))*sm(0.025,0.07,mx)
out=sys.argv[1] if len(sys.argv)>1 else '.'   # run from Assets/Benghazi/Resources/HeroOutfits: writes skinmask_long.png / skinmask_rolled.png
for sl in ['long','rolled']:
    t=[load(f'body_{k}_{sl}') for k in ['desert','m81','forest']]
    diff=np.maximum(np.abs(t[0]-t[1]).max(-1),np.abs(t[0]-t[2]).max(-1))
    agree=1-sm(0.05,0.12,diff)
    col=np.minimum(np.minimum(test(t[0]),test(t[1])),test(t[2]))
    m=agree*col
    im=Image.fromarray((m*255).astype(np.uint8)).filter(ImageFilter.MedianFilter(5))
    im.save(f'{out}/skinmask_{sl}.png')
    d=test(t[0]); print(sl,'colour test on desert %.1f%%, mask %.1f%%'%((d>0.5).mean()*100,(np.asarray(im)>128).mean()*100))
