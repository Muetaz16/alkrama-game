# A puff of smoke's life as real volumes (128^3 density from warped billow noise), lit from six sides by the light that gets
# through it, 64 frames of 256 px: the two sheets Benghazi/VolumetricSmoke reads.
import numpy as np, sys, os, time
from scipy.ndimage import zoom, map_coordinates, gaussian_filter
from PIL import Image
N=128; C=256; rng=np.random.default_rng(11); OUT=sys.argv[1]
def field(n):
    g=rng.standard_normal((n+4,)*3).astype(np.float32); z=zoom(g,(N+16)/(n+1),order=3)[8:8+N,8:8+N,8:8+N]; return z/z.std()
octs=[(5,1.0,.55),(10,.62,1.0),(18,.42,1.4),(34,.26,2.0),(60,.14,2.8)]      # cells across, weight, turns of change over the life
F=[(field(n),field(n),w,k,rng.uniform(0,6.28)) for n,w,k in octs]
ax=(np.arange(N)+.5)/N-.5; Z,Y,X=np.meshgrid(ax,ax,ax,indexing='ij')     # Z towards the eye, Y up, X right
A=np.zeros((2048,2048,4),np.float32); L=np.zeros_like(A); t0=time.time()
for f in range(64):
    t=f/63; big=np.zeros((N,)*3,np.float32); fine=np.zeros_like(big)
    for j,(a,b,w,k,ph) in enumerate(F):
        n=np.cos(ph+k*t)*a+np.sin(ph+k*t)*b
        if j<2: big+=w*n
        else: fine+=w*(1-1.6*np.abs(n))          # billows: round heads, sharp folds between them
    yy=Y+.02; r=np.sqrt(X*X+(yy*1.05)**2+Z*Z)
    R=.275+.06*t**.7
    d=(R-r)/R*1.15+.17*big*(0.8+.3*t)+.50*fine*(1+.25*t)-.05-.08*t
    edge=np.clip((.49-r)/.16,0,1); d=np.clip(d,0,1.1)*edge*edge*(3-2*edge)
    d=gaussian_filter(d,.5)*(1.0-.45*t)
    ds=1/N; kD=17.
    tau=d*kD*ds
    def lit(a,rev):     # light reaching each cell from one side, part of it scattered on (softer than the straight beam)
        q=np.flip(tau,a) if rev else tau; c=np.cumsum(q,a)-.5*q; c=np.flip(c,a) if rev else c
        return .62*np.exp(-.95*c)+.38*np.exp(-.28*c)
    back=np.flip(np.cumsum(np.flip(tau,0),0),0)-.5*tau; T=np.exp(-back); em=T*(1-np.exp(-tau))     # eye on +Z
    a=1-np.exp(-tau.sum(0)); na=np.maximum(em.sum(0),1e-4)
    P=lambda v:(em*v).sum(0)/na
    right,left=lit(2,True),lit(2,False); top,bot=lit(1,True),lit(1,False); front,bk=lit(0,True),lit(0,False)
    thick=1-np.exp(-tau.sum(0)*.55)
    ims=[P(v) for v in(right,top,front,left,bot,bk)]
    def up(i): return np.clip(np.asarray(Image.fromarray(i[::-1].astype(np.float32),'F').resize((C,C),3)),0,1)
    s=np.s_[(f//8)*C:(f//8+1)*C,(f%8)*C:(f%8+1)*C]
    for k in range(3): L[s][...,k]=up(ims[k]); A[s][...,k]=up(ims[k+3])
    L[s][...,3]=up(thick); A[s][...,3]=up(a)
    if f in(2,16,32,48,62):
        m=A[s][...,3]>.5; print(f,'cover',m.mean().round(3),'RTF',L[s][...,:3][m].mean(0).round(2),'LBB',A[s][...,:3][m].mean(0).round(2),'thick',L[s][...,3][m].mean().round(2),f'{time.time()-t0:.0f}s',flush=True)
for n,i in(('smoke_billow_8x8_lightmap',L),('smoke_billow_8x8_albedo_alpha',A)): Image.fromarray((i*255+.5).astype(np.uint8),'RGBA').save(f'{OUT}/{n}.png')
W=Image.new('RGB',(8*230,460))
for i,f in enumerate((2,8,16,24,32,40,50,62)):
    s=np.s_[(f//8)*C:(f//8+1)*C,(f%8)*C:(f%8+1)*C]; a=A[s][...,3:4]; sky=np.array([.55,.62,.72])
    for j,c in enumerate((L[s][...,0]*.8+L[s][...,1]*.5, A[s][...,2]*.9)):
        g=np.clip(c[...,None]*.5*np.array([1,.95,.88])+.04,0,1); W.paste(Image.fromarray((np.clip(g*a+sky*(1-a),0,1)*255).astype(np.uint8)).resize((230,230)),(i*230,j*230))
W.save('D:/Alkarama/gfx_work/puffs.png')
