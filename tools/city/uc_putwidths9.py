# uc/putwidths9.py DATA [TABLE] : the widths read from the photo (uc/photo_widths9.tsv) go into the records of the new streets in both lane plans, in place, record length unchanged. Also run after a new lane plan of LANES came in.
import sys,json,numpy as np; sys.path[:0]=['uc','.','D:/Claude Code/scratch_1224/ground']; import streetfile as F
D=sys.argv[1]; T={}; S=json.load(open('uc/set9b.json'))['streets']; FT=.3048
for l in open(sys.argv[2] if len(sys.argv)>2 else 'uc/photo_widths9.tsv',encoding='utf-8'):
    if l[0]!='#' and l.strip(): n,*v=l.split('\t'); T.setdefault(S[n]['piece'],[]).append([float(q) for q in v])
k=F.Kit(D); R=D+'/Assets/PSXRacing/Resources/'
for q in k.lane:
    f=R+'charlotte_%s.bytes'%q; c=open(f,'rb').read(); L=k.lane[q][0]; j=b''.join(L); p=c.find(j); assert p>0; out=list(L)
    for e,W in T.items():
        W=np.array(W); r=L[e]; h,kn=k.lrec(r,k.L(e)); s=np.asarray(kn[0],float); v=np.stack([np.interp(s,W[:,0],W[:,1])*FT*100,np.interp(s,W[:,0],W[:,2])*FT*100,-np.interp(s,W[:,0],W[:,3])*FT*100],1).round().astype('<i2'); assert v.shape==kn[1].shape,(e,v.shape,kn[1].shape); out[e]=r[:len(r)-v.size*2]+v.tobytes()
    d=c[:p]+b''.join(out)+c[p+len(j):]; assert len(d)==len(c); open(f,'wb').write(d); print(q,len(T),'streets')
