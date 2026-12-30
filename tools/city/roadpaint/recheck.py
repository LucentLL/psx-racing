# recheck.py TABLE OUT [MEASURES.tsv] : every SURE row of a table of photolines.py looked at once more on the photo (12-29 23:15, after 3 of 64 places were wrong). Only takes the "sure" away, never moves a line.
#  covered       : the reading of this stretch was carried under a bridge or trees (grade U in rd10)            (2872: rails on the bridge read as lane lines)
#  not yellow    : two-way piece, the middle line has no yellow tint: it is a white line                        (13648: the lane line was taken for the middle)
#  solid beside  : 0.4 to 1.3 m beside a chosen line stands one painted over a much longer share of the 14 m    (13641: an arrow pulled the line 0.7 m off the solid one)
import sys,csv,collections,os; TB,RO=sys.argv[1:3]; MS=sys.argv[3] if len(sys.argv)>3 else None
src=open('photolines.py',encoding='utf-8').read(); src=src[:src.index('\nTG=collections.defaultdict(set)')]
T=list(csv.reader(open(TB,encoding='utf-8'),delimiter='\t')); D=collections.defaultdict(list)
for r in T[1:]:
    if r[5]=='1' and r[2] not in('','-'): D[int(r[0])].append(r)
DONE=MS and os.path.exists(MS)   # the measures are there already: only the last step
sys.argv=['x','C:/Users/mcgee/PSXWork/medians145/cs/out/lp57_f9.bytes',','.join(map(str,D)),'x']; exec(compile(src,'photolines','exec'))
def share(H,s,s0,v0,v1):   # best share of 14 m that is painted, per place v in v0..v1, over the slants
    q=np.nonzero(np.abs(s-s0)<=7)[0]; a,b=iv(v0),iv(v1)+1; h=maximum_filter1d(H[q],3,axis=1); sm=s[q]-s0; o=np.zeros(b-a)
    lim=max(6.,3*np.median(np.abs(H[q]))+4)
    for f in SL: X=(np.arange(a,b)[None,:]+np.round(sm*f/DV).astype(int)[:,None]).clip(0,W0-1); o=np.maximum(o,(np.take_along_axis(h,X,1)>lim).mean(0))
    return o
def col(O,H,s,s0,v,w=6):   # red minus blue of the paint against the asphalt beside, brightest third within 14 m
    q=np.nonzero(np.abs(s-s0)<=7)[0]; k=iv(v); a=max(0,k-w); h=H[q][:,a:k+w+1]; c=h.argmax(1); m=h.max(1); t=np.argsort(-m)[:max(4,len(q)//3)]; X=a+c[t]; r=q[t]; bg=(O[r,np.clip(X-14,0,W0-1)]+O[r,np.clip(X+14,0,W0-1)])/2; d=(O[r,X]-bg).mean(0); return float((d[0]-d[2])/max(8.,d.mean())),float(m[t].mean())
GR=collections.defaultdict(list)
import glob
for l in open('rd10/race7.txt',encoding='utf-8') if 'race' in TB else (z for f in glob.glob('rd10/*.txt') for z in open(f,encoding='utf-8')):
    q=l.rstrip('\n').split('|')
    if len(q)>4 and q[0].isdigit() and q[4].startswith('U'): GR[int(q[0])].append((float(q[1]),float(q[2])))
K=collections.Counter(); M=[]
if DONE:
    F=lambda z: '' if z=='' else float(z)
    MM={(int(r[0]),r[1],r[2]):(int(r[0]),r[1],r[2],r[3],r[4],F(r[5]),F(r[6]),float(r[7]),r[8]) for r in list(csv.reader(open(MS,encoding='utf-8'),delimiter='\t'))[1:]}
    for i,rows in D.items():
        for r in rows: M.append(MM[i,r[1],r[6]]); r.append(M[-1])
else:
    for i,rows in D.items():
        L=c.L[i]; s,O=strip(i,L); B=O.mean(2); H1=stripes(B,60); H2=stripes((O[...,0]+O[...,1])/2-O[...,2]+.5*B,60)
        for r in rows:
            x=float(r[1]); vs=[float(z) for z in r[2].split()]; why=''; ty=tw=''; sb=0.
            if any(a-.5<=x<=b+.5 for a,b in GR.get(i,())): why='covered'
            if r[3] not in('','-') and not c.E[i]['oneway']:
                ty,_=col(O,H2,s,x,float(r[3]),8); tw=float(np.median([col(O,H1,s,x,v)[0] for v in vs]))
            for v in vs:
                z=share(H1,s,x,v-1.3,v+1.3); n=len(z)//2; g=int(.4/DV); own=z[max(0,n-3):n+4].max(); o=max(z[:n-g].max(),z[n+g+1:].max()); sb=max(sb,o-own if o>.6 else 0)
            M.append((i,r[1],r[6],r[2],r[3],'' if ty=='' else round(ty,3),'' if tw=='' else round(tw,3),round(sb,2),why)); r.append(M[-1])
    csv.writer(open(MS or 'tmp/recheck_m.tsv','w',newline='',encoding='utf-8'),delimiter='\t').writerows([('edge','s','dir','lines','yellow','tint_yellow','tint_white','solid_beside','why')]+M); print(len(M),'rows measured')
PM={}
for i in D:
    z=[m[5]-m[6] for m in M if m[0]==i and m[5]!='']; PM[i]=np.median(z) if z else 9
for i,rows in D.items():
    for r in rows:
        m=r.pop(); w=m[8]
        if not w and m[5]!='' and (PM[i]<.07 or m[5]-m[6]<.045): w='not yellow'
        if not w and m[7]>.25: w='solid beside'
        if w: r[5]='0'; r[10]=w; K[w]+=1
csv.writer(open(RO,'w',newline='',encoding='utf-8'),delimiter='\t').writerows(T); print('sure',len(M),'->',sum(r[5]=='1' for r in T[1:]),dict(K))
