# tidy.py TABLE OUT : last check of a table of photolines.py, row against its neighbors on the same piece and direction (12-29). A sure row falls
#  weak  : weakest line under 4.7 and not carried by a neighbor of 4.7 or more within 0.3 m sideways (1923: a seam between wheel tracks at 3.6 to 4.6 beside the worn line)
#  alone : every neighbor was refused by a check (15422: a median's curb in a crossing, both neighbors "not on asphalt")
#  bend  : the map line turns more than 6 degrees within 7 m
import sys,csv,collections
def tidy(T):
    H=T[0]; D=collections.defaultdict(list); K=collections.Counter()
    for r in T[1:]: D[r[0],r[6]].append(r)
    for v in D.values():
        v.sort(key=lambda r:float(r[1])); o=[r[5]=='1' for r in v]; w=[r[10] for r in v]; P=[[float(x) for x in r[2].split()] for r in v]; S=[float(r[7] or 0) for r in v]
        for j,r in enumerate(v):
            if not o[j]: continue
            nb=[q for q in(j-1,j+1) if 0<=q<len(v) and abs(float(v[q][1])-float(r[1]))<16]; y=''
            if nb and all(w[q] and w[q]!='bend' for q in nb): y='alone'
            elif S[j]<4.7 and not any(o[q] and S[q]>=4.7 and len(P[q])==len(P[j]) and max(abs(a-b) for a,b in zip(P[q],P[j]))<=.3 for q in nb): y='weak'
            if y: r[5]='0'; r[10]=y; K[y]+=1
    return K
if __name__=='__main__':
    T=list(csv.reader(open(sys.argv[1],encoding='utf-8'),delimiter='\t')); n=sum(r[5]=='1' for r in T[1:]); K=tidy(T); csv.writer(open(sys.argv[2],'w',newline='',encoding='utf-8'),delimiter='\t').writerows(T); print(sys.argv[2],'sure',n,'->',sum(r[5]=='1' for r in T[1:]),dict(K))
