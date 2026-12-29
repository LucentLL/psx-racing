import json,glob,struct,sys; sys.path[:0]=['D:/Claude Code/wt/lanes1224/tools/city','D:/Claude Code/wt/lanes1224/tools/city/roadpaint']
import numpy as np,lanes_census as LC,plan_extend as PE
R='D:/Claude Code/wt/lanes1224/Assets/PSXRacing/Resources/'; S={}
for f in sorted(glob.glob(R+'CityTracks/*.json')):
    r=json.load(open(f,encoding='utf-8-sig'))['route']; S.setdefault(r['id'],set()).update(r['edges'])
for f in sorted(glob.glob(R+'CityCheckpoints/*.json')):
    J=json.load(open(f,encoding='utf-8-sig'))
    for c in J['chains']:
        k=J['route']+('_rev' if c['dir']!='fwd' else '')
        for key in ('edges','chain','e'):
            if key in c: S.setdefault(k,set()).update([abs(x) if isinstance(x,int) else x[0] for x in c[key]])
G='C:/Users/mcgee/PSXWork/lanes145/gate/root8/Assets/PSXRacing/Resources/charlotte_'; nd,E=LC.read_city(G+'city.bytes')[:2]; rec,_=PE.lane_records(open(G+'laneplan_read.bytes','rb').read())
d=np.load('C:/Users/mcgee/PSXWork/lanes145/rays145.npz'); o=np.argsort(d['piece'],kind='stable'); RP=d['piece'][o]; RS=d['s'][o].astype(float); LO=d['lo'][o].astype(float); HI=d['hi'][o].astype(float)
def plan(i,s):
    r=rec[i]; L=E[i]['length']; w=E[i].get('width') or 0
    p=3+(5 if r[2]&8 else 0)+(2 if r[2]&32 else 0)
    if r[2]&1:
        n,s0=struct.unpack_from('<Hf',r,p); a=np.frombuffer(r,'<i2',3*(n+2),p+6).reshape(-1,3).astype(float); a[a==-32768]=np.nan; ds=(L-2*s0)/(n-1) if n>1 else 0; k=np.r_[0,s0+ds*np.arange(n),L]; ab=a[:,0]+a[:,1]; ok=~np.isnan(ab)
        if ok.sum()>1: return np.interp(s,k[ok],ab[ok])/100
    return np.full(len(s),W[r[0]] if r[0]<255 else np.nan)
W={}
for i,e in enumerate(E): W.setdefault(rec[i][0],[]).append(e['width'] if 'width' in e else e.get('w',np.nan))
W={k:float(np.median(v)) for k,v in W.items()}
adj={}
for e in E: adj.setdefault(e['a'],[]).append(e); adj.setdefault(e['b'],[]).append(e)
def races(n): return sorted(k for k,v in S.items() if any(e['i'] in v for e in adj[n]))
big=[n for n,v in adj.items() if len(v)>=3 and sum(e['cls']<=4 or 1 for e in v)>=3 and races(n)]
P=np.array([nd[n][:2] for n in big]); used=np.zeros(len(big),bool); out=[]
order=np.argsort([-len(races(n)) for n in big],kind='stable')
for k in order:
    if used[k]: continue
    c=np.hypot(*(P-P[k]).T)<45; c&=~used; used|=c; ns=[big[j] for j in np.where(c)[0]]; ctr=P[c].mean(0); rr=sorted(set(sum((races(n) for n in ns),[])))
    es={e['i']:e for n in ns for e in adj[n]}; err=[]; street=0
    for i,e in es.items():
        a,b=np.searchsorted(RP,i),np.searchsorted(RP,i,'right')
        if a==b: continue
        q=np.asarray(e['pts'],float).reshape(-1,2); cu=np.r_[0,np.cumsum(np.hypot(*np.diff(q,axis=0).T))]; s=RS[a:b]; pt=np.c_[np.interp(s,cu,q[:,0]),np.interp(s,cu,q[:,1])]; D=np.hypot(*(pt-ctr).T); m=(D>18)&(D<75); w=(abs(LO[a:b])+abs(HI[a:b]))
        if m.sum(): v=(plan(i,s)-w)[m]; v=v[~np.isnan(v)]; len(v) and err.append((i,float(np.median(v))))
    nm=sorted(set(e['name'] for e in es.values() if e['name'])); out.append((len(rr),float(np.mean(np.abs([x[1] for x in err]))) if err else -1,ctr.round().astype(int).tolist(),ns,nm,rr,[(a,round(b,1)) for a,b in err]))
if __name__=='__main__':
    print({k:len(v) for k,v in S.items()}); out.sort(key=lambda t:(-t[0],-t[1]))
    for t in out: print(t[0],'%.1f'%t[1],t[2],t[3][:4],'/'.join(x[:18] for x in t[4][:4]),','.join(t[5]),t[6][:6])
