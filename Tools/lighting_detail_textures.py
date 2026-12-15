import numpy as np
from PIL import Image
rng=np.random.default_rng(7)
N=1024
F=np.sqrt(np.fft.fftfreq(N)[:,None]**2+np.fft.fftfreq(N)[None,:]**2)
def tile_noise(cells):
    r=np.real(np.fft.ifft2(np.fft.fft2(rng.standard_normal((N,N)))*np.exp(-((F*N/cells)**2)))); return (r-r.mean())/r.std()
h = 0.55*tile_noise(180) + 0.25*tile_noise(60)
y=np.arange(N)[:,None]; h += np.sin(2*np.pi*(y*24/N) + 0.8*tile_noise(8))*0.15
pits=np.zeros((N,N)); idx=rng.integers(0,N,(900,2)); pits[idx[:,0],idx[:,1]]=-1
pf=np.real(np.fft.ifft2(np.fft.fft2(pits)*np.exp(-((F*N/220)**2)))); h += pf/np.abs(pf).max()*1.2
def normal(h,s):
    dx=(np.roll(h,-1,1)-np.roll(h,1,1))*0.5*s; dy=(np.roll(h,-1,0)-np.roll(h,1,0))*0.5*s
    n=np.dstack([-dx,dy,np.ones_like(h)]); n/=np.linalg.norm(n,axis=2,keepdims=True)
    return ((n*0.5+0.5)*255).clip(0,255).astype(np.uint8)
Image.fromarray(normal(h,0.35)).save('Assets/Resources/Lighting/Detail/metal_micro_normal.png')
d=np.zeros((N,N)); yy,xx=np.mgrid[0:N,0:N]
for s,c,k in [(6,40,0.35),(18,160,0.6),(60,900,1.0)]:
    pts=rng.integers(0,N,(c,2)); amp=rng.uniform(0.2,1.0,c)
    for (a,b),m in zip(pts,amp):
        r=rng.uniform(0.4,1.6)*N/s
        x0,x1=max(0,int(b-3*r)),min(N,int(b+3*r)+1); y0,y1=max(0,int(a-3*r)),min(N,int(a+3*r)+1)
        d[y0:y1,x0:x1]+=k*m*np.exp(-(((xx[y0:y1,x0:x1]-b)**2+(yy[y0:y1,x0:x1]-a)**2)/(2*r*r)))
d=np.clip(d/d.max()*1.3,0,1)**1.4
Image.fromarray((np.dstack([d*0.95,d*0.97,d])*255).astype(np.uint8)).save('Assets/Resources/Lighting/Detail/lens_dirt.png')
print('ok')
