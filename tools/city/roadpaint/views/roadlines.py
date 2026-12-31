import sys; sys.path[:0]=['.']; A=sys.argv[1:]; sys.argv=['x']
import numpy as np,lapview as V
O=V.lap7.final()[0]
for q in A:
    nm,a,b=q.split(':'); a,b=float(a),float(b); r=O[nm]
    print('==',nm,'L %.1f'%r.L,'ch',r.ch,'s0',[round(float(x),1) for x in r.s0],'J',r.J,'eoff',r.eoff,'wh',r.wh,'edge',r.edge,'shR',r.shR,'mouths',list(r.mouths())[:6])
    for l in r.lines():
        i,j=int(max(0,l[1])),int(l[2])
        if j<a or i>b: continue
        M=r.xy(np.asarray(l[0],float)); p,e=M[min(i,len(M)-1)],M[min(j-1,len(M)-1)]
        print('   %d-%d %s%d y %.2f..%.2f (%.1f,%.1f)-(%.1f,%.1f)'%(i,j,l[3],l[4],np.asarray(l[0])[min(i,len(M)-1)],np.asarray(l[0])[min(j-1,len(M)-1)],*p,*e))
