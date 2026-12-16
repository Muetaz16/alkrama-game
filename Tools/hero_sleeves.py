# THE LONG SLEEVES' CLOTH (owner, 16 Dec 2026: the arms made right). The sheet's sleeves were scraps of a scan: each scrap with its
# own torn, light edge, and every edge was drawn on his arm as a ragged hem in the middle of the sleeve. The sleeve is painted
# again here as one cloth: the camouflage is a field in space round the arm (so no scrap's edge can show), in the sheet's own
# colours and their own shares, and the folds are one height field - quiet along the arm, gathered at the elbow and the armpit.
# Skin, gloves, vest and the rolled sleeves' sheets are not touched.   python Tools/hero_sleeves.py   (the sheets as they were: BK)
import sys, numpy as np
sys.path.insert(0,'D:/Alkarama/gfx_work')
from mload import load
from PIL import Image
from scipy.ndimage import map_coordinates
from scipy.cluster.vq import kmeans2
R='D:/Alkarama/alkrama-game/Assets/Benghazi/Resources/HeroOutfits/'; BK='D:/Alkarama/gfx_work/backup/outfits/'; N=4096
rng=np.random.default_rng(7); G=rng.standard_normal((6,64,64,64)).astype('f4')
def noise(p,s,k): return map_coordinates(G[k],(p/s).T%64,order=3 if False else 1,mode='grid-wrap')
def smooth(p,s,k):
    q=p/s; i=np.floor(q).astype(int); f=q-i; f=f*f*f*(f*(f*6-15)+10); o=0
    for a in(0,1):
        for b in(0,1):
            for c in(0,1): o=o+G[k][(i[:,0]+a)%64,(i[:,1]+b)%64,(i[:,2]+c)%64]*(f[:,0] if a else 1-f[:,0])*(f[:,1] if b else 1-f[:,1])*(f[:,2] if c else 1-f[:,2])
    return o
def sm(a,b,x): t=np.clip((x-a)/(b-a),0,1); return t*t*(3-2*t)
m=load('body'); P=np.load('D:/Alkarama/gfx_work/dump/pose_new.npz')['T']; t=m['t']; uv=m['uv'].copy()
W=lambda n: sum(((m['bi']==i)*m['bw']).sum(1) for i,b in enumerate(m['bones']) if b.endswith(n))
arm=W('RightArm')+W('LeftArm')+W('RightForeArm')+W('LeftForeArm'); cl=W('RightShoulder')+W('LeftShoulder'); hand=W('RightHand')+W('LeftHand')
for i,b in enumerate(m['bones']):
    if 'HandT' in b or 'HandI' in b or 'HandM' in b or 'HandR' in b or 'HandP' in b: hand=hand+((m['bi']==i)*m['bw']).sum(1)
ax=np.abs(m['v'][:,0]); w=np.maximum(sm(.25,.5,arm),sm(.3,.6,arm+cl)*sm(.172,.186,ax))*(ax<.665)*(1-sm(.2,.5,hand)); w[m['v'][:,1]<1.2]=0
sel=(w[t].max(1)>.02)
X=np.zeros((N,N,3),'f4'); WT=np.zeros((N,N),'f4'); TU=np.zeros((N,N,3),'f4'); TV=np.zeros((N,N,3),'f4'); taken=np.zeros((N,N),bool); inside=np.zeros((N,N),bool)
def tri(T,pad,put):
    a,b,c=[np.array([uv[i,0]*N-.5,(1-uv[i,1])*N-.5]) for i in T]; lo=np.floor(np.minimum(np.minimum(a,b),c)-pad).astype(int); hi=np.ceil(np.maximum(np.maximum(a,b),c)+pad).astype(int); lo=np.maximum(lo,0); hi=np.minimum(hi,N-1)
    if (hi<lo).any(): return
    ar=(b[0]-a[0])*(c[1]-a[1])-(c[0]-a[0])*(b[1]-a[1])
    if abs(ar)<1e-6: return
    gx,gy=np.meshgrid(np.arange(lo[0],hi[0]+1),np.arange(lo[1],hi[1]+1)); w0=((b[0]-gx)*(c[1]-gy)-(c[0]-gx)*(b[1]-gy))/ar; w1=((c[0]-gx)*(a[1]-gy)-(a[0]-gx)*(c[1]-gy))/ar; w2=1-w0-w1
    L=max(np.linalg.norm(a-b),np.linalg.norm(b-c),np.linalg.norm(c-a)); e=-pad*L/abs(ar); put(T,gx,gy,w0,w1,w2,(w0>=e)&(w1>=e)&(w2>=e),a,b,c,ar)
def mark(T,gx,gy,w0,w1,w2,k,*_): taken[gy[k],gx[k]]=True
for T in t[~sel]: tri(T,.5,mark)
def paint(pad):
    def f(T,gx,gy,w0,w1,w2,k,a,b,c,ar):
        k=k&~inside[gy,gx]&~taken[gy,gx] if pad>1 else k
        if not k.any(): return
        y,x=gy[k],gx[k]; q=np.stack([w0[k],w1[k],w2[k]],1); X[y,x]=q@P[T]; WT[y,x]=np.clip(q@w[T],0,1)
        e1,e2=P[T[1]]-P[T[0]],P[T[2]]-P[T[0]]; d1,d2=b-a,c-a; TU[y,x]=(e1*d2[1]-e2*d1[1])/ar; TV[y,x]=-(e2*d1[0]-e1*d2[0])/ar          # (image rows run down, v runs up)
    return f
S=t[sel]
for T in S: tri(T,.6,paint(.6))
inside[:]=WT>0
for T in S: tri(T,7,paint(7))
yy,xx=np.nonzero(WT>0); p=X[yy,xx]; wt=WT[yy,xx][:,None]; print('texels',len(p),'triangles',len(S))
wp=p+np.stack([smooth(p,.02,k) for k in range(3)],1)*.004          # (the blots' edges a little uneven, as printed)
for kind,k in (('desert',3),('forest',4),('m81',4)):
    im=np.asarray(Image.open(BK+f'body_{kind}_long.png').convert('RGBA')).astype('f4'); src=im[yy,xx,:3]; r=inside[yy,xx]&(WT[yy,xx]>.9); s=src[r][::37]
    cen,lab=kmeans2(s,k,seed=3,minit='++'); fr=np.bincount(lab,minlength=k)/len(lab); o=np.argsort(-fr); cen,fr=cen[o],fr[o]; print(kind,[(c.round().tolist(),round(float(f),2)) for c,f in zip(cen,fr)])
    col=np.repeat(cen[0][None],len(p),0)
    if kind=='desert':          # the three-colour desert: tan, broad pale-green bands, narrow brown strokes
        d=np.argsort(cen.sum(1)); brown,rest=cen[d[0]],cen[d[1:]]; base=rest[np.argmax(rest[:,0]-rest[:,1])]; green=rest[np.argmin(rest[:,0]-rest[:,1])]; base=np.array([186,164,143.]) if abs(base-green).max()<6 else base
        st=np.array([1.,.55,.75]); n1=smooth(wp*st,.085,3)+.4*smooth(wp,.04,4); n2=smooth(wp*st+3.3,.065,5)+.3*smooth(wp,.03,1); g1=sm(.18,.21,n1)[:,None]; ridge=(np.abs(n2-.12)<.11)&(smooth(wp,.10,0)>.12)
        col=base*(1-g1)+green*g1; col=np.where(ridge[:,None],brown,col); print('brown share',ridge.mean().round(3))
    else:
        for j in range(1,k):
            n=smooth(wp*np.array([.7,1,1])+j*5.1,.075,j)+.4*smooth(wp,.035,(j+2)%6); col=np.where((n>np.quantile(n,1-fr[j]))[:,None],cen[j],col)
    col=col*(1+.022*smooth(p,.0016,2)+.035*smooth(p,.06,4))[:,None]
    im[yy,xx,:3]=im[yy,xx,:3]*(1-wt)+np.clip(col,0,255)*wt; Image.fromarray(im.round().clip(0,255).astype('uint8')).save(R+f'body_{kind}_long.png')
# the folds
EL=.443
def h(q):
    a=np.abs(q[:,0]); g=lambda c,s:np.exp(-.5*((a-c)/s)**2); amp=.0005+.0016*g(EL,.05)+.0012*g(.215,.04)+.0008*g(.63,.04)
    ring=smooth(q*np.array([2.6,.8,.8]),.06,1); lng=smooth(q*np.array([.7,1.8,1.8])+7,.06,2); return amp*(np.abs(ring)*-1.2+.5*lng)
e=.0015; gr=np.stack([(h(p+d)-h(p-d))/(2*e) for d in np.eye(3)*e],1)
def unit(a): return a/np.maximum(1e-12,np.linalg.norm(a,axis=1,keepdims=True))
tu,tv=unit(TU[yy,xx]),unit(TV[yy,xx]); n=np.stack([-(gr*tu).sum(1),-(gr*tv).sum(1),np.ones(len(p))],1); n=unit(np.clip(n,-.7,1)); print('fold slope',np.percentile(np.abs(n[:,:2]).max(1),[50,95]).round(3))
im=np.asarray(Image.open(BK+'normal_long.png').convert('RGBA')).astype('f4'); im[yy,xx,:3]=im[yy,xx,:3]*(1-wt)+(n*127.5+127.5)*wt; Image.fromarray(im.round().clip(0,255).astype('uint8')).save(R+'normal_long.png')
