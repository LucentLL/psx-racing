import json; P='C:/Users/mcgee/PSXWork/lanes145/paint/b1/zones.json'; Z=json.load(open(P)); open('tmp/zones_before_cut5.json','w').write(json.dumps(Z))
C=dict(SP=(-96.8,37.6),KS=(-46.2,43.5),KT=(-81.35,74.4),WD=(-60.7,100),WE=(-100,46.6),AR=(-9.7,100),CQ=(-98.8,100))
for k,(a,b) in C.items():
    r=Z[k]['road'][0]; r[0][0]=a; r[-1][0]=b; print(k,r)
json.dump(Z,open(P,'w'),indent=0)
