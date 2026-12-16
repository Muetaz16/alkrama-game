# THE HERO'S ARMS, LEAN AND MUSCLED (owner, 16 Dec 2026: "not bulk but a graceful, proportioned muscular shape: the shoulder,
# the deltoid, biceps and triceps, then the forearm"). The long-sleeved body in its bind pose is read from MeshDump; every point
# of the arm is taken in the arm's own round (how far along, which way round, how far out), the surface's slow shape is replaced
# by an anatomical one and the cloth's fine folds are kept. Points, triangles, bones and weights stay as they are; what comes
# out is a table of new places for the base mesh and for the BDULongForearm shape, put on the asset by Editor/HeroArmsApply.
#   python Tools/hero_arms.py <dump dir> <out.bin>
import sys, numpy as np
sys.path.insert(0,'D:/Alkarama/gfx_work')
from mload import load
from scipy.spatial import cKDTree
import scipy.sparse as sp
def sm(a,b,x): t=np.clip((x-a)/(b-a),0,1); return t*t*(3-2*t)
def g(x,m,s): return np.exp(-0.5*((x-m)/s)**2)
def ad(a,b): return (a-b+180)%360-180
# the outline in mm: q 0..1 the upper arm (shoulder to elbow), 1..2 the forearm; th degrees, 0 front (biceps), 90 up/outer (deltoid), 180 back (triceps), -90 under
KN=[-.3,0,.15,.3,.45,.6,.75,.9,1.0,1.12,1.25,1.4,1.55,1.7,1.85,2.0]; KR=[67,67,64,59.5,57,56,54.5,51,48.5,51.5,53,50,45.5,40.5,37,35.5]      # (owner, 16 Dec 2026: "the arms look thin" - an athlete's 37-38 cm upper arm and 31-32 cm forearm in the sleeve)
def target(q,th,cloth):
    r=np.interp(q,KN,KR)
    r=r+ 24*g(q,.10,.17)*g(ad(th,90),0,58)                 # the deltoid's middle head, out on the shoulder, gone by its insertion at .42
    r=r+ 12*g(q,.10,.16)*(g(ad(th,25),0,34)+g(ad(th,155),0,34))   # its front and rear heads
    r=r- 3.0*g(q,.44,.07)*g(ad(th,90),0,40)                # the notch where it ends
    r=r+ 10.5*g(q,.60,.15)*g(ad(th,-5),0,42)               # biceps
    r=r+ 9.5*g(q,.50,.17)*g(ad(th,178),0,42)               # triceps, its belly higher
    r=r+ 2.0*g(q,.72,.12)*g(ad(th,150),0,25)
    r=r- 2.5*g(q,.58,.18)*g(ad(th,90),0,22)                # the groove between them on the outside
    r=r+ 4.0*g(q,.99,.05)*g(ad(th,180),0,28)               # the point of the elbow
    r=r+ 6.0*g(q,1.17,.12)*g(ad(th,55),0,40)               # brachioradialis
    r=r+ 4.5*g(q,1.24,.15)*g(ad(th,170),0,45)              # the extensors
    r=r+ 3.5*g(q,1.24,.14)*g(ad(th,-60),0,45)              # the flexors
    return (r+cloth)/1000
def solve(m,v,side,cloth,keep):
    """new places of v for one arm; keep: how much of the fine relief stays"""
    ids=(32,33,34) if side=='R' else (8,9,10); s,e,w=[m['bind'][i][:3,3] for i in ids]; L1,L2=np.linalg.norm(e-s),np.linalg.norm(w-e)
    W=lambda i:((m['bi']==i)*m['bw']).sum(1)
    clav=W(31 if side=='R' else 7); hand=W(ids[2])
    for i,n in enumerate(m['bones']):
        if n.startswith('mixamorig:'+('Right' if side=='R' else 'Left')+'Hand') and i!=ids[2]: hand=hand+W(i)
    arm=W(ids[0])+W(ids[1])
    u1,u2=(e-s)/L1,(w-e)/L2
    t1=(v-s)@u1/L1; t2=(v-e)@u2/L2; q=np.where(t1<1,t1,1+np.clip(t2,0,None)); q=np.where((t1>=1)&(t2<0),1.0,q)
    # the frame and the bone line at q
    def line(q): q=q[:,None]; return np.where(q<1,s+(e-s)*q,e+(w-e)*(q-1))
    k=sm(.85,1.15,q)[:,None]; u=u1*(1-k)+u2*k; u/=np.linalg.norm(u,axis=1,keepdims=True)
    f=np.array([0,0,1.])-u*u[:,2:3]; f/=np.linalg.norm(f,axis=1,keepdims=True); o=np.array([0,1.,0])-u*u[:,1:2]; o-=f*(o*f).sum(1,keepdims=True); o/=np.linalg.norm(o,axis=1,keepdims=True)
    d=v-line(q); x=(d*f).sum(1); y=(d*o).sum(1)
    sel=(arm+hand*0.0>0.35)&(np.hypot(x,y)<0.13)&(q>-.12)&(q<2.02)
    # the middle of the sleeve as it is, slice by slice
    qs=np.linspace(0.1,1.98,48); cx,cy=[],[]
    for a in qs:
        z=sel&(np.abs(q-a)<.04); cx.append((np.percentile(x[z],2)+np.percentile(x[z],98))/2); cy.append((np.percentile(y[z],2)+np.percentile(y[z],98))/2)
    ker=g(qs[:,None]-qs[None],0,.10); ker/=ker.sum(1,keepdims=True); cx,cy=ker@np.array(cx),ker@np.array(cy)
    ox,oy=np.interp(q,qs,cx),np.interp(q,qs,cy)
    # the new middle: nearly on the bone through the arm, back to the sleeve's own at the cuff
    c=sm(1.62,1.90,q); nx=ox*(.30+.70*c); ny=oy*(.45+.55*c)
    th=np.degrees(np.arctan2(y-oy,x-ox)); r=np.hypot(x-ox,y-oy)
    # its slow shape: a kernel mean over (q, th)
    ix=np.flatnonzero(sel); P=np.c_[q[ix]/.10,np.cos(np.radians(th[ix]))*2.2,np.sin(np.radians(th[ix]))*2.2]; T=cKDTree(P); low=r.copy()
    sub=ix
    nb=T.query_ball_point(P,1.6)
    for j,l in enumerate(nb):
        dd=((P[l]-P[j])**2).sum(1); ww=np.exp(-dd/0.5); low[sub[j]]=(ww*r[ix[l]]).sum()/ww.sum()
    det=np.clip((r-low),-.0045,.0045)*keep*(1-.9*g(q,1.0,.035))
    nr=target(q,th,cloth)+det
    cs,sn=np.cos(np.radians(th)),np.sin(np.radians(th))
    p=line(q)+f*(nx+nr*cs)[:,None]+o*(ny+nr*sn)[:,None]
    # how much of it: all along the arm, eased into the trunk at the shoulder and into the cuff and glove at the wrist
    mk=sel*sm(.25,.60,arm)*sm(-.12,.06,q)*(1-sm(1.72,1.90,q))
    return p,mk,q,sel
def weld(v):
    key=np.round(v*8000).astype(np.int64); _,ix,inv=np.unique(key,axis=0,return_index=True,return_inverse=True); return ix,inv.reshape(-1)
def relax(m,v,mask,n,lam):
    """umbrella smoothing over the welded surface where mask > 0"""
    ix,inv=weld(m['v']); t=inv[m['t']]; N=len(ix); E=np.r_[t[:,[0,1]],t[:,[1,2]],t[:,[2,0]]]; E=np.r_[E,E[:,::-1]]
    A=sp.csr_matrix((np.ones(len(E)),(E[:,0],E[:,1])),(N,N)); A.data[:]=1; D=np.maximum(1,np.asarray(A.sum(1)).ravel())
    cnt=np.bincount(inv); V=np.stack([np.bincount(inv,v[:,i])/cnt for i in range(3)],1); V0=V.copy(); M=(np.bincount(inv,mask)/cnt)[:,None]
    for _ in range(n): V=V+M*lam*((A@V)/D[:,None]-V); V=V-M*lam*.35*((A@V)/D[:,None]-V)*0
    return v+(V-V0)[inv]
def normals(m,a):
    ix,inv=weld(m['v']); t=inv[m['t']]; V=a[ix]; fn=np.cross(V[t[:,1]]-V[t[:,0]],V[t[:,2]]-V[t[:,0]]); N=np.zeros_like(V)
    for k in range(3): np.add.at(N,t[:,k],fn)
    N/=np.maximum(1e-12,np.linalg.norm(N,axis=1,keepdims=True)); N=N[inv]
    if (N*m['n']).sum(1).mean()<0: N=-N
    return N
def cap(m,a):
    """the shoulder's cap shaped where it is seen - the arm down and forward in the aim, not out in the T: the surface round the line
    from his own shoulder joint to the elbow is brought to a rounded deltoid, smoothed there, and taken back to the bind pose"""
    from armpose import mats,AIM
    X,MX=mats(m,**AIM); vh=np.c_[a,np.ones(len(a))]; P=np.einsum('nij,nj->ni',MX,vh)[:,:3]; P0=P.copy()
    for sd,sg,(ic,ia,il),off in (('R',1,(31,32,33),(.0463,.0317,-.0196)),('L',-1,(7,8,9),(-.0486,.0317,-.0171))):
        at=lambda i,p:(X[i]@np.append(p,1))[:3]
        j=m['bind'][ia][:3,3]; S=.5*at(ic,j+np.array(off)*.8)+.5*at(ia,j+np.array(off)*.5); E=at(il,m['bind'][il][:3,3])
        u=(E-S)/np.linalg.norm(E-S); Lg=np.linalg.norm(E-S); la=np.array([sg,0,0.])-u*u[0]*sg; la/=np.linalg.norm(la); fr=np.cross(u,la); fr*=np.sign(fr[2])
        d=P-S; q=d@u/Lg; x=d@la; y=d@fr; r=np.hypot(x,y); th=np.degrees(np.arctan2(y,x))          # 0 out to his side, 90 front, -90 back
        wa=((m['bi']==ia)*m['bw']).sum(1); wc=((m['bi']==ic)*m['bw']).sum(1)
        R=(np.interp(q,[-.25,0,.12,.25,.40,.55],[70,70,68,64,57,55])+4*g(q,.13,.15)*g(ad(th,0),0,50))/1000
        top=np.clip(-q*Lg/.075,0,1); R=R*np.sqrt(np.clip(1-top**2*.6,0.05,1))                          # closed over the top like a ball
        dirw=sm(-.45,.15,np.cos(np.radians(th)))                                                       # not the side against the ribs
        mk=sm(.20,.55,wa+.55*wc)*sm(-.24,-.10,q)*(1-sm(.34,.50,q))*dirw*(np.sign(a[:,0])==sg)*sm(.150,.175,np.abs(a[:,0]))*(r<.12)
        nr=r+(R-r)*mk*.85; P=S+np.outer(d@u,u)+np.outer(nr*np.cos(np.radians(th)),la)+np.outer(nr*np.sin(np.radians(th)),fr)
        P=np.where((mk>0)[:,None],P,P0); P=relax(m,P,np.clip(mk*1.3,0,1)*.9,14,.5); P0=P.copy()
    # the narrow tongue of cloth over the top of the shoulder, between two grooves: the whole yoke outside the vest's strap
    # eased into one slope from the strap to the deltoid (in the aim, where it is seen), then the cap laid once more
    for sd,sg,(ic,ia,il),off in (('R',1,(31,32,33),(.0463,.0317,-.0196)),('L',-1,(7,8,9),(-.0486,.0317,-.0171))):
        j=m['bind'][ia][:3,3]; S=(X[ia]@np.append(j+np.array([sg*.005,.035,0]),1))[:3]; ok=(1-sm(.095,.150,np.linalg.norm(P-S,axis=1)))*sm(.160,.176,sg*m['v'][:,0])
        Q=relax(m,P,ok,240,.5)
        # (an eased surface sinks: given back its fullness - 9 mm out along its own normal at the middle of it)
        n=normals(m,Q); c=Q-(S-np.array([0,.07,0])); n*=np.sign((n*c).sum(1,keepdims=True)+1e-9); P=relax(m,Q+n*(.010*ok*sm(.2,.8,ok))[:,None],ok,25,.5)
    Mi=np.linalg.inv(MX); back=np.einsum('nij,nj->ni',Mi,np.c_[P,np.ones(len(P))])[:,:3]
    # (held to 40 mm softly and the moves themselves eased over the cloth, so the arm held out to the side shows no step)
    D=back-a; mv=np.linalg.norm(D,axis=1); D=D/(1+(mv/.040)**4)[:,None]**.25; near=np.ones(len(a))*(np.abs(a[:,0])>.150)*(np.abs(a[:,0])<.42); D=relax(m,D,near,45,.5); return a+D
def shape(m,muscle=.5):
    S=m['shape']; roll=m['v']+S['BDUUpperSleeve']+muscle*S['HeroMuscleArms']; long_=roll+S['SleevesDown']+S['BDULongForearm']
    nl,nr=long_.copy(),roll.copy()
    for sd in 'RL':
        p,mk,q,sel=solve(m,long_,sd,1.5,.75); nl+= (p-long_)*mk[:,None]
        # the rolled hem, folded under itself above the elbow, still stood there as a ring once the sleeve was down: its points
        # are spread out evenly between the cloth on either side and laid back on the arm's round
        x=(1 if sd=='R' else -1)*m['v'][:,0]; ring=((x>.385)&(x<.495)).astype(float); flat=relax(m,nl,ring,2500,.5)
        wide=sm(.33,.37,x)*(1-sm(.52,.56,x))
        for n in (60,40,20):
            flat=relax(m,flat,wide,n,.5); p,mk3,_,_=solve(m,flat,sd,1.5,.0); flat=flat+(p-flat)*(wide*(mk3>.5))[:,None]
        nl=flat
        p2,mk2,q2,sel2=solve(m,roll,sd,-3.5,1.0)
        fore=sm(.92,1.10,q)*sel               # the forearm bare (sleeves rolled): its own, leaner
        nr+= ((p2-roll)*mk2[:,None])*fore[:,None]+((p-long_)*mk[:,None])*((1-fore)*sel)[:,None]
    # the shelf over the shoulder and the pleats round the arm's hole: eased (not the vest's straps)
    for sd,sg in (('R',1),('L',-1)):
        j=m['bind'][32 if sd=='R' else 8][:3,3]; d=np.linalg.norm((m['v']-(j+np.array([sg*.005,.025,0])))*[1,.9,.9],axis=1)
        x=sg*m['v'][:,0]; mask=(1-sm(.075,.125,d))*sm(.150,.178,x)
        for a in (nl,nr): a[:]=relax(m,a,mask,60,.5)
    d=cap(m,nl)-nl; return nl+d,nr+d
if __name__=='__main__':
    m=load('body'); nl,nr=shape(m); S=m['shape']; 
    base=nr-S['BDUUpperSleeve']-.5*S['HeroMuscleArms']; lf=nl-base-S['SleevesDown']-S['BDUUpperSleeve']-.5*S['HeroMuscleArms']
    print('moved',(np.linalg.norm(base-m['v'],axis=1)>1e-5).sum(),'most mm',np.linalg.norm(nl-(m['v']+S['SleevesDown']+S['BDUUpperSleeve']+S['BDULongForearm']+.5*S['HeroMuscleArms']),axis=1).max()*1000)
    mv=np.linalg.norm(nl-(m['v']+S['SleevesDown']+S['BDUUpperSleeve']+S['BDULongForearm']+.5*S['HeroMuscleArms']),axis=1); k=sm(.0002,.0015,mv)[:,None]
    nn=m['n']*(1-k)+normals(m,nl)*k; nn/=np.linalg.norm(nn,axis=1,keepdims=True)
    np.r_[np.array([len(base)],'<i4').view('<f4'),base.astype('<f4').ravel(),lf.astype('<f4').ravel(),nn.astype('<f4').ravel()].astype('<f4').tofile('D:/Alkarama/gfx_work/dump/arms.bin')
    from armpose import pose,AIM
    np.savez('D:/Alkarama/gfx_work/dump/pose_new.npz',T=nl,P=pose(m,nl,**AIM),t=m['t'],uv=m['uv'])
