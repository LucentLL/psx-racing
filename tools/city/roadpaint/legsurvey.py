# trysurvey.py MEDIANS_FOLDER ROUTE.tsv|- OUT.pkl : pavement of a street MEDIANS traced: the county's polygons as they are, his corrections from the photo, minus his medians
import sys,pickle,json; A=sys.argv[1:]; sys.dont_write_bytecode=True; sys.path[:0]=['.','C:/Users/mcgee/PSXWork/pc152/trace']; sys.argv=['x']
import survey as SV,numpy as np; from shapely import ops,geometry as G
B=A[0].rstrip('/')+'/'; J=lambda f:json.load(open(B+f+'.json')); med,X,E=J('medians'),J('crossings'),J('extras'); P=np.array([w['p0'] for w in X['crosswalks']]+[w['p1'] for w in X['stop_bars']]+[r for m in med for r in m['ring']]); W='C:/Users/mcgee/PSXWork/county_pavement_2026-11-27/Impervious_RightOfWay.gpkg'
near=ops.unary_union([G.Point(p).buffer(260) for p in np.unique(np.round(P/40),axis=0)*40]); x0,z0,x1,z1=near.bounds
Q=SV.load(W,'Impervious_RightOfWay',x0,z0,x1,z1,('subtheme',)); from shapely import prepared; q=prepared.prep(near); Q=[(g,s) for g,s in Q if q.intersects(g)]; pl=lambda L:ops.unary_union([G.Polygon(r['ring']).buffer(0) for r in L])
U=ops.unary_union([g for g,s in Q if s=='Edge-of-Pavement']).difference(pl(E.get('pavement_not_on_photo',[]))).union(pl(E.get('pavement_only_on_photo',[]))).union(pl(E.get('street_under_or_on_bridge',[]))).union(pl(E.get('asphalt_beside_median',[])+E.get('legs',[]))).buffer(.02).intersection(near)
MB=[(m['kind'],G.Polygon(m['ring']).buffer(0)) for m in med]; PL=[G.Polygon(r).buffer(0) for m in med for r in(m.get('planted') or [])]
walks=[g for g,s in Q if s=='Sidewalk']; no=pl(E.get('survey_walks_not_on_photo',[])); walks=[g.difference(no) for g in walks]+[G.LineString(w['middle']).buffer(w['width']/2,cap_style=2) for w in E.get('photo_walks',[])]
Um=U.difference(ops.unary_union([p for _,p in MB])); pickle.dump(dict(U=U,Um=Um,side=walks,med=MB,raw=med,planted=PL,drv=J('driveways') if __import__('os').path.exists(B+'driveways.json') else []),open(A[2],'wb')); print('pavement',round(U.area),'m2, medians',len(MB))
