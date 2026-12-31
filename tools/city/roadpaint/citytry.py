# citytry.py N SEED OUT.tsv [all] : does the profile program build whole streets from the readers' counts alone? N chains of main road drawn by lot. Place = where the lanes lie in today's game (map line + shift of today's plan); nothing read by hand
import sys,random,time,csv,collections,traceback; N,SEED,OUT=int(sys.argv[1]),int(sys.argv[2]),sys.argv[3]; sys.argv=['x']; sys.path[:0]=['.']; import numpy as np,street as St,profile as PF,roadline as RL,twoway as TW
T='C:/Users/mcgee/PSXWork/city1/root0/Assets/PSXRacing/Resources/'; c=St.City(T+'charlotte_city.bytes'); PL=St.Lanes(T+'charlotte_laneplan_read.bytes'); t0=time.time()
if not hasattr(c,'L'): c.L=[e['length'] for e in c.E]
CH,P=RL.chains(c); rd=PF.Read(c,['rd10/city_all.txt']); PF.Road.own={}; MPH={int(r['piece']):float(r['speed_mph'] or 0) for r in csv.DictReader(open('C:/Users/mcgee/PSXWork/batch1/from_ground/state_lanes.tsv',encoding='utf-8'),delimiter='\t')}
M=[h for h in CH if c.E[h[0][0]]['cls'] in(2,3,4) and not c.E[h[0][0]]['link'] and not c.E[h[0][0]]['roundabout'] and sum(c.L[i] for i,_ in h)>250]; tot=sum(sum(c.L[i] for i,_ in h) for h in M)/1609.34
print('read in %.0f s; %d streets of main road over 250 m, %.0f miles'%(time.time()-t0,len(M),tot),flush=True); random.Random(SEED).shuffle(M); f=open(OUT,'w',encoding='utf-8',newline='\n'); f.write('street\tfirst piece\tkind\tmiles\tseconds\tresult\tplaces checked\tplaces that fail\tkinds\tfirst places\n'); S=collections.Counter()
def trace(ch,w):
    o=[]
    for i,fw in ch:
        k=PL.get(i,c.L[i]); F,B=rd.piece(i); X=P[i]; K=RL.cum(X)
        for m in np.arange(4.,c.L[i],8.):
            v=F[min(len(F)-1,int(m))]
            if v is None or v=='J': continue
            s=float(np.interp(m,k[:,0],np.nan_to_num(k[:,3]))); y=s-sum(v)*w/2+v[2]*w; p=RL.at(X,K,np.array([m]))[0]; t=np.array(St.tan(X,m)); o.append(p+np.array([-t[1],t[0]])*y)
    return o
import os,faulthandler
if os.environ.get('ONLY'): M=[h for h in M if any(str(i)==os.environ['ONLY'] for i,_ in h)]
for h in M[:N]:
    faulthandler.dump_traceback_later(int(os.environ.get('LIM','240')),exit=bool(os.environ.get('ONLY')))
    i0=h[0][0]; ow=c.E[i0]['oneway']; L=sum(c.L[i] for i,_ in h)/1609.34; mph=max([MPH.get(i,0) for i,_ in h]+[30]); t1=time.time(); nm='%s %d'%(c.E[i0]['name'],i0); kd='one way' if ow else 'two ways'; w=11*PF.FT if mph<45 else 12*PF.FT
    try:
        if ow: r=PF.Road(c,h,P,rd,[],mph,nm,wl=300.,trace=trace(h,w),w=w); R=[r]
        else: t=TW.Two(c,h,P,rd,[],mph,nm); R=[t.A,t.B]
        F=[(q[1],int(q[0]),r) for r in R for q in r.check()]; n=sum(int(r.L/3) for r in R); k=collections.Counter(q[0] for q in F); fp=' '.join('%s@%d,%d'%(a[:8],*r.B.M[m]) for a,m,r in F[:4]); res='built'
    except Exception as x: F,n,k,fp,res=[],0,{},traceback.format_exc().strip().split('\n')[-3].strip()[:90],'STOPS: '+repr(x)[:90]
    dt=time.time()-t1; S[kd,res[:5]]+=1; S['s']+=dt; S['mi',res[:5]]+=L; S['n']+=n; S['f']+=len(F); g='\t'.join(map(str,(nm,i0,kd,'%.2f'%L,'%.1f'%dt,res,n,len(F),dict(k),fp))); print(g[:260],flush=True); f.write(g+'\n'); f.flush()
print(dict(S))
