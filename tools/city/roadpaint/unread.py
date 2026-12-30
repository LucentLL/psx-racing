# unread.py PLAN STREET : pieces of a street that are not in the reading, with lanes in the plan and a place name when the end lies in a traced place
import sys,os,json,math; PL,ST=sys.argv[1:3]; sys.argv=['x']; exec(open('hold5.py').read().split("\nif __name__=='__main__':")[0])
from street import Lanes
B=Lanes(PL); ids=set(int(x) for x in open('tmp/ten_ids.txt').read().split()); PR={0:'1|1',1:'1|1+',2:'2|2',3:'2|2+',4:'3|3',5:'1',6:'2',7:'3',8:'4',20:'3|3+',21:'5'}
ZZ=[(k,v['at']) for k,v in json.load(open(os.environ['PAINT_ZONES']+'/zones.json')).items() if os.path.exists(os.environ['PAINT_ZONES']+'/%s.txt'%k)]
tot=un=0
for e in c.E:
    if e['name']!=ST: continue
    i=e['i']; L=cum(c.P[i])[-1]; tot+=L
    if i in T: continue
    r=B.r[i]; un+=L; a,b=c.P[i][0],c.P[i][-1]; z=[k for k,q in ZZ if min(math.hypot(p[0]-q[0],p[1]-q[1]) for p in (a,b))<90]
    print(i,'in the ten' if i in ids else 'NOT in the ten','one' if e['oneway'] else 'two',round(L),PR.get(r[1] if r[1]!=255 else r[0]),list(r[3:8]) if r[2]&8 else 'no set','(%d,%d)>(%d,%d)'%(*a,*b),z)
print(round(tot),'m,',round(un),'m not read')
