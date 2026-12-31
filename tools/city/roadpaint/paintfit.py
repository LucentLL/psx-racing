# paintfit.py DUMP.pkl SURVEY.pkl OUT.json : the paint of a street as strips of its own in world metres, fitted between the curbs the county surveyed. Lanes, turn lanes and crossings as read on the photo; no pavement comes from here
import sys,pickle,json,collections; A=sys.argv[1:]; sys.path[:0]=['.']; import numpy as np,roadline as RL,street as St,profile as PF
from scipy.ndimage import maximum_filter1d as MX,minimum_filter1d as MN
from scipy.spatial import cKDTree; from scipy.ndimage import gaussian_filter1d as GF
CT='C:/Users/mcgee/PSXWork/batch1/from_ground/uc_set10e/Assets/PSXRacing/Resources/charlotte_city.bytes'; c=St.City(CT); c.L=[e['length'] for e in c.E]; rd=PF.Read(c,['rd10/strips_10e.txt','rd10/city_all.txt'])
D={d['name']:d for d in pickle.load(open(A[0],'rb'))}; Z=pickle.load(open(A[1],'rb')); CUT=Z['cut']; FT=.3048; G=.3   # lanes begin 1 ft from the curb (the gutter)
EB,WB='Albemarle Road 5930','Albemarle Road 25518'
BOX=json.load(open('rd10/strip_boxes.json'))   # crossings read on the photo, metres on 5930: [bar eastbound | null, bar westbound | null, begin, end]
OUT=[]; LOG=collections.defaultdict(list)
def runs(v):
    o=[];a=0
    for i in range(1,len(v)+1):
        if i==len(v) or v[i]!=v[a]: o.append((a,i,v[a])); a=i
    return o
def counts(d):
    n=len(d['g']); v=[None]*n
    for (i,f),a,b in zip(d['ch'],d['s0'],d['s0'][1:]):
        F,B=rd.piece(i); V=F if f else B[::-1]; m=len(V)
        for j in range(int(np.ceil(a)),min(n,int(np.ceil(b)))): v[j]=V[min(m-1,max(0,int((j-a)/max(1e-6,b-a)*m)))]
    last=None; o=[]
    for x in v: last=x if x not in(None,'J') else last; o.append(last)
    nx=next(x for x in o if x); o=[x or nx for x in o]
    for a,b,x in runs([tuple(x) for x in o]):   # a count over less than 4 m is a seam between two tables, not a lane
        if a and b-a<4: o[a:b]=[o[a-1]]*(b-a)
    return np.array(o)
class Half: pass
def clear(s):   # a turn lane ends at the crossing it leads to; what the table carries on behind it is not one
    for cnt in(s.nL,s.nR):
        for a,b,x in runs(list(cnt)):
            if not x or not s.J[a:b].any(): continue
            q=a+int(np.flatnonzero(s.J[a:b])[0]); 
            if q-a>=10: e=a+int(np.flatnonzero(s.J[a:b])[-1])+1; cnt[q:e]=0; cnt[e:b]=0 if b-e<45 else x
            else: e=a+int(np.flatnonzero(s.J[a:b])[-1])+1; cnt[a:e]=0; cnt[e:b]=0 if b-e<45 else x
def half(nm,other,boxes):
    d=D[nm]; s=Half(); s.d=d; s.n=n=len(d['g']); s.g=np.arange(n); s.yl,s.yr,s.y2=CUT[nm]; s.C=counts(d); s.nL,s.nT,s.nR=s.C.T; s.J=np.zeros(n,bool); [s.J.__setitem__(slice(max(0,int(a)),int(b)+1),True) for _,a,b in boxes]; clear(s)
    s.yc=MN(MX(s.yr,45),45); s.mouth=s.yc-s.yr>1.2
    for _,a,b in boxes:   # the round corner of a crossing is no lane: the curb counts as it is 25 m away
        a,b=max(0,int(a)),min(n-1,int(b)); u,v=max(0,a-25),min(n-1,b+25); s.yc[u:a+1]=np.maximum(s.yc[u:a+1],s.yc[u]); s.yc[b:v+1]=np.maximum(s.yc[b:v+1],s.yc[v])
    cy=np.nan_to_num(other['r0']-(other['p0']+np.array(other['nT'])/2.)*other['w']); H=other['M']+other['N']*cy[:,None]; q,k=cKDTree(H).query(d['M']+d['N']*d['hi'][:,None],distance_upper_bound=60); far=np.array([float((H[min(j,len(H)-1)]-m)@t) if j<len(H) else np.inf for j,m,t in zip(k,d['M'],d['N'])])
    s.flush=s.yl>far-.5   # nothing raised between the halves: the pavement reaches the middle of the other half's lanes
    s.box=boxes
    s.w=np.zeros(n); s.wt=np.zeros(n); s.tr=np.full(n,np.nan); sh=np.zeros(n); s.c=np.zeros(n,int); w2=s.y2[:,1]-s.y2[:,0]; s.ch0=np.isfinite(w2)&(w2<9)&(s.nL>0)&~s.flush&(s.y2[:,1]<far+.5)   # a guide island between the lanes and their turn lane; pavement that reaches the middle of the other half is the other half
    # one lane width between two crossings where the count stays
    near=lambda x,f,b: MX(x.astype(float),1+f+b,origin=int((f-b)//2)*-1)>0
    zL=np.zeros(n,bool); zR=np.zeros(n,bool)
    for a,b,x in runs(list(s.nL)):
        if x: zL[max(0,a-90):b+3]=True
    for a,b,x in runs(list(s.nR)):
        if x: zR[max(0,a-90):b+25]=True
    cut=sorted({0,n}|{int((a+b)/2) for _,a,b in boxes}); 
    for a,b in zip(cut,cut[1:]):
        for u,v,N in runs(list(s.nT[a:b])):
            u+=a; v+=a; k=(~zL&~zR&~s.J&~s.flush&~s.mouth)[u:v]; r=(s.yl-s.yc-2*G)[u:v][k]/N
            if len(r)<20: k=(~s.J&~s.flush&~s.mouth)[u:v]; r=(s.yl-s.yc-2*G)[u:v][k]/np.maximum(1,s.C[u:v].sum(1)[k])
            w=float(np.clip(np.median(r),3.05,3.66)) if len(r) else 3.35
            kb=(~s.J&~s.flush&~s.mouth)[u:v]&((s.nL+s.nR)[u:v]>0); rb_=(s.yl-s.yc-2*G)[u:v][kb]/s.C[u:v].sum(1)[kb]; rb_=rb_[rb_>2.75]   # beside turn lanes all lanes share the room
            s.wt[u:v]=w
            if len(rb_)>25: w=float(np.clip(min(w,np.percentile(rb_,30)),3.0,3.66))
            s.w[u:v]=w
            if len(r) and np.median(r)<3.0: LOG['narrow'].append((nm,u,v,round(float(np.median(r))/FT,1)))
        # beside open turn lanes the lanes share the room there is, metre by metre; elsewhere they keep the width they have between the crossings
        wl=np.where(s.flush|s.mouth|s.J|s.ch0|HATCH[nm]|EDGES[nm],np.nan,(s.yl-s.yc-2*G)/np.maximum(1,s.C.sum(1)))[a:b]; tl_=(s.nL+s.nR)[a:b]>0; op=(zL|zR)[a:b]&~tl_
        w1=np.where(~op&(wl>3.0)&(wl<s.wt[a:b]+.9),np.clip(wl,3.0,3.66),np.nan)
        k_=np.isfinite(w1); s.w[a:b]=np.interp(np.arange(b-a),np.flatnonzero(k_),w1[k_]) if k_.sum()>5 else s.wt[a:b]
        s.w[a:b]=GF(s.w[a:b],20.,mode='nearest')   # a new width comes in over some 100 ft, never by a step
        # the right edge of the through lanes, smooth from crossing to crossing
        # RULE: every metre offers the places the curbs allow; the one nearest to the line so far counts. So lanes run straight past a paved shoulder, a pocket or a bay nobody has read
        # a through lane that goes on as a right-turn or exit lane: the others keep their place, so the line that is fitted moves over by a lane there
        for c_ in range(a+1,b):
            dT,dR=int(s.nT[c_])-int(s.nT[c_-1]),int(s.nR[c_])-int(s.nR[c_-1])
            if dT*dR<0 and not s.J[c_-3:c_+3].any(): sh[c_:b]+=np.sign(dR)*min(abs(dT),abs(dR))*s.w[c_]; s.c[c_:b]+=np.sign(dR)*min(abs(dT),abs(dR))
        wz=np.zeros(n)
        full=np.zeros(n,bool)
        for t_ in TL:
            if t_['nm']==nm and t_['side']=='L': [full.__setitem__(slice(int(u_),int(v_)+1),True) for u_,v_ in t_['solid']]
        for w_ in WEDGE:
            if w_['nm']==nm: on_=(s.g>=w_['at'][0])&(s.g<=w_['at'][-1]); wz[on_]=np.interp(s.g[on_],w_['at'],w_['w'])
        C1=np.full((b-a,2),np.nan); W=np.zeros(b-a); sure=np.zeros(b-a,bool); lo_=np.full(b-a,np.nan); hi_=np.full(b-a,np.nan); soft=np.full(b-a,np.nan)
        for j in range(a,b):
            if s.J[j]: continue
            if np.isfinite(FIX[nm][j]): C1[j-a]=FIX[nm][j]-s.nT[j]*s.w[j]-sh[j]; W[j-a]=1.; sure[j-a]=True; continue
            q=j-a; R=s.yc[j]+G-sh[j]; L=s.yl[j]-G-s.nT[j]*s.w[j]-sh[j] if not s.flush[j] else np.nan; e=L-R; l_,r_=bool(s.nL[j]),bool(s.nR[j])
            if EDGES[nm][j]:
                if not l_ and not zL[j] and np.isfinite(L): C1[q]=L; W[q]=1.; sure[q]=True
                elif full[j] and np.isfinite(L): C1[q]=L-3.3*s.nL[j]; W[q]=.5; sure[q]=True   # beside a shoulder nothing holds the lines but the turn lane where it has its full width
                if np.isfinite(e): lo_[q],hi_[q]=R,L-2.9*s.nL[j]*full[j]   # not where the turn lane still opens
                continue
            if np.isfinite(e) and not s.ch0[j]:   # the through lanes stand between both curbs, and leave a read turn lane its 9.5 ft
                u_,v_=R+2.9*s.nR[j],L-2.9*s.nL[j]
                if u_>v_: u_=v_=R+max(0.,e)*(s.nR[j]/(s.nR[j]+s.nL[j]) if l_ or r_ else .5)
                lo_[q],hi_[q]=u_,v_
            if np.isfinite(e) and -.6<e<1.3 and not l_ and not r_: C1[q]=(L+R)/2; W[q]=1.; sure[q]=True
            elif l_ and r_:   # between two turn lanes: each gets its share of what the hatched wedge read there leaves
                if np.isfinite(e) and e>2.4*(s.nL[j]+s.nR[j]) and not s.ch0[j]: soft[q]=R+max(0.,e-wz[j])*s.nR[j]/(s.nR[j]+s.nL[j])
            elif l_: C1[q]=R; W[q]=1.
            elif r_: C1[q]=L; W[q]=1.*np.isfinite(L)
            elif zL[j] and zR[j]:   # both curbs may be on their way out: only where both still agree
                if np.isfinite(e) and abs(e)<.6: C1[q]=(L+R)/2; W[q]=1.
            elif zL[j]: C1[q]=(R,L) if abs(np.nan_to_num(e,nan=9.))<.6 else R; W[q]=1.
            elif zR[j]: C1[q]=L; W[q]=1.*np.isfinite(L)
            else: C1[q]=(L,R); W[q]=.8
            if s.mouth[j]: C1[q][np.isclose(C1[q],R)]=np.nan; W[q]=W[q] if np.isfinite(C1[q]).any() else 0.
        k=(W>0)&np.isfinite(C1).any(1)
        if k.sum()<8: s.tr[a:b]=s.yc[a:b]+G; LOG['no curb'].append((nm,a,b)); continue
        st=np.flatnonzero(k); C2=C1[st]; w0=W[st]; first=sure[st] if sure.sum()>=30 else np.ones(len(st),bool); y=np.nanmean(C2,1); F=np.interp(np.arange(b-a),st[first],np.array([np.median(y[first][max(0,i-6):i+7]) for i in range(int(first.sum()))])); rb=np.ones(len(st))
        for it in range(14):
            dd=np.abs(C2-F[st][:,None]); y=np.where(np.nan_to_num(dd[:,0],nan=99.)<=np.nan_to_num(dd[:,1],nan=99.),C2[:,0],C2[:,1]); e=y-F[st]
            rb=np.where(np.abs(e)<1.,(1-(e/1.)**2)**2,0.) if it>2 else 1/np.maximum(.3,np.abs(e))
            pr=F; Wg=np.full(b-a,2e-3); Yg=pr*2e-3; k_=np.isfinite(soft); Wg[k_]+=.05; Yg[k_]+=.05*soft[k_]
            if it>1:
                k_=np.nan_to_num(lo_-F)>0; Wg[k_]+=.6; Yg[k_]+=.6*lo_[k_]; k_=np.nan_to_num(F-hi_)>0; Wg[k_]+=.6; Yg[k_]+=.6*hi_[k_]
            np.add.at(Wg,st,w0*rb); np.add.at(Yg,st,w0*rb*y); F=RL.smooth(Yg/Wg,1.,160.*np.mean(Wg)**(1/6.),w=Wg)
        e=y-F[st]; s.tr[a:b]=F+sh[a:b]; s.fit=getattr(s,'fit',[])+[(a,b,round(float(np.median(np.abs(e))),2),round(float(np.percentile(np.abs(e),90)),2))]
    s.tl=s.tr+s.nT*s.w; return s
def world(s,y,a,b): j=np.arange(max(0,int(a)),min(s.n,int(b)+1)); y=np.broadcast_to(y,(s.n,)); return (s.d['M'][j]+s.d['N'][j]*np.asarray(y)[j][:,None])
def put(s,nm,kind,style,y,on,col='w',wd=.1,least=2):
    on=np.asarray(on,bool)&~s.J&np.isfinite(y)
    for a,b,x in runs(list(on)):
        if x and b-a>=least: OUT.append(dict(road=nm,kind=kind,style=style,col=col,width=wd,from_m=int(a),to_m=int(b-1),pts=np.round(world(s,y,a,b-1),2).tolist()))
def limit(s,o):   # the left limit of the pavement that belongs to this half
    s.lb=s.yl-G; H=o.d['M']+o.d['N']*o.tl[:,None]; q,k=cKDTree(H).query(s.d['M']+s.d['N']*s.tl[:,None]); y=((H[k]-s.d['M'])*s.d['N']).sum(1)-.25; f=s.flush&(q<40); s.lb=np.where(f,np.minimum(s.lb,y),s.lb)
    s.ch=np.zeros(s.n,bool); s.i0=np.full(s.n,np.nan)
    m=s.lb-s.tl; w2=s.y2[:,1]-s.y2[:,0]; near=np.zeros(s.n,bool)
    for a,b,x in runs(list(s.nL)):
        if x: near[max(0,a-5):b+5]=True
    s.ch=near&(m<2.3)&(w2>2.2)&(w2<9)&~s.flush; [s.ch.__setitem__(slice(a,b),False) for a,b,x in runs(list(s.ch)) if x and b-a<12]; s.i0=np.where(s.ch,s.y2[:,0]+G,np.nan); s.i1=np.where(s.ch,s.y2[:,1]-G,np.nan)
def paint(s,nm):
    n,g=s.n,s.g; lb=s.lb; rb=s.yc+G; top=int(s.nT.max())
    for k in range(int(s.c.min())+1,int(s.c.max())+top): put(s,nm,'lane line','broken',s.tr+(k-s.c)*s.w,(s.nT>k-s.c)&(k>s.c))   # counted from the same lane all along, also when the right one leaves
    # a through lane that opens at the left: short dots until it is there
    for a,b,N in runs(list(s.nT)):
        if a and N>s.nT[a-1] and not s.J[max(0,a-3):a+3].any():
            m=lb-s.tl; j=a-1
            while j>0 and j>a-80 and m[j]>.4 and not s.J[j]: j-=1
            v=np.zeros(n,bool); v[j+1:a]=True; put(s,nm,'opening lane','dots',s.tl,v)
    LB=[]
    def grow(s,buf,a,b):   # before the nose of a guide island the hatched strip opens like its line on the photo: over 40 m, or as far as the turn lane is there
        q=a+int(np.flatnonzero(s.ch[a:b])[0]); u=max(a,q-40); h=buf[min(b-1,q+1)]; j=np.arange(u,q+1); buf[u:q+1]=h*(j-u)/max(1,q-u); buf[a:u]=0.
    for side,cnt in(('L',s.nL),('R',s.nR)):
        room=(np.where(s.ch,s.i1,lb)-s.tl) if side=='L' else s.tr-rb; edge=s.tl if side=='L' else s.tr; eid=s.c+s.nT if side=='L' else s.c; sg=1 if side=='L' else -1
        zz=[]
        if side=='L':
            for a,b,x in runs(list(cnt)):   # behind the end of the median beside it a turn lane keeps the room it had
                if x and b-a>25: room[b-7:b]=np.minimum(np.where(np.isfinite(room[b-7:b]),room[b-7:b],99.),np.nanmedian(room[b-16:b-7]))   # the round end of the median
                if x and s.flush[a:b].any():
                    q=a+int(np.flatnonzero(s.flush[a:b])[0]); 
                    if q>a+5: room[q:b]=np.minimum(np.where(np.isfinite(room[q:b]),room[q:b],99.),np.nanmedian(room[max(a,q-6):q]))
        for a,b,x in runs(list(cnt)):
            if not x: continue
            if zz and a-zz[-1][1]<12 and not s.J[zz[-1][1]:a+1].any() : zz[-1][1]=b; zz[-1][2].append((a,b,int(x)))
            else: zz.append([a,b,[(a,b,int(x))]])
        for a,b,parts in zz:
            if s.J[a:b].mean()>.5: continue
            while b>a+5 and s.J[b-1]: b-=1
            if side=='L' and s.flush[b-1]:   # the line ends at the median's nose, not in the opening behind it
                q=b-1
                while q>a+5 and s.flush[q]: q-=1
                if b-1-q<20: b=q+2
            r=room[a:b]; ok=np.isfinite(r); full=float(np.nanmedian((r-np.where(s.ch[a:b],(s.i0-s.tl)[a:b],0.) if side=='L' else r)[-min(len(r),40):])) if ok.any() else np.nan; N=max(p[2] for p in parts)
            if not np.isfinite(full) or full<2.6: LOG['turn lane without room'].append((nm,side,a,b,N,None if not np.isfinite(full) else round(full/FT,1)))
            if not np.isfinite(full) or full<1.8: continue
            m=np.where(np.isfinite(room),room,full); j=a; ms=GF(m,4.)
            while j>0 and m[j]>.4 and not s.J[j] and a-j<110 and not(side=='L' and s.flush[j]) and not(side=='R' and s.mouth[j]) and eid[j]==eid[a] and (a-j<12 or ms[j]-ms[max(0,j-45):j].min()>.15): j-=1     # back to where the curb comes to the lane line, or to where it runs beside it again, or to the opening before
            if side=='R' and a and s.c[a]!=s.c[a-1]: j=a-1   # a through lane goes on as the turn lane: it has no taper
            wd=max(2.9,min(3.5,full/N)); buf=np.where(s.ch,np.nan_to_num(s.i0-s.tl),np.maximum(0.,m-N*wd)) if side=='L' else np.zeros(n)
            isl=s.ch[a:b].any() and side=='L'; hatched=side=='L' and (isl or any(HATCH[nm][u:v].any() for u,v,_ in parts)); buf=np.where(buf>.45,buf,0.) if hatched else np.zeros(n)
            if hatched:   # the strip grows from its first metre, never by a jump
                on=np.zeros(n,bool); on[a:b]=True; buf=np.where(on,buf,0.); 
            wg=next((w for w in WEDGE if w['nm']==nm and side=='L' and w['at'][0]<b and w['at'][-1]>a),None)
            if wg:   # a hatched wedge read on the photo: its widths and chevrons as they are there; along a raised island there is no paint
                on=(g>=wg['at'][0])&(g<=wg['at'][-1]); buf=np.where(on,np.interp(g,wg['at'],wg['w']),np.where(s.ch,np.nan_to_num(s.i0-s.tl),0.)); hatched=True
            bay=np.minimum(m-buf,N*wd) if not hatched else m-buf; sol=max(a,b-60) if b-a>75 else a
            while sol<b-8 and m[sol]<.8*min(full,wd): sol+=1
            if hatched and (buf>0).any(): isl and not wg and grow(s,buf,a,b); h0=int(np.flatnonzero(buf>0)[0]); sol=min(sol,h0)
            if side=='R' and EXITS[nm][a:b].any(): sol=b-1; j=max(j,a-1)
            row=next((t for t in TL if t['nm']==nm and t['side']==side and any(u<b and w>a for u,w in t['solid'])),None); dt=np.zeros(n,bool); v=np.zeros(n,bool)
            if row: row['used']=True
            if row:   # solid and dotted exactly as long as on the photo
                [v.__setitem__(slice(u,w+1),True) for u,w in row['solid']]; [dt.__setitem__(slice(u,w+1),True) for u,w in row['dots']+row['broken']]; sol=min(u for u,w in row['solid']); b=max(b,max(w for u,w in row['solid'])+1)
                if not row['dots']+row['broken']: dt[j+1:sol]=True
                dt&=~v; j=int(np.flatnonzero(dt)[0])-1 if dt.any() else sol-1; m[a:b]=np.where(np.isfinite(m[a:b]),m[a:b],full)
            else: dt[j+1:sol]=True; v[sol:b]=True
            bk=np.zeros(n,bool); [bk.__setitem__(slice(u,w+1),True) for u,w in(row['broken'] if row else [])]; put(s,nm,'turn lane opens','dots',edge,dt&~bk); put(s,nm,'turn lane opens','broken',edge,dt&bk); put(s,nm,'turn lane','solid',np.where((side=='L')&(edge>lb)&(edge<lb+.6),lb,edge),v)
            if hatched and (buf>0).any():
                if wg: v=on.copy()
                v=v&(buf>=0 if wg else buf>0); put(s,nm,'strip beside the turn lane','solid',edge+buf,v); q=np.flatnonzero(v); t=float(q[-1])-2
                for t_ in(wg['tips'] if wg else []):
                    h=buf[int(t_)]; y=edge[int(t_)]; P=[world(s,y+h/2,t_,t_)[0],world(s,y,t_+h/2,t_+h/2)[0],world(s,y+h,t_+h/2,t_+h/2)[0]]; [OUT.append(dict(road=nm,kind='chevron',style='solid',col='w',width=.3,from_m=int(t_),to_m=int(t_),pts=np.round([P[0],p],2).tolist())) for p in P[1:]]
                while t>q[0]+4 and not wg:
                    if s.ch[int(t)] or s.ch[min(n-1,int(t)+3)]: t-=2.; continue
                    h=buf[int(t)]; 
                    if h>.7: y=edge[int(t)]; P=[world(s,y+h/2,t,t)[0],world(s,y,t+h/2,t+h/2)[0],world(s,y+h,t+h/2,t+h/2)[0]]; [OUT.append(dict(road=nm,kind='chevron',style='solid',col='w',width=.3,from_m=int(t),to_m=int(t),pts=np.round([P[0],p],2).tolist())) for p in P[1:]]
                    t-=13.
            for q in range(1,N):
                y=edge+sg*(buf+(m-buf)*q/N); v=np.zeros(n,bool); on=[p for p in parts if p[2]>q]; v[max(j,on[0][0]-0):b]=True; v&=m-buf>N*2.6; u_=v.copy(); u_[sol:]=False; v[:sol]=False; 
                if row and row['btw']:
                    for st_,rs in zip(('solid','dots','broken'),row['btw']): v=np.zeros(n,bool); [v.__setitem__(slice(u0,w0+1),True) for u0,w0 in rs]; put(s,nm,'between turn lanes',st_,y,v)
                    continue
                put(s,nm,'between turn lanes','dots',y,u_); put(s,nm,'between turn lanes','solid',y,v)
            for q in range(N):
                own=row['arrows'] if row else []
                for t in(own if row else(b-17,b-45)):
                    if side=='R' and EXITS[nm][int(max(0,t))]: continue
                    if t<a+2 and not own and not(t==b-17): continue
                    if not row and (t<max(j,0) or s.J[int(t)] or m[int(t)]<2.4): continue
                    if q and not any(p[0]<=t<p[1] and p[2]>q for p in parts): continue
                    y=edge[int(t)]+sg*(buf[int(t)]+(m[int(t)]-buf[int(t)])*(q+.5)/N) if side=='L' else edge[int(t)]-min(m[int(t)],3.66)*(q+.5)/N
                    p=world(s,y,t,t)[0]; OUT.append(dict(road=nm,kind='arrow',style=('u-turn' if row and row['uturn'] else 'left') if side=='L' else 'right',col='w',width=0,from_m=int(t),to_m=int(t),pts=[np.round(p,2).tolist()],dir=np.round(s.d['T'][int(t)],4).tolist()))
            for t in(row['words'] if row else []):
                y=edge[t]+sg*(max(buf[t],0)+(m[t]-buf[t])/2) if side=='L' else edge[t]-min(m[t],3.66)/2; OUT.append(dict(road=nm,kind='word',style='ONLY',col='w',width=0,from_m=t,to_m=t,pts=[np.round(world(s,y,t,t)[0],2).tolist()],dir=np.round(s.d['T'][t],4).tolist()))
            LB.append((side,a,b,j,round(full/FT,1),N,hatched))
    # white edge line only where the pavement goes on for more than 3 ft beside the lanes
    zR=np.zeros(n,bool); [zR.__setitem__(slice(max(0,j),b+25),True) for sd,a,b,j,*_ in LB if sd=='R']
    wide=(s.tr-rb>.9)&~zR; far=MN(MX((wide|s.mouth|s.J).astype(int),41),41)>0
    for a,b,x in runs(list(far)):
        if x and wide[a:b].sum()<150: far[a:b]=False
    put(s,nm,'edge line','solid',s.tr,(wide&far&~s.mouth)|EDGES[nm],least=15)
    zl=np.zeros(n,bool); [zl.__setitem__(slice(max(0,j-20),b+8),True) for sd,a,b,j,*_ in LB if sd=='L']; opn=MX(s.flush.astype(int),25)>0
    for side,ex in(('left',(lb-s.tl>1.5)&~opn&~zl),('right',(s.tr-rb>1.5)&~zR&~far&(MX(s.mouth.astype(int),31)==0))):
        for a,b,x in runs(list(ex&~s.J)):
            if x and b-a>=20: q_=s.d['M'][(a+b)//2]; LOG['pavement wider than the lanes read, 5 ft and more'].append((nm[15:],side,a,b,round(float(np.max((lb-s.tl if side=='left' else s.tr-rb)[a:b]))/FT),tuple(np.round(q_).astype(int).tolist())))
    # yellow only where nothing raised lies between the halves over more than 45 m
    v=np.zeros(n,bool)
    for a,b,x in runs(list(s.flush&~s.J)):
        if x and b-a>45: v[a:b]=True
    y=s.tl.copy()
    for sd,a,b,j,f,N,h in LB:
        if sd=='L': y[j:b]=np.maximum(s.tl,lb)[j:b]
    put(s,nm,'yellow','solid',y,v,'y')
    for bar,a,b in s.box:   # stop bar, 2 ft
        if bar is None or not 1<bar<n-1: continue
        t=int(bar); left=next((s.tl[t]+max(2.9,(lb[t]-s.tl[t]) if not s.flush[t] else 3.35*N) for sd,u,v_,j,f,N,h in LB if sd=='L' and u-5<=t<=v_+8),s.tl[t]); 
        if not s.flush[t]: left=min(left,lb[t])
        OUT.append(dict(road=nm,kind='stop bar',style='solid',col='w',width=.6,from_m=t,to_m=t,pts=np.round([world(s,rb[t],t,t)[0],world(s,left,t,t)[0]],2).tolist()))
    return LB
E1,W1=D[EB],D[WB]; te,tw=cKDTree(E1['M']),cKDTree(W1['M'])
def toE(x): return min(len(E1['M'])-1,max(0,int(round(x))-2))   # the pictures count along the unsmoothed line, 2 m ahead
def toW(x): return int(tw.query(E1['M'][toE(x)])[1])
be=[(None if q[0] is None else toE(q[0]),toE(q[2]),toE(q[3])) for q in BOX]; bw=[(None if q[1] is None else toW(q[1]),toW(q[3]),toW(q[2])) for q in BOX]
EDGES={EB:np.zeros(len(E1['g']),bool),WB:np.zeros(len(W1['g']),bool)}
for h_,a_,b_ in json.load(open('rd10/strip_edges.json')): q_=sorted((toE(a_),toE(b_)) if h_=='o' else (toW(a_),toW(b_))); EDGES[EB if h_=='o' else WB][int(q_[0]):int(q_[1])]=True   # white edge line seen on the photo
EXITS={EB:np.zeros(len(E1['g']),bool),WB:np.zeros(len(W1['g']),bool)}
for h_,a_,b_ in json.load(open('rd10/strip_exits.json')): q_=sorted((toE(a_),toE(b_)) if h_=='o' else (toW(a_),toW(b_))); EXITS[EB if h_=='o' else WB][int(q_[0])-3:int(q_[1])+4]=True   # a lane that leaves for a ramp: dots, no arrow
def rng(h,t): q=[toE(x) if h=='o' else toW(x) for x in t]; return (min(q),max(q))
TL=[]
for l in open('rd10/strip_tl.txt',encoding='utf-8'):   # turn lanes read on the photo with the paint laid over it
    if l[0]=='#' or not l.strip(): continue
    h_,sd,so,do,ar,wo,*bt=l.rstrip('\n').split('|'); ut='u' in ar; ar=ar.replace('u',''); g_=lambda x:[rng(h_,[float(u) for u in p.split('-')]) for p in x.split(',') if p]; p_=lambda x:[toE(float(u)) if h_=='o' else toW(float(u)) for u in x.split(',') if u]
    TL.append(dict(nm=EB if h_=='o' else WB,side=sd,solid=g_(so),dots=g_(','.join(q for q in do.split(',') if q[:1]!='b')),broken=g_(','.join(q[1:] for q in do.split(',') if q[:1]=='b')),arrows=p_(ar),words=p_(wo),uturn=ut,btw=[g_(x) for x in(bt[0]+';;').split(';')[:3]] if bt else None,used=False))
WEDGE=[]
for l in open('rd10/strip_wedge.txt',encoding='utf-8'):
    if l[0]=='#' or not l.strip(): continue
    h_,w_,t_=l.strip('\n').split('|'); w_=sorted((toE(float(u.split(':')[0])) if h_=='o' else toW(float(u.split(':')[0])),float(u.split(':')[1])) for u in w_.split(',')); WEDGE.append(dict(nm=EB if h_=='o' else WB,at=[q[0] for q in w_],w=[q[1] for q in w_],tips=[toE(float(u)) if h_=='o' else toW(float(u)) for u in t_.split(',') if u]))
HATCH={EB:np.zeros(len(E1['g']),bool),WB:np.zeros(len(W1['g']),bool)}; SEEN={k:np.zeros(len(v),bool) for k,v in HATCH.items()}
for f in('rd10/strips_10e.txt','rd10/city_all.txt'):
    for l in open(f):
        q=l.split('|')
        for nm in(EB,WB):
            d=D[nm]
            for (i,fw),a in zip(d['ch'],d['s0']):
                if i==int(q[0]):   # the first table that knows a metre counts
                    k=slice(int(round(a+float(q[1]))),int(round(a+float(q[2])))+1); 
                    if 'Y' in q[3] and 'l' in q[3]: HATCH[nm][k]|=~SEEN[nm][k]
                    SEEN[nm][k]=True
FIX={EB:np.full(len(E1['g']),np.nan),WB:np.full(len(W1['g']),np.nan)}
for l in open('rd10/strip_fix.txt',encoding='utf-8'):   # left edge of the through lanes read on the photo
    if l[0]=='#' or not l.strip(): continue
    h_,p_=l.strip().split('|'); p_=[[float(v) for v in q.split(':')] for q in p_.split(',')]; nm=EB if h_=='o' else WB; d=D[nm]; at=[]
    for st,o in p_: j=toE(st) if h_=='o' else toW(st); P=E1['M'][toE(st)]+E1['N'][toE(st)]*o; at.append((j,float((P-d['M'][j])@d['N'][j])))
    at.sort(); u_=np.arange(at[0][0],at[-1][0]+1); FIX[nm][u_]=np.interp(u_,[q[0] for q in at],[q[1] for q in at])
S_={}
for nm,o,bx in((EB,W1,be),(WB,E1,bw)): S_[nm]=half(nm,o,bx)
limit(S_[EB],S_[WB]); limit(S_[WB],S_[EB])
for nm in(EB,WB): lb_=paint(S_[nm],nm); print(nm,'turn lanes',len(lb_),'worst fits (from, to, median, 9 of 10, m)',sorted(S_[nm].fit,key=lambda q:-q[3])[:5])
def both(nm,na,nb,box,Y,bay):   # a two-way street between two curbs: lanes na along it, nb against it; Y = [from, to] of the yellow hatching, bay = [first dot, full from, bar] of the left-turn lane behind it
    d=D[nm]; s=Half(); s.d=d; s.n=n=len(d['g']); g=np.arange(n); yl,yr,_=CUT[nm]; r=MN(MX(yr,45),45); l=MX(MN(yl,45),45); s.J=np.zeros(n,bool)
    for bar,a,b in box: s.J[max(0,int(a)):int(b)+1]=True
    from scipy.ndimage import median_filter as MF
    r=GF(MF(r,41,mode='nearest'),15,mode='nearest'); l=GF(MF(l,41,mode='nearest'),15,mode='nearest'); W=l-r-2*G; k=(g>30)&(g<Y[0]-30)&~s.J; W0=float(np.median(W[k])); w=min(3.66,W0/(na+nb)); e=(W0-(na+nb)*w)/2; mid=np.maximum(0.,W-W0); mid=np.where(g<Y[0],0.,mid)
    ya=r+G+e+na*w; yb=ya+mid; free=np.ones(n,bool); LOG['two-way'].append((nm,'lane ft',round(w/FT,1),'beside them ft',round(e/FT,1),'middle ft',round(float(mid.max())/FT,1)))
    for q in range(1,na): put(s,nm,'lane line','broken',ya-q*w,free)
    for q in range(1,nb): put(s,nm,'lane line','broken',yb+q*w,free)
    t=np.clip((g-Y[1])/30.,0,1); t=t*t*(3-2*t); put(s,nm,'yellow','solid',yb+.1,free,'y'); put(s,nm,'yellow','solid',ya*(1-t)+yb*t-.1,g<Y[1]+30,'y')
    put(s,nm,'yellow','solid',yb-.1,g>=Y[1]+30,'y')
    for u in np.arange(Y[1]-4,Y[0]+4,-14.): 
        h=mid[int(u)]
        if h>.8: P=[world(s,yb,u-h/2,u-h/2)[0],world(s,ya,u+h/2,u+h/2)[0]]; OUT.append(dict(road=nm,kind='yellow hatching',style='solid',col='y',width=.3,from_m=int(u),to_m=int(u),pts=np.round(P,2).tolist()))
    put(s,nm,'turn lane opens','dots',ya,(g>=bay[0])&(g<bay[1])); put(s,nm,'turn lane','solid',ya,(g>=bay[1])&(g<bay[2]))
    for u in(bay[2]-17,bay[2]-70): OUT.append(dict(road=nm,kind='arrow',style='left',col='w',width=0,from_m=int(u),to_m=int(u),pts=[np.round(world(s,(ya+yb)/2,u,u)[0],2).tolist()],dir=np.round(d['T'][int(u)],4).tolist()))
    OUT.append(dict(road=nm,kind='stop bar',style='solid',col='w',width=.6,from_m=bay[2],to_m=bay[2],pts=np.round([world(s,r+G,bay[2],bay[2])[0],world(s,yb-.3,bay[2],bay[2])[0]],2).tolist()))
for l in open('rd10/strip_arrows.txt'):   # arrows of the through lanes, as seen on the photo: half | metre on 5930 | a word per through lane, from the left
    if l[0]=='#' or not l.strip(): continue
    h_,st,ws=l.strip().split('|'); nm=EB if h_=='o' else WB; s=S_[nm]; t=toE(float(st)) if h_=='o' else toW(float(st)); ws=ws.split(); N=int(s.nT[t])
    if len(ws)!=N: LOG['arrows of another lane count'].append((h_,st,len(ws),N)); continue
    for k,x in enumerate(ws):
        if x!='-': OUT.append(dict(road=nm,kind='arrow',style={'t':'through','tr':'through right','r':'right','tl':'through left'}[x],col='w',width=0,from_m=t,to_m=t,pts=[np.round(world(s,s.tl-(k+.5)*s.w,t,t)[0],2).tolist()],dir=np.round(s.d['T'][t],4).tolist()))
for q in json.load(open('rd10/strip_two.json')): both(*q)   # name, lanes along, lanes against, crossings [bar, from, to], hatching, turn lane

# stop bars read together with the crosswalks (MEDIANS) stand instead of mine, those of the side streets too
C_=json.load(open('C:/Users/mcgee/PSXWork/batch1/from_medians/albemarle/crossings.json')); hb=[np.array([b['p0'],b['p1']]) for b in C_['stop_bars']]; mh=np.array([h.mean(0) for h in hb]); n0=len(OUT)
OUT=[o for o in OUT if o['kind']!='stop bar' or np.hypot(*(mh-np.mean(o['pts'],0)).T).min()>14]; print('stop bars: mine out',n0-len(OUT),'his in',len(hb))
for b,h in zip(C_['stop_bars'],hb):
    k=int(te.query(h.mean(0))[1]); OUT.append(dict(road='Albemarle Road',kind='stop bar',style='solid',col='w',width=b.get('width',.6),from_m=k,to_m=k,pts=h.tolist()))
# lines read on the photo beside the road itself, like a slip lane: [kind, style, color, [[metre on 5930, metres to the left], ...]]
from scipy.interpolate import PchipInterpolator as PC_
for kd,st_,co,P in json.load(open('rd10/strip_extra.json')):
    if kd=='word':   # a word on the road: its middle, read against the half it lies in
        m,o_=P[0]; b_=toE(m); t_=E1['T'][b_]*(1 if o_<8 else -1); OUT.append(dict(road='read on the photo',kind=kd,style=st_,col=co,width=0,from_m=int(m),to_m=int(m),pts=[np.round(E1['M'][b_]+E1['N'][b_]*o_,2).tolist()],dir=np.round(t_,4).tolist())); continue
    P=np.array(P); q=np.array([E1['M'][toE(m)]+E1['N'][toE(m)]*o_ for m,o_ in P]); u=np.r_[0,np.cumsum(np.hypot(*np.diff(q,axis=0).T))]; t=np.linspace(0,u[-1],max(2,int(u[-1])+1)); q=np.c_[PC_(u,q[:,0])(t),PC_(u,q[:,1])(t)]
    OUT.append(dict(road='read on the photo',kind=kd,style=st_,col=co,width={'gore line':.2,'school line':.6,'diagonal':.3,'yellow hatching':.3,'mouth line':.2,'railroad line':.6,'railroad X':.4}.get(kd,.1),from_m=int(P[0,0]),to_m=int(P[-1,0]),pts=np.round(q,2).tolist()))
for t_ in TL:
    if not t_['used']: LOG['read turn lane without a lane'].append((t_['nm'][15:],t_['side'],t_['solid']))
# nothing outside the surveyed pavement or on a median: what lies there is cut off, and counted
from shapely import geometry as G_,prepared,ops
from shapely.strtree import STRtree
U_=Z['Um'].buffer(.06).buffer(-.11); cells={}; off=collections.Counter(); KEEP=[]
def around(q):
    k=tuple((q.mean(0)//200).astype(int))
    if k not in cells: x,y=k[0]*200,k[1]*200; cells[k]=U_.intersection(G_.box(x-260,y-260,x+460,y+460))
    return cells[k]
CW=C_['crosswalks']; at=sorted(((x['at_m'],x) for x in CW+[dict(b,bar=1) for b in C_['stop_bars']]),key=lambda t:t[0]); GR=[]
for a_,x in at:
    if GR and a_-GR[-1][-1][0]<30: GR[-1].append((a_,x))
    else: GR.append([(a_,x)])
XB=[]
for q in GR:
    if sum('bar' not in x for _,x in q)<2: continue
    H_=[G_.LineString([x['p0'],x['p1']]).buffer(x['width']/2,cap_style=2) for _,x in q if 'bar' not in x]; w_=ops.unary_union(H_); cx=w_.centroid
    for _,x in q:   # the bars across the road itself, not those of the side streets
        if 'bar' in x:
            l=G_.LineString([x['p0'],x['p1']]); k=int(te.query(np.array(l.centroid.coords[0]))[1]); u=np.array(x['p1'])-x['p0']; u/=np.hypot(*u)
            if abs(float(u@E1['N'][k]))>.7 and l.distance(w_)<12: H_.append(l)
    XB.append(ops.unary_union(H_).convex_hull.buffer(.05))
XB=ops.unary_union(XB); print('crossings with bars and crosswalks',len(GR),'closed for lines',len(getattr(XB,'geoms',[XB])))
for o in OUT:
    q=np.array(o['pts'])
    if o['road']!='Albemarle Road' and (o['kind'] in('arrow','word','stop bar') or len(q)<2) : pass
    elif o['road']!='Albemarle Road':
        l=G_.LineString(q)
        if l.intersects(XB):
            g_=l.difference(XB); P_=[np.array(x.coords) for x in getattr(g_,'geoms',[g_]) if x.length>1]; OUT.extend([{**o,'pts':x.tolist()} for x in P_[1:]])
            if not P_: continue
            q=P_[0]
    if o['road']=='Albemarle Road': KEEP.append(o); continue   # a bar read on the photo may lie on a private drive, where the survey has no road
    if len(q)<2: (KEEP.append(o) if around(q).contains(G_.Point(q[0])) else off.update({o['kind']+' (count)':1})); continue
    parts=[q[i:i+201] for i in range(0,len(q)-1,200)]; got=[]
    for t in parts:
        l=G_.LineString(t); g_=l.intersection(around(t)); off[o['kind']]+=l.length-g_.length; l.length-g_.length>1.5 and LOG['cut there'].append((o['road'][15:],o['kind'],o['from_m'],o['to_m'],round(l.length-g_.length,1),tuple(np.round(l.difference(around(t)).centroid.coords[0]).astype(int).tolist()))); got+=[np.array(x.coords) for x in getattr(g_,'geoms',[g_]) if x.geom_type=='LineString' and x.length>.25]
    J_=[]
    for t in got:   # in one piece again, so that the dashes keep their beat
        if J_ and np.hypot(*(J_[-1][-1]-t[0]))<.02: J_[-1]=np.vstack([J_[-1],t[1:]])
        else: J_.append(t)
    for t in J_: KEEP.append({**o,'pts':np.round(t,2).tolist()})
print('cut off outside the pavement, metres:',{k:round(v,1) for k,v in off.items() if v>.5}); OUT=KEEP
# the join: over the last 100 m the lines run over to where today's game has them (3.3 ft to the left in both halves), slowly, never by a step
JOIN_M,JOIN_BY=100.,1.0
for o in OUT:
    q=np.array(o['pts'])
    if np.hypot(*(q-E1['M'][toE(13098.)]).T).min()>JOIN_M+60: continue
    k_=np.array([int(te.query(p)[1]) for p in q]); u_=np.clip((k_-(toE(13098.)-JOIN_M))/JOIN_M,0,1); q=q+E1['N'][k_]*(JOIN_BY*u_*u_*(3-2*u_))[:,None]; o['pts']=np.round(q,2).tolist()
# STOP: from here to the county line today's game stays (the county's pavement is older than the photo there); nothing of this paint may lie beyond
STOP=13098.; j_=toE(STOP); p0,t0=E1['M'][j_],E1['T'][j_]; KEEP=[]
for o in OUT:
    q=np.array(o['pts']); far_=((q-p0)@t0>0)&(np.hypot(*(q-p0).T)<400)
    if not far_.any(): KEEP.append(o); continue
    if far_.all(): LOG['left out beyond the stop'].append(o['kind']); continue
    for a_,b_,x_ in runs(list(~far_)):
        if x_ and (b_-a_>1 or len(q)==1): t_=tw if o['road']==WB else te; z_=sorted(int(t_.query(p)[1]) for p in(q[a_],q[b_-1])); KEEP.append({**o,'pts':q[a_:b_].tolist(),'from_m':z_[0],'to_m':z_[1]})
OUT=KEEP; LOG['left out beyond the stop']=[dict(collections.Counter(LOG['left out beyond the stop']))]
json.dump(OUT,open(A[2],'w')); print(len(OUT),collections.Counter(o['kind'] for o in OUT))
for k,v in LOG.items(): print(k,len(v),v)
