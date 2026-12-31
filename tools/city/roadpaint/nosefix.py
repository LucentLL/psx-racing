# nosefix.py FINAL.json LIST.json[,LIST2] OUT.json|- MEDIANS_FOLDER[,F2] : puts the missing tips (streetread NOSES list) onto the yellow lines of a finished file; '-' = only list
import json,sys,os,math,numpy as np; from shapely import geometry as G
J=json.load(open(sys.argv[1])); L=[n for f in sys.argv[2].split(',') for n in json.load(open(f))]; Y=[i for i,o in enumerate(J) if o['col']=='y' and len(o['pts'])>1 and o['kind']!='yellow hatching']
W=[];B=[];M=[]
for f in sys.argv[4].split(','):
    X=json.load(open(f+'/crossings.json')); W+=[G.Polygon(o['poly']) if 'poly' in o else G.LineString([o['p0'],o['p1']]).buffer(o.get('width_m',o.get('width',3))/2,cap_style=2) for o in X['crosswalks']]; B+=[G.LineString([o['p0'],o['p1']]).buffer(.3) for o in X['stop_bars']]; M+=[G.Polygon(o['ring']).buffer(0) for o in json.load(open(f+'/medians.json'))]
out=[]
for n in L:
    T=np.array(n['tip'],float)
    if len(T)<2 or n['longer']<.2: print('%-32s %d-%d %s +%.2f too short to matter'%(n['road'],n['from_m'],n['to_m'],n['end'],n['longer'])); continue
    old=T[-1]; b=(9,None,None)
    for i in Y:
        for e in(0,-1):
            d=math.dist(J[i]['pts'][e],old); b=min(b,(d,i,e),key=lambda q:q[0])
    d,i,e=b; tag='%-32s %4d-%-4d %-5s +%.2f'%(n['road'][-32:],n['from_m'],n['to_m'],n['end'],n['longer'])
    if d>.6: print(tag,'NOT FOUND, nearest end %.1f m'%d); continue
    P=np.array(J[i]['pts'],float); P=P if e==0 else P[::-1]; Z=np.r_[T[:-1]+(P[0]-old),P] if d<.6 else P; l=G.LineString(T); oth=min(G.LineString(J[k]['pts']).distance(G.Point(Z[0])) for k in Y if k!=i)
    hit=[('crosswalk',W),('stop bar',B),('median',M)]; hit=[a for a,S in hit if any(l.intersects(s) for s in S)]
    print(tag,'item',i,J[i]['road'][:34],'end moved %.2f'%d,'| next yellow now %.2f, before %.2f'%(oth,min(G.LineString(J[k]['pts']).distance(G.Point(P[0])) for k in Y if k!=i)),hit or '','at %.1f %.1f'%tuple(Z[0]))
    if hit: continue
    J[i]['pts']=np.round(Z if e==0 else Z[::-1],2).tolist(); out.append(i)
if sys.argv[3]!='-': json.dump(J,open(sys.argv[3],'w')); print('changed',len(out),'ends')
