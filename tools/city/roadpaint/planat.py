# planat.py PLAN x,z.. : shapes of the paint plan within 2.5 m
import sys,struct,numpy as np
sys.argv0=sys.argv; b=open(sys.argv[1],'rb').read(); p=8; S=[]
for ps in range(2):
    n,=struct.unpack_from('<i',b,p); p+=4
    for i in range(n):
        k,c=b[p],b[p+1]; p+=2; q=np.frombuffer(b,'<f4',2*k,p).reshape(-1,2).astype(float); p+=8*k; a=struct.unpack_from('<ffffff',b,p); p+=24
        if ps: S.append((i,c,q,a))
for w in sys.argv[2:]:
    x=np.array(list(map(float,w.split(',')))); print(w)
    for i,c,q,a in S:
        m=q.mean(0); d=np.hypot(*(q-x).T).min(); L=np.hypot(*(q-np.roll(q,1,0)).T).max()
        if d<2.5: print('  ',i,'WY'[c],'L%.2f'%L,'n%d'%len(q),q.round(2).tolist())
