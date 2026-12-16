# what the game's own finished sheets measure, by category: the numbers the importer brings a new model to
from PIL import Image; import numpy as np, glob; Image.MAX_IMAGE_PIXELS=None
R='Assets/Benghazi/'
S={'weapon':[R+'Resources/Weapons/NATO/*_base.png',R+'Resources/Weapons/MG/*_base.png'],'vehicle':['Assets/Resources/Vehicles/*_base*.jpg',R+'Models/Vehicles/*_base.jpg',R+'Models/StreetPack/Ready/*_base.jpg'],
'building':[R+'Textures/PolyHaven2k/*_diff_2k.jpg']}
def st(a):
    a=a/255.; l=a@np.array([.2126,.7152,.0722]); mx=a.max(-1); mn=a.min(-1); s=np.where(mx>0,(mx-mn)/np.maximum(mx,1e-4),0)
    return [np.percentile(l,1),np.percentile(l,50),np.percentile(l,99),s.mean(),l.std()]
for k,g in S.items():
    A=[];M=[]
    for p in sum([glob.glob(x) for x in g],[]):
        i=Image.open(p).convert('RGB').resize((512,512)); A.append(st(np.asarray(i,float)))
        q=p.rsplit('_base',1)[0]+'_ms.png'
        try:
            m=np.asarray(Image.open(q).convert('RGBA').resize((512,512)),float)/255; M.append([m[...,0].mean(),m[...,1].mean(),np.percentile(m[...,1],2),m[...,3].mean(),np.percentile(m[...,3],98)])
        except Exception: pass
    print(k,len(A),'p1 p50 p99 sat std',np.round(np.median(A,0),3),'| ms',len(M),'metal occ occ2 smooth smooth98',np.round(np.median(M,0),3) if M else '')
