# exitroom.py TABLE.. : sure rows beside an exit ("e" in the reading; that lane is not counted, so its solid line may stand in for a lane line that is worn away: 7362 at 41 m, sample of 12-30 02:02).
# On the side away from the exit the roadway's edge line has to stand one lane (2.4-4.9 m) from the last line; stands it two lanes away (5.4-8.8 m) the row is "exit line". Only takes the "sure" away.
import sys,csv,collections,glob; FS=sys.argv[1:]
src=open('photolines.py',encoding='utf-8').read(); src=src[:src.index('\nTG=collections.defaultdict(set)')]
rd=collections.defaultdict(list)
for f in glob.glob('rd10/*.txt'):
    for l in open(f,encoding='utf-8',errors='replace'):
        p=l.strip().split('|')
        if len(p)>4 and p[0].isdigit():
            t=p[3].split('##')[0].split()
            if 'e' in t: rd[int(p[0])].append((float(p[1]),float(p[2]),t.index('e')>0))   # True: the exit is on the right
AL={f:list(csv.reader(open(f,encoding='utf-8'),delimiter='\t')) for f in FS}; W=collections.defaultdict(list)
for f,T in AL.items():
    for r in T[1:]:
        if r[5]=='1' and r[2] not in('','-'):
            for a,b,ri in rd.get(int(r[0]),()):
                if a-1<=float(r[1])<=b+1: W[int(r[0])].append((r,ri)); break
sys.argv=['x','C:/Users/mcgee/PSXWork/medians145/cs/out/lp57_f9.bytes',','.join(map(str,W)),'x']; exec(compile(src,'photolines','exec'))
def share(H,s,s0,v0,v1):
    q=np.nonzero(np.abs(s-s0)<=7)[0]; a,b=max(0,iv(v0)),min(W0-1,iv(v1))+1; h=maximum_filter1d(H[q],3,axis=1); sm=s[q]-s0; o=np.zeros(b-a); lim=max(6.,3*np.median(np.abs(H[q]))+4)
    for f in SL: X=(np.arange(a,b)[None,:]+np.round(sm*f/DV).astype(int)[:,None]).clip(0,W0-1); o=np.maximum(o,(np.take_along_axis(h,X,1)>lim).mean(0))
    return float(o.max())
n=k=0
for i,rows in W.items():
    s,O=strip(i,c.L[i]); H=stripes(O.mean(2),60); H2=stripes((O[...,0]+O[...,1])/2-O[...,2]+.5*O.mean(2),60)
    for r,ri in rows:
        x=float(r[1]); vs=[float(z) for z in r[2].split()]; g=1 if ri==(r[6]=='ab') else -1; v=max(vs) if g>0 else min(vs); n+=1
        q=[max(share(h,s,x,*sorted((v+g*a,v+g*b))) for h in(H,H2)) for a,b in((2.4,4.9),(5.4,8.8))]
        if q[1]>=.6 and q[0]<.6: r[5]='0'; r[10]='exit line'; k+=1; print(i,x,r[2],r[6],'one lane away %.2f, two %.2f'%tuple(q))
for f,T in AL.items(): csv.writer(open(f,'w',encoding='utf-8',newline=''),delimiter='\t',lineterminator='\n').writerows(T)
print('%d sure rows beside an exit, %d taken back'%(n,k))
