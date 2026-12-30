# eyechk.py EYE.tsv WAYS [WAYS2 ..] : single lines read by eye (piece, direction, number from the left of a to b, places) against the lane lines of dumps; a stretch where the dump has another number of lines than the eye's highest is named.
import sys,csv,collections,dumpin; AV=sys.argv[1:]; AV[1:]=[dumpin.ways(z) for z in AV[1:]]; sys.argv=['x','x',AV[0],'x']; src=open('linecheck.py').read(); T=list(csv.DictReader(open(AV[0],encoding='utf-8'),delimiter='\t')); import streetnum as S,isl,numpy as np
c=S.city(); I={int(r['piece']) for r in T}; a=src.index('def lat('); b=src.index('def lines('); exec(src[a:b])
def lines(LN,i,ab,s): y=sorted((float(np.interp(s,q[:,0],q[:,1])) for q in LN.get((i,ab),[]) if q[0,0]-.6<=s<=q[-1,0]+.6),reverse=True); return [(p+q)/2 for p,q in zip(y,y[1:])]
for W in AV[1:]:
    D=dump(W); print('==',W); K=collections.Counter()
    for r in T:
        o=[]
        for z in r['places'].split():
            s,v=map(float,z.split(':')); y=lines(D,int(r['piece']),r['direction']=='ab',s); n=int(r['line']); 
            if len(y)<n: o.append('%g:%s'%(s,'number(%d)'%len(y))); K['number']+=1; continue
            m=y[n-1]-v; o.append('%g:%+.1f'%(s,m)); K['0.3' if abs(m)<=.3 else '0.6' if abs(m)<=.6 else '1.2' if abs(m)<=1.2 else 'more']+=1
        print(r['piece'],r['direction'],'line',r['line'],r['seen'],'|',' '.join(o))
    print(dict(K))
