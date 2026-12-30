# putpaint.py BASE.bytes NEW.bytes ROWS.txt [OUT.tsv] : lane lines and arrows as read on the photo (TRNS kinds 29 and 30, CityMeshes.ReadPaint.cs) into a lane plan; ROWS as in tmp/readpaint_eastway.txt
import sys,struct; A=sys.argv[1:]; sys.argv=['x']; from street import *
l=Lanes(A[0]); R,rest=rules(l); ST={'b':0,'s':1,'d':2,'n':3}; new=[]
for w in open(A[2],encoding='utf-8'):
    if w.startswith('#') or not w.strip(): continue
    i,ln,ar=[q.strip() for q in w.split(';')]; back=i.startswith('<'); i=int(i.lstrip('< ')); tr=1 if back else 0
    for q in ln.split(): k,s,ab=q.split(':'); a,b=map(float,ab.split('-')); new.append((i,tr,int(k)*8+ST[s],29,a,b))
    for q in ar.split():
        k,z=q.split(':'); g,m=z.split('@'); o=g.endswith('!'); g=g.rstrip('!'); new.append((i,tr,int(k)+(16 if o else 0),30,float(m),float(('l' in g)*1+('t' in g)*2+('r' in g)*4)))
ids={(r[0],r[1]) for r in new}; R=[r for r in R if not(r[3] in(29,30) and (r[0],r[1]) in ids)]+new
l.t=b'TRNS'+struct.pack('<i',len(R))+b''.join(struct.pack('<iBBBff',*r) for r in R)+rest; l.write(A[1])
if len(A)>3: open(A[3],'w').write('piece\ttraffic\tside\tkind\ta0\ta1\n'+''.join('%d\t%d\t%d\t%d\t%.1f\t%.1f\n'%r for r in new))
print(len(new),'rows on',len(ids),'pieces;',sum(r[3]==29 for r in new),'lines',sum(r[3]==30 and r[5]>0 for r in new),'arrows')
