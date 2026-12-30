# tidy.py TABLE OUT : last check of a table of photolines.py, row against its neighbors on the same piece and direction, and against the streets beside it (12-29). A sure row falls
#  weak  : weakest line under 4.7 and not carried by a neighbor of 4.7 or more within 0.3 m sideways (1923: a seam between wheel tracks at 3.6 to 4.6 beside the worn line)
#  alone : every neighbor was refused by a check (15422: a median's curb in a crossing, both neighbors "not on asphalt")
#  other roadway : one-way piece, the lines lie nearer to the map line of another piece than to its own (4237, 5877, 13791, 15779: the survey's left curb is the one beyond the median)
#  (room for two is now a check of photolines.py itself, which also asks for a solid edge line there)
#  middle : two-way piece with a middle lane or a hatched strip between two yellow lines as read (C or Y in rd10): the yellow line found is one of the two, and a white line one lane away from it may be the other. A row stays only when its own
#           first line or that of the other direction stands more than a lane (4.6 m) from the yellow line, which shows on which side the middle lies (South Boulevard 3575, three of 64 places wrong at 23:05)
#  number not sure : the reading of the number of lanes there is not graded S (16598: a bicycle lane's line read as the line between two lanes)
#  width : lane between two lines, or between the yellow line and the first one, under 2.4 or over 4.5 m (15483: 4.6 m, the line stood 0.8 m further in; 16598: 6.8 m); not beside a middle lane
import sys,csv,collections,os,glob; import numpy as np
_M=None
def middle(i,s):
    global _M
    if _M is None:
        _M=collections.defaultdict(list)
        for f in glob.glob('rd10/*.txt'):
            for l in open(f,encoding='utf-8'):
                q=l.rstrip().split('|')
                if len(q)>4 and q[0].isdigit() and {'C','Y'}&set(q[3].split()): _M[int(q[0])].append((float(q[1]),float(q[2])))
    return any(a-6<=s<=b+6 for a,b in _M.get(i,()))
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
    c,G,R=city(); D=collections.defaultdict(list); K=collections.Counter(); import streetnum; A=streetnum.mine(c,sorted({int(r[0]) for r in T[1:]}))
    for r in T[1:]: D[r[0],r[6]].append(r)
    for v in D.values():
        v.sort(key=lambda r:float(r[1])); i=int(v[0][0]); ow=c.E[i]['oneway']; P=[[float(x) for x in r[2].split()] for r in v]; S=[float(r[7] or 0) for r in v]
        if ow:
            for j,r in enumerate(v):
                if r[5]!='1' or not P[j]: continue
                y=''; e=min(R.get(i,[]),key=lambda z:abs(z[0]-float(r[1])),default=None)
                if other(i,float(r[1]),float(np.mean(P[j]))): y='other roadway'
                if y: r[5]='0'; r[10]=y; K[y]+=1
        if not ow:
            for j,r in enumerate(v):
                if r[5]!='1' or not P[j] or r[3] in('','-') or not middle(i,float(r[1])): continue
                far=lambda z: min(abs(float(x)-float(z[3])) for x in z[2].split())>4.6 if z[2].strip() else False
                z=next((q for q in D.get((r[0],'ba' if r[6]=='ab' else 'ab'),[]) if q[1]==r[1]),None)
                if not far(r) and not(z is not None and far(z)): r[5]='0'; r[10]='middle'; K['middle']+=1
        for j,r in enumerate(v):
            if r[5]!='1' or not P[j]: continue
            g=A[i][min(len(A[i])-1,int(float(r[1])))][2]; y='' if g.startswith('S') else 'number not sure'; e=sorted(P[j],reverse=True); d=[a-b for a,b in zip(e,e[1:])]
            if not ow and r[3] not in('','-') and not middle(i,float(r[1])): d.append(min(abs(z-float(r[3])) for z in e))
            if not y and d and (max(d)>4.5 or min(d)<2.4): y='width'
            if y: r[5]='0'; r[10]=y; K[y]+=1
        o=[r[5]=='1' for r in v]; w=[r[10] for r in v]
        for j,r in enumerate(v):
            if not o[j]: continue
            nb=[q for q in(j-1,j+1) if 0<=q<len(v) and abs(float(v[q][1])-float(r[1]))<16]; y=''
            if nb and all(w[q] and w[q] not in('bend','number not sure') for q in nb): y='alone'
            elif S[j]<4.7 and not any(o[q] and S[q]>=4.7 and len(P[q])==len(P[j]) and max(abs(a-b) for a,b in zip(P[q],P[j]))<=.3 for q in nb): y='weak'
            if y: r[5]='0'; r[10]=y; K[y]+=1
    return K
if __name__=='__main__':
    for f,g in zip(sys.argv[1::2],sys.argv[2::2]):
        T=list(csv.reader(open(f,encoding='utf-8'),delimiter='\t')); n=sum(r[5]=='1' for r in T[1:]); K=tidy(T); csv.writer(open(g,'w',newline='',encoding='utf-8'),delimiter='\t').writerows(T); print(g,'sure',n,'->',sum(r[5]=='1' for r in T[1:]),dict(K))
