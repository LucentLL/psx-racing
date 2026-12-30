# joints.py WAYS PLAN OUT [STREET] : ALL plain joints (two pieces meet, no junction) of the ten trial streets, each direction of travel by itself, two-way pieces too. First what the photo comparison can judge and why not the rest;
# then, without any reading, the lanes that arrive at a joint and have no lane going on within 1.8 m beside them ("ends dead"), split by whether the photo has been read there
import sys,csv,collections; WY,PL,OUT=sys.argv[1:4]; ST=sys.argv[4] if len(sys.argv)>4 else None; sys.argv=['x']; exec(open('hold5.py').read().split("\nif __name__=='__main__':")[0])
import isl
ids=set(int(x) for x in open('tmp/ten_ids.txt').read().split()); NM={n for n,k in collections.Counter(c.E[i]['name'] for i in ids).most_common(10)}; NM={ST} if ST else NM
LN=collections.defaultdict(list)
for t,k,_,P in isl.ways(WY):
    if t=='L': LN[k[0],k[1]>0].append(np.array(P,float))
ND=collections.defaultdict(list)
for i,e in enumerate(c.E): ND[e['a']].append((i,0)); ND[e['b']].append((i,1))
h=lambda a,b:float(np.hypot(a[0]-b[0],a[1]-b[1]))
def rd(i,end):
    if i not in T: return None,'not read'
    if not c.E[i]['oneway']: return None,'two-way'
    L=cum(c.P[i])[-1]; Q=[q for q in merge(i) if (q[1]>L-14 if end else q[0]<14)]; q=(Q[-1] if end else Q[0]) if Q else None
    if q is None or q[2]=='J' or '?' in q[2] or '<' in q[2]: return None,'read, but not at the joint'
    return sum(z.startswith('>') for z in q[2].split()),''
def ends(i,end,arrive):   # lanes of piece i that touch its end `end`, going to it (arrive) or away from it: (point, direction)
    nd=c.N[c.E[i]['b' if end else 'a']]; o=[]
    for f in (True,False):
        for P in LN.get((i,f),[]):
            P=P if h(P[0],c.P[i][0])+h(P[-1],c.P[i][-1])<=h(P[0],c.P[i][-1])+h(P[-1],c.P[i][0]) else P[::-1]
            toB=f; 
            if (toB==(end==1))!=arrive: continue
            Z=P if end==1 else P[::-1]
            if h(Z[-1],nd)>12+abs(0): continue
            t=Z[-1]-Z[max(-4,-len(Z))]; t/=max(1e-6,np.hypot(*t)); o.append((Z[-1],t if arrive else -t))
    return o
n=collections.Counter(); why=collections.Counter(); D=collections.Counter(); o=[]; km=0
for nd,E in ND.items():
    if len(E)!=2 or E[0][0]==E[1][0] or not any(c.E[i]['name'] in NM for i,_ in E): continue
    for (i,x),(j,y) in (E,E[::-1]):
        A,B=ends(i,x,True),ends(j,y,False)
        if c.E[i]['oneway'] and x==0 or c.E[j]['oneway'] and y==1: continue
        if not A and not B: n['no car lanes at all']+=1; continue
        n['joints (each direction by itself)']+=1; p,q=rd(i,x),rd(j,y); r=p[0] is not None and q[0] is not None
        if r: lost=min(p[0],q[0])-min(len(A),len(B)); n['judged against the photo']+=1; n['  of these with a lane broken off']+=lost>0
        else: n['NOT judged']+=1; why[' + '.join(sorted({z for z in (p[1],q[1]) if z}))]+=1; lost=0
        dead=0
        for a,t in A:
            s=[abs((b-a)[0]*t[1]-(b-a)[1]*t[0]) for b,_ in B]
            dead+=not s or min(s)>1.8
        # more lanes on both sides of the photo are the first count; here: arriving lanes without a next one, whatever the photo says
        lose=max(dead,len(A)-len(B)); k='judged' if r else 'not judged'
        if lose>0: D[k]+=1; ok=r and q[0]<p[0]; D[k+', and the photo loses a lane there too']+=bool(ok); o.append((lose,lost,k,c.E[i]['name'],nd,i,j,len(A),len(B),p[0] if p[0] is not None else p[1],q[0] if q[0] is not None else q[1],*np.round(c.N[nd])))
csv.writer(open(OUT,'w',newline='',encoding='utf-8'),delimiter='\t').writerows([('lanes_that_end','lost_against_photo','state','street','node','from','to','cars_before','cars_after','read_before','read_after','x','z')]+sorted(o,key=lambda q:(q[2],-q[0])))
for k,v in n.items(): print('%-46s %5d'%(k,v))
print('why not judged:',dict(why.most_common())); print('a lane ends at the joint (no reading needed):',dict(D))
