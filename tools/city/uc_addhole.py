# uc/addhole.py DIR JUNCTION ISLANDS.json NAMEPART [KIND] : puts a ring as an island (hole with a curb, lawn inside) into one outline of DIR, bytes and json
import sys,json,struct; sys.path[:0]=['uc','.']; from shapely.geometry import Polygon
D,N,F,W=sys.argv[1:5]; N=int(N); kind=int(sys.argv[5]) if len(sys.argv)>5 else 0; from olsplit import split
b=open(D+'/charlotte_outlines.bytes','rb').read(); p=20; I=lambda:struct.unpack_from('<i',b,p)[0]; n0=struct.unpack_from('<i',b,16)[0]
r=[i for i in json.load(open(F)) if W in i['name']]; assert len(r)==1; g=Polygon(r[0]['ring']).simplify(.15); q=[tuple(v) for v in g.exterior.coords[:-1]]; q=q[::-1] if Polygon(q).exterior.is_ccw else q
J=json.load(open(D+'/outlines145.json')); assert len(J)==n0; done=0
for k in range(n0):
    a=p; own=struct.unpack_from('<i',b,p)[0]; org=struct.unpack_from('<2f',b,p+4); p+=12
    for _ in range(2): n=I(); p+=4+4*n
    na=I(); p+=4+40*na; n=I(); ring=struct.unpack_from('<%df'%(2*n),b,p+4); p+=4+12*n; at=p; nh=I(); p+=4
    for _ in range(nh): p+=4; n=I(); p+=4+8*n
    if own!=N: continue
    j=J[k]; assert j['junction']==N and nh==len(j['holes']); o=j['outline'][0]; print('own',own,'org',org,'ring starts',ring[:2],'json',o)
    off=(0,0) if abs(ring[0]-o[0])<.1 else org; assert abs(ring[0]+off[0]-o[0])<.1 and abs(ring[1]+off[1]-o[1])<.1; assert Polygon(j['outline']).contains(g)
    new=struct.pack('<ii',kind,len(q))+b''.join(struct.pack('<2f',x-off[0],z-off[1]) for x,z in q); c=b[:at]+struct.pack('<i',nh+1)+b[at+4:p]+new+b[p:]; j['holes'].append([list(v) for v in q]); done=1; break
assert done; split(c); open(D+'/charlotte_outlines.bytes','wb').write(c); json.dump(J,open(D+'/outlines145.json','w')); print('island of %d corners, %.0f sq m'%(len(q),g.area))
