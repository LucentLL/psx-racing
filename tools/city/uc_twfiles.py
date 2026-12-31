# uc/twfiles.py : MEDIANS' and LANES' files for the rest of Tryon (0 to 4,316) in one folder: their Tryon files, and of the streets traced elsewhere (Carson, MLK, 9th) what lies on the leg at Tryon
import sys,json,os,shutil,numpy as np; sys.path[:0]=['uc','.']; os.environ['OWROAD']='tryonw'; import ow
B='C:/Users/mcgee/PSXWork/batch1/'; M=B+'from_medians/'; O='uc/tw/med/'; os.makedirs(O,exist_ok=True)
for f in('medians','crossings','driveways','extras','trees','parking_rows'): shutil.copy(M+'tryon/'+f+'.json',O)
C=json.load(open(O+'crossings.json')); have=[np.mean([r['p0'],r['p1']],0) for k in('crosswalks','stop_bars') for r in C[k]]
for f in('southend/carson','uptown/mlk','uptown/east_9th'):
    J=json.load(open(M+f+'/crossings.json'))
    for k in('crosswalks','stop_bars'):
        for r in J.get(k,[]):
            p=np.mean([r['p0'],r['p1']],0); q=ow.sy([p])[0]
            if np.isfinite(q[0]) and -118<q[1]<-4 and min(np.hypot(*(p-h)) for h in have)>6: C[k].append(r); print(f,k,q.round(),r['width'])
json.dump(C,open(O+'crossings.json','w'))
L=json.load(open(B+'from_lanes/tryon_paint/tryon_legs.json')); n=len(L)
S=json.load(open(B+'from_lanes/southend_paint/southend_strips.json'))
for r in S:
    q=ow.sy(np.array(r['pts'],float).reshape(-1,2)); k=np.isfinite(q[:,0])&(abs(q[:,0]-511)<30)&(q[:,1]<-6)&(q[:,1]>-121)
    if not k.any() or r['kind'] in('stop bar',): continue
    print('Carson',r['kind'],r['style'],len(r['pts']),q[k].min(0).round(),q[k].max(0).round(),'whole' if k.all() else 'cut'); L.append(r)
g=B+'from_lanes/tryon_paint/tryon_legs_more.json'
if os.path.exists(g): m=json.load(open(g)); L+=m; print('LANES: more legs',len(m))
json.dump(L,open('uc/tw/legs_lanes.json','w')); print(n,'items, now',len(L))
