# armphoto.py <file.json> <stage> <out.jpg> <road station,...> [metres out=50] : the photo along side roads from their mouth outward (left clean, right with the laid paint and the road's own middle and edges), to read their lines from
import sys,json,numpy as np; A=sys.argv[:]; sys.argv=['x',A[2]]; from stages import *; import strip as ST; from sheets import SHIFT
st=Stage(A[2]); SH=SHIFT.get(A[2],(-.5,1.5)); d=json.load(open(A[1])); P=12; F=ImageFont.truetype('arial.ttf',15); L=float(A[5]) if len(A)>5 else 50; rows=[]; B=14.; V=9.
for want in A[4].split(','):
    r=min(d['roads'],key=lambda r:abs(r['st']-float(want))); q=np.array(r['xz'],float).reshape(-1,2); t0=q[3]-q[0]; t0/=np.hypot(*t0); q=np.vstack([q[0]-t0*B,q]); s=np.r_[0,np.cumsum(np.hypot(*np.diff(q,axis=0).T))]-B
    S=np.arange(-B,min(L,s[-1]),1/P); C=np.stack([np.interp(S,s,q[:,k]) for k in(0,1)],1); T=np.gradient(C,axis=0); W=int(2*P)*2+1; T=np.stack([np.convolve(np.pad(T[:,k],W//2,'edge'),np.ones(W)/W,'valid') for k in(0,1)],1); T/=np.hypot(*T.T)[:,None]; N=np.stack([T[:,1],-T[:,0]],1); lat=np.arange(V,-V,-1/P)
    X=C[None]+lat[:,None,None]*N[None]; im=Image.fromarray(ST.sample(st,X[:,:,0]+SH[0],X[:,:,1]+SH[1],12)); b=im.copy(); g=ImageDraw.Draw(b); p=lambda s,l:((s+B)*P,(V-l)*P)
    for l,c in((0,(0,255,255)),(r['w']/2,(255,120,0)),(-r['w']/2,(255,120,0))): g.line([p(0,l),p(L,l)],fill=c)
    for part in d['parts']:
        if part['m'] not in('yellow','white') or not len(part['v']): continue
        v=np.array(part['v']).reshape(-1,3)[:,[0,2]]; near=(np.abs(v-q[1])<B+3).all(1); I=np.array(part['t']).reshape(-1,3); I=I[near[I].all(1)]
        for t3 in I: a=v[t3]-q[1]; u=T[int(B*P)]; g.polygon([p(x@u,x@np.array([u[1],-u[0]])) for x in a],outline=(255,0,255) if part['m']=='yellow' else (0,255,0))
    for k in range(0,int(L),10): g.text(p(k,V-.2),str(k),fill=(255,255,0),font=F)
    o=Image.new('RGB',(im.width,im.height*2+24)); g=ImageDraw.Draw(o); g.text((4,2),'%d m %s  w %.1f centre %d'%(r['st'],r['name'] or r['cls'],r['w'],r['centre']),fill='white',font=F); o.paste(im,(0,22)); o.paste(b,(0,im.height+24)); rows.append(o)
n=2; W=max(r.width for r in rows)+6; H=max(r.height for r in rows)+4; o=Image.new('RGB',(W*n,H*((len(rows)+n-1)//n)))
for i,r in enumerate(rows): o.paste(r,(W*(i%n),H*(i//n)))
o.save(A[3],quality=88); print(o.size)
