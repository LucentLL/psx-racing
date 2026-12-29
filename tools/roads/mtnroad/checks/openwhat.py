# openwhat.py <wide.json> <dump> <waypoints> : names every open edge: what stands there, what lies beside it
import sys; a=sys.argv[:]; src=open('mtncheck.py',encoding='utf-8').read(); i=src.index("gap=yi-yo;"); j=src.index("\n",i); exec(src[:j])
import collections; N2=[]; 
for k in OTH: N2+=[k]*len(G[k][soup.up(G[k])])
N1=[]
for k in OWN: N1+=[k]*len(G[k])
_,io=OO.at(P+O*.03); s=np.nonzero(op)[0]; c=collections.defaultdict(lambda:[0,0,None])
E2=[]; 
for i,a_ in E:
    A,B=T[i,a_][[0,2]],T[i,(a_+1)%3][[0,2]]; L=np.hypot(*(B-A))
    if L<.02: continue
    E2+=[i]*max(1,int(L/.5))
for q in s: k=(lap(P[q]),); v=c[k]; v[0]+=LN[q]; v[1]=max(v[1],gap[q]); v[2]=(P[q].round(1).tolist(),N1[E2[q]][1] if len(N1)==len(T) else '?',N2[io[q]][0]+'|'+N2[io[q]][1] if io[q]>=0 else 'nothing',round(float(yi[q]),2),round(float(yo[q]),2))
for k,v in sorted(c.items(),key=lambda x:-x[1][0]): print(k[0],'%.1f m'%v[0],'%.0f in'%(v[1]*39.4),v[2])
