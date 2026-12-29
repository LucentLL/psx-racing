# setcnt.py WAYS PLAN : did the program take every new set? lanes built at the middle of the full stretch against the set
import sys; WY,LPN=sys.argv[1:3]; sys.argv=['x','tmp/x.bytes','tmp/x.tsv']; exec(open('set11.py').read().split("\nif __name__=='__main__':")[0]); import isl
l2=Lanes(LPN); W=collections.Counter()
for t,k,_,P in isl.ways(WY):
    if t=='L': W[(k[0],1 if k[1]>0 else -1)]+=1
done=json.load(open('tmp/set11_ids.json')); bad=[]; n=0
for i in done:
    r=l2.r[i]
    if not r or not r[2]&8: continue
    f,b=r[3],r[4]; g=(W[(i,1)],W[(i,-1)]); n+=1
    if g!=(f,b): bad.append((i,c.E[i]['name'],'set',f,b,'built',g,'L %.0f'%cum(c.P[i])[-1]))
print(n,'sets,',len(bad),'built otherwise'); [print(*q) for q in bad[:40]]
