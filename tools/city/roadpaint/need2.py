# need2.py : what still needs eyes on the photo after the readers' first pile, in the order of the work: 1 race routes (every street piece nobody has read, both halves), 2 main roads nobody knows anything about,
#   3 main roads where state table and map differ by one lane or more, 4 freeways that differ. A two-way street with the same total in both files is taken as known. Photo cover per stretch. Writes tmp/need2.tsv
import sys,csv,json,collections; sys.path[:0]=['.']; sys.argv=['x']
import streetnum as S,mos,numpy as np,roadline as RL
from photo_to_city import city_to_photo
c=S.city(); mi=1609.34; T=collections.defaultdict(list)
for r in csv.DictReader(open('counts/lane_counts.tsv',encoding='utf-8'),delimiter='\t'): T[int(r['piece'])].append(r)
ST=collections.defaultdict(list)
for q in csv.DictReader(open('C:/Users/mcgee/PSXWork/batch1/from_ground/state_lanes.tsv',encoding='utf-8'),delimiter='\t'): ST[int(q['piece'])].append(q)
num=lambda v:int(float(v)) if v not in('',None) else 0
P={i:np.array(p,float)[:,:2] for i,p in enumerate(c.P) if len(p)>1}; read=lambda i:any(r['source'].startswith('photo') for r in T.get(i,()))
IX=np.array([(x,z,m) for f,x,z,m,p in mos.J.IX if p/m>=5]); 
def cover(i,a,b):
    cu=RL.cum(P[i]); s=np.arange(a,b+.1,6.); q=RL.at(P[i],cu,s); t=np.gradient(RL.at(P[i],cu,np.r_[s-1,s+1].reshape(2,-1).T.ravel()),axis=0)[::2]; t/=np.maximum(1e-9,np.hypot(*t.T))[:,None]; n=np.c_[-t[:,1],t[:,0]]; ok=0; bad=[]
    for p0 in np.r_[q,q+n*9,q-n*9]:
        x,z=city_to_photo(*p0); k=(np.abs(IX[:,0]-x)<IX[:,2]/2)&(np.abs(IX[:,1]-z)<IX[:,2]/2); ok+=k.any(); 
        if not k.any(): bad.append(p0)
    return ok/(3*len(q)),bad
race=set(json.load(open('race_all.json'))); mid={i:RL.at(p,RL.cum(p),np.array([c.L[i]/2]))[0] for i,p in P.items()}
own=[i for i in race if not c.E[i]['link']]; BN=collections.defaultdict(list)
for e in c.E:
    if e['oneway'] and not e['link'] and e['name'] and e['i'] in P: BN[e['name']].append(e['i'])
opp=set()
for i in own:
    if not c.E[i]['oneway'] or not c.E[i]['name']: continue
    d=P[i][-1]-P[i][0]
    for j in BN[c.E[i]['name']]:
        if j in race: continue
        q=P[j]; g=P[j][-1]-P[j][0]
        if d@g<0 and np.hypot(*(q[:,None]-P[i][None])[:].reshape(-1,2).T).min()<30: opp.add(j)
W=[]; 
for i in sorted(race|opp):
    if i in P and not read(i) and c.L[i]>=12 and not c.E[i]['roundabout']: W.append((i,0.,c.L[i],'race ramp' if c.E[i]['link'] else 'race' if i in race else 'race other half',0))
seen={w[0] for w in W}
for i,Q in ST.items():
    if i in seen or i not in P or read(i) or c.E[i]['link']: continue
    v=[]
    for q in Q:
        k=num(q['class']); w=q['witness']; a,b=float(q['from_m']),float(q['to_m']); f,t,mf,mt=(num(q[z]) for z in('use_a_to_b','use_b_to_a','map_a_to_b','map_b_to_a'))
        if k not in(1,2,3,4): continue
        if w=='none': why='nobody'
        elif w=='map only': why='map only' if k<=3 else ''
        elif w=='state over map': d=f+t-mf-mt; why='' if d==0 else 'differ %+d'%d
        else: why=''
        if why: v.append((a,b,why,k))
    for a,b,why,k in v: W.append((i,a,b,('freeway ' if k==1 else '')+why,k))
C=collections.defaultdict(lambda:[0,0.,0.]); O=[]
for i,a,b,w,k in W:
    cv,bad=cover(i,a,b); C[w][0]+=1; C[w][1]+=(b-a)/mi; C[w][2]+=(b-a)*cv/mi; O.append((i,c.E[i]['name'] or 'ramp',round(a,1),round(b,1),w,k,int(c.E[i]['oneway']),round(cv,2)))
for w,(n,m,m2) in sorted(C.items(),key=lambda q:-q[1][1]): print('%-22s %4d stretches %6.1f mi, with photo %6.1f mi'%(w,n,m,m2))
csv.writer(open('tmp/need2.tsv','w',newline='',encoding='utf-8'),delimiter='\t').writerows([('piece','street','from','to','why','class','oneway','cover')]+O)
