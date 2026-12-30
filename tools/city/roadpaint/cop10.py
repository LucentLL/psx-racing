# cop10.py OLD NEW FILE.txt.. : more curb openings (kind 0) and curbs the photo shows closed (kind 2) into charlotte_curbopen.bytes; entries of these files only once
import re,struct,sys
b=open(sys.argv[1],'rb').read(); n,=struct.unpack_from('<i',b,8); Q=[struct.unpack_from('<8f',b,12+32*i) for i in range(n)]; K=list(b[12+32*n:]); K+=[0]*(n-len(K)); m=0
for f in sys.argv[3:]:
    for l in open(f):
        l=l.split('#')[0]
        if ' kind ' not in l: continue
        h,t=l.split(' kind ',1); t=t.split(); k=int(t[0])
        if 'from' in t:   # a stretch of curb: patch 1.5 m to both sides... of its line, out to 3 m behind
            a,c=[tuple(map(float,w.split(','))) for w in t if ',' in w]; d=(c[0]-a[0],c[1]-a[1]); L=(d[0]**2+d[1]**2)**.5; u=(-d[1]/L,d[0]/L); w=3.
            q=[a[0]-u[0]*w,a[1]-u[1]*w,c[0]-u[0]*w,c[1]-u[1]*w,c[0]+u[0]*w,c[1]+u[1]*w,a[0]+u[0]*w,a[1]+u[1]*w]
        else: q=[float(x) for w in t[1:5] for x in w.split(',')]
        assert len(q)==8; q=struct.unpack('<8f',struct.pack('<8f',*q))
        if q in Q: continue
        Q.append(q); K.append(k); m+=1; print(h.split()[0:2],'kind',k,'%.1f %.1f'%q[:2])
open(sys.argv[2],'wb').write(b[:8]+struct.pack('<i',len(Q))+b''.join(struct.pack('<8f',*q) for q in Q)+bytes(K)); print(n,'+',m)
