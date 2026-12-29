# two10.py : my counts against MEDIANS' machine reading (second, independent reader): in every stretch of 20 m and more, the lines the machine saw on the own half, joined to chains of lane spacing
import sys,glob,re,csv,collections; sys.argv=['x']; exec(open('rdplan.py').read().split("\nif __name__=='__main__':")[0])
cell=collections.defaultdict(list)
def mids(i,st=20.): Q=c.P[i]; L=cum(Q)[-1]; s=np.arange(min(5,L/2),L,st); return s,at(Q,s)
for i,e in enumerate(c.E):
    if not e['link'] and e['name']:
        for q in mids(i,10.)[1]: cell[(e['name'],int(q[0]//50),int(q[1]//50))].append((i,q))
def twin(i,a,b):
    o=[]
    for s in np.arange(a,b,10.):
        q=at(c.P[i],np.array([s]))[0]; t=tan(c.P[i],s); n=np.array([-t[1],t[0]]); w=[]
        for dx in(-1,0,1):
            for dz in(-1,0,1):
                for j,z in cell.get((c.E[i]['name'],int(q[0]//50)+dx,int(q[1]//50)+dz),()):
                    if j!=i and abs((z-q)@t)<6 and 4<abs((z-q)@n)<45: w.append(float((z-q)@n))
        if w: o.append(min(w,key=abs))
    return float(np.median(o)) if o else None
D=collections.defaultdict(list)
for f in glob.glob('C:/Users/mcgee/PSXWork/batch1/from_medians/midblock/machine/*.tsv'):
    for ln in open(f,encoding='utf-8'):
        q=ln.rstrip('\n').split('\t')
        if q[0]!='LINE': continue
        p=[z.split(':') for z in q[6].split()]; D[int(q[1])].append((q[3],[(float(a),float(b),h=='seen') for a,b,h in p]))
print(len(D),'pieces read by the machine')
WALL={10453:6.0,13877:6.5}   # lines further left than this lie beyond the median wall (bus and express lanes), seen on the photo
C=collections.Counter(); out=[]
for i in sorted(D):
    if not c.E[i]['oneway'] or i not in R: continue
    for a,b,x,g,n,f in merge(i):
        if x=='J' or '?' in x or '<' in x or b-a<10: continue
        CH='open' in n or ' end' in n or 'joins' in n or 'worn away' in n   # the count changes inside: the machine may see the line of the lane that comes or goes, or not
        q=cnt(x); lanes=sum(q[:3]); L=[]
        for k,P in D[i]:
            v=[(o,h) for s,o,h in P if a+min(3,(b-a)/6)<=s<=b-min(3,(b-a)/6)]
            if len(v)*2>=.4*(b-a) and sum(h for o,h in v)>=.35*len(v): L.append((float(np.median([o for o,h in v])),k))
        L=[z for z in L if z[0]<WALL.get(i,99)]; L=sorted(L,reverse=True); best=[]
        tw=twin(i,a,b); L=[z for z in L if abs(z[0])<13 and (tw is None or (z[0]<tw/2+.6 if tw>0 else z[0]>tw/2-.6))]
        cur=[]
        for z in L:
            if cur and cur[-1][0]-z[0]<2.4: continue
            if cur and cur[-1][0]-z[0]>4.4: cur=[]
            cur=cur+[z]
            if len(cur)>len(best): best=cur
        m=len(best); inner=lanes-1
        k='agree' if inner<=m<=lanes+1+CH*(1+('both' in n)) else 'machine sees fewer lines' if m<inner else 'machine sees more lines'
        C[k]+=b-a; out.append((k,i,c.E[i]['name'],round(a),round(b),x,m,' '.join('%.1f%s'%(z[0],'' if 'white' in z[1] else 'y') for z in best),g,f))
for k,v in C.items(): print(k,round(v/1000,1),'km')
csv.writer(open('tmp/two10b.tsv','w',newline='',encoding='utf-8'),delimiter='\t').writerows(out)
