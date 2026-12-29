# notknown.py TAG : every mile of a street's own curb in the city's map, known or not known against the survey, and why not
import os,sys,numpy as np,collections; import cmap as S,shapely
tag=sys.argv[1]; D=np.load('cc/oc_%s.npy'%tag); ST=np.array(open('cc/oc_%s.txt'%tag).read().split('\n')); E=S.E; M=4/1609.344
L=np.array([e['L'] for e in E]); a=np.array([S.deg[e['a']]>2 for e in E]); b=np.array([S.deg[e['b']]>2 for e in E]); cls=np.array([e['cls'] for e in E]); i=D[:,0].astype(int); s=D[:,2]; ds=np.minimum(np.where(a[i],s,1e9),np.where(b[i],L[i]-s,1e9)); own=ST!='in'
off=np.abs(D[:,4]-D[:,3])/.3048; k=np.nonzero(own&(ST=='out:none'))[0]
P=np.zeros((len(k),2)); 
o=np.argsort(i[k],kind='stable'); ik=i[k][o]; sk=s[k][o]
for m in np.split(np.arange(len(k)),np.nonzero(np.diff(ik))[0]+1): e=ik[m[0]]; P[o[m]]=S.at(E[e]['pts'],E[e]['d'],sk[m])
import county_pavement as cp; g=[shapely.transform(cp.gpkg_geom(b),cp.sp_to_city_xy) for b, in S.G.db.execute('select shape from "%s" where subtheme=\'Edge-of-Pavement\''%S.G.tn)]; print(len(g),flush=True); B=shapely.boundary(np.array(g,object)); xy,ix=shapely.get_coordinates(shapely.get_parts(B),return_index=True); q=np.nonzero(ix[1:]==ix[:-1])[0]; T=shapely.STRtree(shapely.linestrings(np.stack([xy[q],xy[q+1]],1))); print(len(g),'surveyed pavements,',len(q),'edges',flush=True)
pt=shapely.points(P); dd=np.full(len(k),999.); (h,_),dv=T.query_nearest(pt,max_distance=60,return_distance=True,all_matches=False); dd[h]=dv; R=np.full(len(k),'',object)
R[:]='survey within 50 ft, but our line lies beside it or the pavement is open'; R[dd>15]='survey 50 to 200 ft away'; R[dd>=60]='no survey within 200 ft (another county, private streets)'
R[ds[k]<12]='corner of a crossing'
c=collections.Counter(R); 
for n,v in c.most_common(): print('%6.1f mi  %s'%(v*M,n))
W=collections.defaultdict(lambda:[0.,None])
for n in c:
    q=k[R==n]; cc=collections.Counter(cls[i[q]]); print(n,'| classes',dict((int(x),round(y*M,1)) for x,y in sorted(cc.items())),'| e.g.',[(int(i[j]),E[i[j]]['name'],[int(v) for v in P[np.searchsorted(k,j)]]) for j in q[::max(1,len(q)//5)][:5]])
tot=own.sum()*M; corner=((ST=='out:corner')&own).sum()*M+c['corner of a crossing']*M; t=np.isin(ST,['take','read']); g=(off[t]<=2).sum()*M; mid=((off[t]>2)&(off[t]<=6)).sum()*M; bad=(off[t]>6).sum()*M; oth=np.isin(ST,['out:ragged','out:bay','out:road','out:lot']).sum()*M
print('ALL own curbs %.0f mi: within 2 ft %.0f, 2-6 ft %.0f, over 6 ft %.0f, corner curves %.0f, unsteady/bay/lot/other road %.0f, not known %.0f'%(tot,g,mid,bad,corner,oth,tot-g-mid-bad-corner-oth))
u=tot-corner; print('without corner curves %.0f mi: within 2 ft %.0f %%, 2-6 %.0f %%, over 6 %.0f %%, not known %.0f %% (of it without any survey %.0f %%)'%(u,100*g/u,100*mid/u,100*bad/u,100*(u-g-mid-bad)/u,100*c['no survey within 200 ft (another county, private streets)']*M/u))
np.save('cc/nk_%s.npy'%tag,np.column_stack([k,P,dd])); open('cc/nk_%s.txt'%tag,'w').write('\n'.join(R))
