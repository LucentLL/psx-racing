# tidy.py TABLE OUT : last check of a table of photolines.py, row against its neighbors on the same piece and direction, and against the streets beside it (12-29). A sure row falls
#  weak  : weakest line under 4.7 and not carried by a neighbor of 4.7 or more within 0.3 m sideways (1923: a seam between wheel tracks at 3.6 to 4.6 beside the worn line)
#  alone : every neighbor was refused by a check (15422: a median's curb in a crossing, both neighbors "not on asphalt")
#  other roadway : one-way piece, the lines lie nearer to the map line of another piece than to its own (4237, 5877, 13791, 15779: the survey's left curb is the one beyond the median)
#  room for two : one-way piece, more than 5.8 m between the outermost line and the surveyed curb (10137: the yellow edge line taken for the first lane line, everything one lane too far left)
import sys,csv,collections,os; import numpy as np
CV='C:/Users/mcgee/PSXWork/batch1/from_ground/citycurb/outer_curb_v3.tsv'; _=None
def city():
    global _
    if _ is None:
        import streetnum as S; c=S.city(); G=collections.defaultdict(set)
        for i,P in enumerate(c.P):
            for a,b in zip(P,P[1:]):
                for t in np.linspace(0,1,2+int(np.hypot(*(b-a))//20)): p=a+(b-a)*t; G[int(p[0]//40),int(p[1]//40)].add(i)
        R=collections.defaultdict(list)
        for l in open(CV,encoding='utf-8'):
            q=l.split('\t')
            if q[0].isdigit() and q[1]=='R' and q[4] in('take','read') and q[3] and float(q[3])<16: R[int(q[0])].append((float(q[2]),float(q[3])))
        _=c,G,R
    return _
def other(i,s,mid):   # another piece's map line nearer to the lines' middle than its own
    from street import at,tan
    c,G,R=city(); p=at(c.P[i],[s])[0]; t=tan(c.P[i],s); q=p+mid*np.array([-t[1],t[0]]); m=abs(mid)
    if m<3: return False
    for j in set().union(*(G.get((int(q[0]//40)+a,int(q[1]//40)+b),()) for a in(-1,0,1) for b in(-1,0,1))):
        if j==i or c.E[j]['link']: continue
        P=c.P[j]; a=P[:-1]; d=P[1:]-a; l=np.hypot(*d.T); l[l<1e-6]=1; u=d/l[:,None]; k=((q-a)*u).sum(1); r=np.abs((q-a)[:,0]*u[:,1]-(q-a)[:,1]*u[:,0]); ok=(k>=0)&(k<=l)&(np.abs(u@t)>.9)
        if ok.any() and r[ok].min()<m-.5: return True
    return False
def tidy(T):
    c,G,R=city(); D=collections.defaultdict(list); K=collections.Counter()
    for r in T[1:]: D[r[0],r[6]].append(r)
    for v in D.values():
        v.sort(key=lambda r:float(r[1])); i=int(v[0][0]); ow=c.E[i]['oneway']; P=[[float(x) for x in r[2].split()] for r in v]; S=[float(r[7] or 0) for r in v]
        if ow:
            for j,r in enumerate(v):
                if r[5]!='1' or not P[j]: continue
                y=''; e=min(R.get(i,[]),key=lambda z:abs(z[0]-float(r[1])),default=None)
                if other(i,float(r[1]),float(np.mean(P[j]))): y='other roadway'
                elif e and abs(e[0]-float(r[1]))<=9 and min(P[j])+e[1]>5.8: y='room for two'
                if y: r[5]='0'; r[10]=y; K[y]+=1
        o=[r[5]=='1' for r in v]; w=[r[10] for r in v]
        for j,r in enumerate(v):
            if not o[j]: continue
            nb=[q for q in(j-1,j+1) if 0<=q<len(v) and abs(float(v[q][1])-float(r[1]))<16]; y=''
            if nb and all(w[q] and w[q]!='bend' for q in nb): y='alone'
            elif S[j]<4.7 and not any(o[q] and S[q]>=4.7 and len(P[q])==len(P[j]) and max(abs(a-b) for a,b in zip(P[q],P[j]))<=.3 for q in nb): y='weak'
            if y: r[5]='0'; r[10]=y; K[y]+=1
    return K
if __name__=='__main__':
    for f,g in zip(sys.argv[1::2],sys.argv[2::2]):
        T=list(csv.reader(open(f,encoding='utf-8'),delimiter='\t')); n=sum(r[5]=='1' for r in T[1:]); K=tidy(T); csv.writer(open(g,'w',newline='',encoding='utf-8'),delimiter='\t').writerows(T); print(g,'sure',n,'->',sum(r[5]=='1' for r in T[1:]),dict(K))
