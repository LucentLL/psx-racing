# streetread.py OUT.json CHAINFIRST=READING.txt ... : roughly read lines (metres along a chain : metres left of it) become paint strips in world metres; every line is laid on the paint of the photo first (snapline.py)
# codes in READING.txt: YY double yellow, Y yellow, B broken 10/30, D dots 3/9 (turn lane opens), S turn lane line, K bike lane line, KD its dots, E edge line, ED its dots, G gore line, H yellow stroke, TL TR middle turn lane (its solid line left / right), A arrow, W word, X railroad X, '!' behind the code = laid as read
import sys,json,os; A=sys.argv[1:]; sys.dont_write_bytecode=True; sys.path[:0]=['.']; sys.argv=['x']
import snapline as SL,street as St,numpy as np,roadline as RL,frames as FR; from scipy.interpolate import PchipInterpolator as PC
c=St.City('C:/Users/mcgee/PSXWork/batch1/from_ground/uc_set10e/Assets/PSXRacing/Resources/charlotte_city.bytes'); CH,P=RL.chains(c); O=[]; LOG=[]
KIND={'B':('lane line','broken','w',.1),'D':('turn lane opens','dots','w',.1),'S':('turn lane','solid','w',.1),'K':('bike lane line','solid','w',.1),'KD':('bike lane line','dots','w',.1),'E':('edge line','solid','w',.1),'ED':('edge line','dots','w',.1),'G':('gore line','solid','w',.2),'H':('yellow hatching','solid','y',.3),'T':('diagonal','solid','w',.3),'YY':('yellow','double','y',.1),'Y':('yellow','solid','y',.1),'TL':('middle turn lane','solid','y',.1),'TR':('middle turn lane','solid','y',.1)}
for a in A[1:]:
    first,F=a.split('='); Q,K=FR.line(c,CH,P,first); gg=np.arange(K[0],K[-1]+1e-6,1.); MM=RL.at(Q,K,gg); TT=RL.at(Q,K,np.clip(gg+15,K[0],K[-1]))-RL.at(Q,K,np.clip(gg-15,K[0],K[-1])); TT/=np.hypot(*TT.T)[:,None]+1e-9; NN=np.c_[-TT[:,1],TT[:,0]]
    f=lambda s,Z:np.c_[np.interp(s,gg,Z[:,0]),np.interp(s,gg,Z[:,1])]; w=lambda s,o:f(np.asarray(s,float),MM)+f(np.asarray(s,float),NN)*np.asarray(o,float)[:,None]; name='chain %s'%first
    for ln in open(F,encoding='utf-8'):
        ln=ln.split('#')[0].strip()
        if not ln: continue
        v=ln.split('|')
        if v[0]=='ZOOM': Z=[float(x) for x in v[1].split(',')]; continue
        cd,hf=v[0],v[1]; raw=cd[-1] in '!@'; pix=cd[-1]=='@'; cd=cd.rstrip('!@'); back=hf=='<'
        if cd in('A','W','X'):
            for u in v[3 if cd!='X' else 2].split():
                s,o=map(float,u.split(':')); X=w([s],[o])[0]; t=f([s],TT)[0]*(-1 if back else 1); t/=np.hypot(*t); nn=np.array([-t[1],t[0]])
                if cd=='X':
                    for k in(1,-1): O.append(dict(road=name,kind='railroad X',style='solid',col='w',width=.4,from_m=int(s),to_m=int(s),pts=np.round([X-t*3-nn*1.1*k,X+t*3+nn*1.1*k],2).tolist()))
                else: O.append(dict(road=name,kind='arrow' if cd=='A' else 'word',style=v[2],col='w',width=0,from_m=int(s),to_m=int(s),pts=[np.round(X,2).tolist()],dir=np.round(t,4).tolist()))
            continue
        q=np.array([[float(x) for x in u.split(':')[:2]] for u in v[2].split()]); kd,st,co,wd=KIND[cd]; two=np.any(np.diff(q[:,0])<=0) or q[-1,0]-q[0,0]<4 or cd in 'GHT'
        if pix:   # read in a zoom that lies in world metres (tmp/worldzoom.py)
            ph=np.radians(Z[2]); t=np.array([np.cos(ph),np.sin(ph)]); nn=np.array([-t[1],t[0]]); m=np.unique(np.r_[np.arange(q[0,0],q[-1,0],16.),q[-1,0]]); y=PC(q[:,0],q[:,1])(m) if len(q)>2 else np.interp(m,q[:,0],q[:,1]); X=np.array(Z[:2])+(m/16-Z[3]/2)[:,None]*t+(Z[4]/2-y/16)[:,None]*nn; k=np.argmin(np.hypot(*(MM[None]-X[[0,-1]][:,None]).transpose(2,0,1)),1); q=np.c_[gg[k],[0,0]]
        elif two: X=w(q[:,0],q[:,1]) if cd!='G' else np.concatenate([w(np.linspace(*q[i:i+2,0],9),np.linspace(*q[i:i+2,1],9)) for i in range(len(q)-1)])
        else:
            m=np.unique(np.r_[np.arange(np.ceil(q[0,0]*2)/2,q[-1,0],.5),q[0,0],q[-1,0]]); b=PC(q[:,0],q[:,1])(m) if len(q)>2 else np.interp(m,q[:,0],q[:,1]); y=b
            if not raw and q[-1,0]-q[0,0]>7:
                t,z,s1,s2=SL.snap(w,m,b,.45,'yy' if cd=='YY' else 'y' if co=='y' else 'w'); y=np.interp(m,t,z); LOG.append((first,cd,hf,q[0,0],q[-1,0],np.abs(y-b).max(),s2))
            m2=np.unique(np.r_[np.arange(np.ceil(q[0,0]),q[-1,0]),q[0,0],q[-1,0]]); X=w(m2,np.interp(m2,m,y))
        nn=None
        if cd in('TL','TR'):   # solid line outside, broken line inside, 0.2 m apart
            d=np.gradient(X,axis=0); d/=np.hypot(*d.T)[:,None]; nn=np.c_[-d[:,1],d[:,0]]; k=1 if cd=='TL' else -1; O.append(dict(road=name,kind=kd,style='broken',col='y',width=.1,from_m=int(q[0,0]),to_m=int(q[-1,0]),pts=np.round(X-nn*.1*k,2).tolist())); X=X+nn*.1*k
        O.append(dict(road=name,kind=kd,style=st,col=co,width=wd,from_m=int(q[:,0].min()),to_m=int(q[:,0].max()),pts=np.round(X[::-1] if back else X,2).tolist()))
# a line that goes on where the next chain begins becomes one line
while True:
    hit=None
    for i,o in enumerate(O):
        p=np.array(o['pts'],float)
        if len(p)<2 or o['kind'] in('yellow hatching','diagonal','gore line','railroad X'): continue
        for j,b in enumerate(O):
            if j==i or (b['kind'],b['style'],b['col'])!=(o['kind'],o['style'],o['col']) or len(b['pts'])<2: continue
            q=np.array(b['pts'],float); d=q[0]-p[-1]; g=np.hypot(*d); t1=p[-1]-p[max(-len(p),-6)]; t1/=np.hypot(*t1); t2=q[min(len(q)-1,5)]-q[0]; t2/=np.hypot(*t2)
            one=bool(set(b['road'][6:].split(' + '))&set(o['road'][6:].split(' + ')))
            if g<(1.6 if one else 11 if o['style']=='broken' else 4) and t1@t2>.95 and abs(t1[0]*d[1]-t1[1]*d[0])<(.5 if o['kind']=='yellow' else .25)+.06*g and d@t1>-.5: hit=(i,j,p,q); break
        if hit: break
    if not hit: break
    i,j,p,q=hit; X=np.concatenate([p,q]); k=np.r_[0,np.cumsum(np.maximum(np.hypot(*np.diff(X,axis=0).T),.01))]; m=np.arange(0,k[-1],1.); from_=O[i]
    if len(k)>12: w_=np.ones(len(k)); X=np.c_[SL.SS(k,X[:,0],lam=60)(np.r_[m,k[-1]]),SL.SS(k,X[:,1],lam=60)(np.r_[m,k[-1]])]
    print('one line:',from_['road'],from_['kind'],from_['to_m'],'and',O[j]['road'],O[j]['from_m']); from_['pts']=X.tolist(); from_['road']=' + '.join(dict.fromkeys((from_['road']+' + '+O[j]['road'].replace('chain ','')).split(' + '))); del O[j]
# two yellow lines that part from one: the later one starts where there is 0.35 m between them; a dash shorter than 5 feet at the end of a broken line goes
from scipy.spatial import cKDTree
done=[]; R=[]; NOSE=[]
for o in O:
    p=np.array(o['pts'],float)
    if o['kind']=='yellow' and done:
        far=cKDTree(np.concatenate(done)).query(p)[0]>.35
        if not far.all():
            k=RL.cum(p); g=np.arange(0,k[-1],.05); far=cKDTree(np.concatenate(done)).query(RL.at(p,k,g))[0]>.35   # every 5 cm: a steep nose lost up to 2 m of its tip at whole meters
            e=np.flatnonzero(np.diff(np.r_[0,far.astype(int),0])); a_=max(zip(e[::2],e[1::2]),key=lambda q:q[1]-q[0],default=None)
            if a_ is None or a_[1]-a_[0]<60: continue
            u,v=g[a_[0]],g[a_[1]-1]; v=k[-1] if a_[1]==len(g) else v
            if __import__('os').environ.get('NOSES'):   # list for finished files: how much longer each end is than with the old cut at whole meters
                f1=cKDTree(np.concatenate(done)).query(p)[0]>.35; e=np.flatnonzero(np.diff(np.r_[0,f1.astype(int),0])); b_=max(zip(e[::2],e[1::2]),key=lambda q:q[1]-q[0],default=None)
                if b_ is None or b_[1]-b_[0]<3: print('NOSE new line',o['road'],o['from_m'],o['to_m'],'%.1f m'%(v-u))
                else:
                    u0,v0=k[b_[0]],k[b_[1]-1]
                    for wh,d,Z in(('start',u0-u,RL.at(p,k,np.r_[u,k[(k>u+.2)&(k<=u0+.01)]])),('end',v-v0,RL.at(p,k,np.r_[k[(k>=v0-.01)&(k<v-.2)],v])[::-1])):
                        if d>.05: NOSE.append(dict(road=o['road'],from_m=o['from_m'],to_m=o['to_m'],end=wh,longer=round(float(d),2),tip=np.round(Z,2).tolist()))
            p=RL.at(p,k,np.r_[u,k[(k>u+.2)&(k<v-.2)],v])
    if o['kind']=='yellow': k=RL.cum(p); done.append(RL.at(p,k,np.arange(0,k[-1],.1)))
    if o['style'] in('broken','dots') and len(p)>2:
        k=RL.cum(p); on,per=(3.05,12.19) if o['style']=='broken' else (.91,3.66); rest=k[-1]%per
        if rest<on/2 and k[-1]>per: p=np.r_[p[k<k[-1]-rest-.05],RL.at(p,k,np.array([k[-1]-rest-.05]))]
    o['pts']=np.round(p,2).tolist(); R.append(o)
O=R
if __import__('os').environ.get('NOSES'): json.dump(NOSE,open(__import__('os').environ['NOSES'],'w')); print(*['NOSE %s %d-%d %s %.2f m longer'%(n['road'],n['from_m'],n['to_m'],n['end'],n['longer']) for n in NOSE],sep='\n')
json.dump(O,open(A[0],'w')); print(len(O),'items'); LOG=[l for l in LOG if l[5]>.3 or l[6]<.35]; print('moved more than 0.3 m, or little of it seen:'); print(*['%s %s %s %.0f-%.0f moved %.2f seen %.0f%%'%(*l[:6],100*l[6]) for l in LOG],sep='\n')
