# lot60.py OUT.tsv : the 60 places of the whole-city check, drawn by lot ONCE (seed 60123060, fixed 12-30 22:27 before anything was built). Main roads (class 2, 3, 4, no ramps) of TODAY's street file, every metre of roadway with the same chance. Never drawn again, never picked by hand.
import sys,random,math; OUT=sys.argv[1]; sys.path[:0]=['.']; import street as St
c=St.City('C:/Users/mcgee/PSXWork/city1/root0/Assets/PSXRacing/Resources/charlotte_city.bytes'); I=[i for i,e in enumerate(c.E) if e['cls'] in(2,3,4) and not e['link'] and len(c.P[i])>1]; L=[sum(math.dist(a[:2],b[:2]) for a,b in zip(c.P[i],c.P[i][1:])) for i in I]; T=sum(L); R=random.Random(60123060); f=open(OUT,'w',encoding='utf-8',newline='\n'); f.write('no\tpiece\ts_m\tx\tz\ttile\tstreet\n')
for n in range(60):
    u=R.random()*T; k=0
    while u>L[k]: u-=L[k]; k+=1
    i=I[k]; p=[float(v) for v in St.at(c.P[i],[u])[0][:2]]; f.write('%d\t%d\t%.1f\t%.1f\t%.1f\t%d,%d\t%s\n'%(n+1,i,u,*p,math.floor(p[0]/256),math.floor(p[1]/256),c.E[i]['name']))
