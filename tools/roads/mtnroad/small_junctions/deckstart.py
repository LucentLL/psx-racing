# deckstart.py <in.json> <out.json> : a road behind a bridge begins ON its deck (0.3 m in, 1.5 cm under it); it began up to 1.3 m past the deck's end, with the ground 7 ft down in the gap (12-29). joinall.py does the same while joining; this is for files put together with insertp.py
import sys,json; o=json.load(open(sys.argv[1]))
for v in o.get('overs') or []:
    p=v['p']; P=[p[3*i:3*i+3] for i in range(len(p)//3)]
    for e,b in((P[0],P[1]),(P[-1],P[-2])):
        tx,tz=e[0]-b[0],e[2]-b[2]; n=(tx*tx+tz*tz)**.5; tx,tz=tx/n,tz/n
        for q in o['roads']:
            gx,gz=q['xz'][0]-e[0],q['xz'][1]-e[2]; a=gx*tx+gz*tz; s=abs(gx*tz-gz*tx)
            if not(.02<a<4 and s<1.5): continue
            q['xz']=[e[0]-.3*tx,e[2]-.3*tz]+list(q['xz']); q['y']=[e[1]-.145]+list(q['y']); w=((gx+.3*tx)**2+(gz+.3*tz)**2)**.5; q['lenM']+=w; q['bridges']=[x+w for x in q.get('bridges') or []]; print('bridge',v['name'],': the road',q['name'] or q['cls'],'begins on its deck now, %.2f m earlier'%w)
json.dump(o,open(sys.argv[2],'w'),separators=(',',':'),allow_nan=False)
