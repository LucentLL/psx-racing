# stripmerge.py CITY OUT : the strip readings (rd10/strip_raw.txt, metres on a reference chain) as readings per piece and metre of the given street file; found by place, so it also holds after pieces are cut
import sys; A=sys.argv[1:]; sys.path[:0]=['.']; import street as St,roadline as RL,numpy as np,collections
REF='C:/Users/mcgee/PSXWork/batch1/from_ground/uc_set10e/Assets/PSXRacing/Resources/charlotte_city.bytes'
r=St.City(REF); RCH,RP=RL.chains(r); c=St.City(A[0]); LN={}
raw=[l.rstrip('\n').split('|') for l in open('rd10/strip_raw.txt') if l[0]!='#']; out=[]; lost=[]
nm={}; B=collections.defaultdict(list)
for e in c.E:
    if not e['link'] and not e['roundabout'] and len(c.P[e['i']])>1: B[e['name']].append(e['i'])
PTS={}
def pts(name):
    if name not in PTS:
        X=[];I=[]
        for i in B[name]:
            P=np.array(c.P[i],float)[:,:2]; k=RL.cum(P); u=np.arange(.5,k[-1],1.); z=RL.at(P,k,u); t=RL.at(P,k,np.minimum(k[-1],u+1))-RL.at(P,k,np.maximum(0,u-1)); t/=np.hypot(*t.T)[:,None]+1e-9; X.append(np.c_[z,t]); I+=[(i,float(v)) for v in u]
        PTS[name]=np.vstack(X),I
    return PTS[name]
for ch,half,a,b,m in raw:
    ch=int(ch); h=next(h for h in RCH if h[0][0]==ch); name=r.E[ch]['name']
    if ch not in LN: Q,_=RL.line(RP,h); LN[ch]=Q,RL.cum(Q)
    Q,K=LN[ch]; X,I=pts(name); got=collections.defaultdict(list)
    for s in np.arange(float(a)+.5,float(b),1.):
        p,p2=RL.at(Q,K,np.array([s,min(K[-1],s+2)])); t=(p2-p)/max(1e-9,np.hypot(*(p2-p))); d=X[:,:2]-p; al=np.abs(d@t); la=d@np.array([-t[1],t[0]]); dr=X[:,2:]@t
        ow=np.array([c.E[i]['oneway'] for i,_ in I]) if half!='q' else None
        ok={'o':ow&(dr>.8)&(np.abs(la)<12),'i':ow&(dr<-.8)&(la>3)&(la<45),'t':~ow&(np.abs(dr)>.8)&(np.abs(la)<12)}[half]&(al<1.5)
        if not ok.any(): lost.append((ch,half,round(s))); continue
        j=int(np.where(ok,al+np.abs(la)*.05,1e9).argmin()); i,v=I[j]; got[(i,bool(dr[j]>0))].append(v)
    for (i,fw),v in got.items():
        w=m if half!='t' or fw else ' '.join(q.translate(str.maketrans('<>','><')) for q in m.split()[::-1])
        out.append('%d|%.1f|%.1f|%s|S|'%(i,max(0,min(v)-.6),max(v)+.6,w+(' ##' if c.E[i]['oneway'] else '')))
open(A[1],'w',newline='\n').write('\n'.join(out)+'\n'); print(len(raw),'readings ->',len(out),'rows on',len({o.split('|')[0] for o in out}),'pieces; metres without a piece',len(lost),lost[:6])
