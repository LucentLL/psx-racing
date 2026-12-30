# uc/signfix.py DATA FROM [TO] : the right width of the streets put in by hand (pieces FROM..) is a positive number in both lane plans; in place, everything else byte for byte
import sys,struct,numpy as np; sys.path[:0]=['uc','.','D:/Claude Code/scratch_1224/ground']; import streetfile as F
D=sys.argv[1]; a=int(sys.argv[2]); k=F.Kit(D); R=D+'/Assets/PSXRacing/Resources/'
for q in k.lane:
    f=R+'charlotte_%s.bytes'%q; b=open(f,'rb').read(); n=0; c=b
    L=k.lane[q][0]; pos=c.find(b''.join(L[:3])); assert pos>0; o=pos; out=[]
    for e,r in enumerate(L):
        assert c[o:o+len(r)]==r,(q,e); o+=len(r); h,kn=k.lrec(r,k.L(e))
        if e>=a and kn is not None and (kn[1][:,1]<0).any() and (kn[1][:,1]>-32000).all():
            v=kn[1].copy(); v[:,1]=np.abs(v[:,1]); r=r[:len(r)-v.size*2]+v.astype('<i2').tobytes(); n+=1
        out.append(r)
    d=c[:pos]+b''.join(out)+c[o:]; assert len(d)==len(b); open(f,'wb').write(d); print(q,n,'streets put right')
