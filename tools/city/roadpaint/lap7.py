# lap7.py : the six roadways of the University City lap as profiles -> dict name -> Road. EXT = pieces of the neighbor street before and after the lap, so that lanes, edges and median run on into it
EXT={'Harris out':(0,3),'Harris back':(4,0),'University west':(14,0),'University east':(3,11),'Tryon north':(4,0),'Tryon south':(0,2)}
MORE={'Harris back':[6378,13942,13943,13944,13945],'University east':[]}   # behind the lap under another street name; version 4: on to the next crossing, or as far as a full taper needs
PRE={}
TODAY='D:/Claude Code/scratch_1224/batch1/ten/Assets/PSXRacing/Resources/'; TW='tmp/e8_ways.txt'   # today's street file, lane plan and car lanes of the neighbors
import sys,os; sys.argv=['x']; import streetnum as S,roadline as RL,profile as PF,json,csv,collections
PF.Road.own=json.load(open('rd10/own7.json')); PF.Road.ybars=PF.Road.own.pop('ybars',{}); PF.Road.noses=PF.Road.own.pop('noses',{}); PF.Road.off=json.load(open('rd10/off8.json'))   # single places read by eye where the lines' reader took the edge line for a lane line (readings are not in the repo)
def roads(verbose=True):
    c=S.city(); u=json.load(open('tmp/uclap.json')); I=set(u['lap'])|set(u['opp']); CH,P=RL.chains(c); rd=PF.Read(c,['rd10/ext10.txt','rd10/ext8.txt','rd10/race7.txt','rd10/pile_a.txt','rd10/pile_b.txt','rd10/ext7.txt']); LN=PF.table(['tmp/race_lines.tsv','tmp/lap_opp_lines.tsv','tmp/ext_lines.tsv','tmp/ext_lines2.tsv','tmp/ext_lines3.tsv','tmp/ext_lines4.tsv','tmp/ext_lines5.tsv']); O={}; PF.Road.sig=PF.signals('D:/Claude Code/scratch_1224/batch1/ten/Assets/PSXRacing/Resources/charlotte_city.bytes')
    PF.Road.pts=json.load(open('rd10/link8.json'))['PTS']
    PF.Road.street=((6052.,13193.),(6020.,13203.))   # Ken Hoffman Drive over the tracks
    q=json.load(open('rd10/sep4.json')); PF.Road.sep=q['sep']; PF.Road.pw=q.get('pw',()); PF.Road.extra={'Harris out':[(q['curve'],'w',0)]}   # five guide islands and two hatched strips, the curved line of the opening at (6267,13372): places read on the photo
    OC={}; CB=list(csv.DictReader(open('C:/Users/mcgee/PSXWork/batch1/from_ground/curbs_c7.tsv',encoding='utf-8'),delimiter='\t'))
    MPH={int(r['piece']):float(r['speed_mph'] or 0) for r in csv.DictReader(open('C:/Users/mcgee/PSXWork/batch1/from_ground/state_lanes.tsv',encoding='utf-8'),delimiter='\t')}
    import lapgen; CS={}
    NX={c.E[int(q['ids'][k])]['ab'[k]] for q in __import__('eyeroads').table_().values() for k in(0,-1)} if os.environ.get('ENDS','1')=='1' else set()   # nodes where a road of eyeroads.py takes over: nothing is bent toward today's street there
    for nm,lead in(('Harris out',2179),('Harris back',3167),('University west',9716),('University east',4059),('Tryon north',2269),('Tryon south',14495)):
        ch=next(h for h in CH if any(i==lead for i,_ in h)); k=[j for j,(i,f) in enumerate(ch) if i in I]; x0,x1=EXT.get(nm,(0,0)); ch=ch[k[0]-x0:k[-1]+1+x1]+[(i,True) for i in MORE.get(nm,())]; m=max(MPH.get(i,0) for i,_ in ch); TWn=lapgen.near_lanes([ch],c); O[nm]=PF.Road(c,ch,P,rd,LN,m,nm); O[nm].edge=m>=50
        if nm not in OC: OC[nm]=[(float(r['x']),float(r['z'])) for r in CB if r['what']=='curb' and r['edge'].startswith('outer') and 'with the lane' not in r['source'] and int(r['piece']) in {i for i,_ in ch}]
        MC=[(float(r['x']),float(r['z'])) for r in CB if r['what']=='curb' and r['edge'].startswith('median') and int(r['piece']) in {i for i,_ in ch}]
        O[nm].shoulder(OC[nm]); O[nm].curbs(OC[nm],MC); O[nm].fit(LN,c,300.); O[nm].shoulder(OC[nm]); MV=O[nm].width_by_curbs(OC[nm],MC); en=[c.E[ch[-e][0]]['b' if ch[-e][1]==bool(e) else 'a'] for e in(0,1)]; JO=[('goes on in a road read on the photo',) if en[e] in NX else O[nm].join(c,e,TWn,TODAY) for e in(0,1)]; O[nm].jo=dict(enumerate(JO))
        if verbose: print(O[nm].report(),flush=True)
        if verbose: print('   shoulder at the right: county curb %.2f m beyond the outer lane, used %.2f m'%(O[nm].shm or 0,O[nm].shR))
        if verbose: print('   the road moves over:',MV,' beside right-turn lanes:',{k:[round(x/.3048) for x in v] for k,v in O[nm].shk.items()}); print('   runs into the next street:',JO)
        F=O[nm].check()
        if verbose or F: print('CHECK %s: %d of %d places every 10 ft fail'%(nm,len(F),int(O[nm].L/3)),[(a,b,x,y) for (a,b,(x,y)) in PF.runs([(w,round(m)) for q,w,m in F])][:0],' '.join('%d %s %.1f'%f for f in F[::4])[:700],flush=True)
    roads.rd=rd; roads.LN=LN; roads.P=P; return O,c
# the way from Harris to University City Boulevard and back. Points read on the photo (10 to 21 px a metre): left = the line at the left of the lane, right = the one at its right
OUT_L,OUT_R,BACK_L,TURN_R=(json.load(open('rd10/link8.json'))[k] for k in('OUT_L','OUT_R','BACK_L','TURN_R'))   # the link road's white lines, points read on the photo (readings are not in the repo)
GORE_OUT,GORE_END=(6565.8,12700.6),(6580.,12643.); GORE_IN,TIP_IN=(6676.7,12478.4),(6691.4,12464.9); MED0,MED1=(6561.,12437.),(6579.,12371.)   # painted gore's tip and end (Harris exit; Harris entry) | the concrete median's ends
CITY=os.environ.get('LAPCITY') or os.environ.get('CITYF','D:/Claude Code/scratch_1224/lanes/u12/Assets/PSXRacing/Resources/charlotte_city.bytes')   # lapnodes6.py: GROUND's uc_set6 with two more nodes moved
TWIN=(2273,); SPLIT={14495:(25581,),2269:(25598,),2272:(25620,25610,25596,25614),4046:(25616,),13222:(25618,25612,25600)}; BLANK=[25582]+([25627] if os.environ.get('HO')=='1' else []); PLAIN={13204:(6,2,.6)}   # a piece that new crossings cut: the further parts in driving direction
EXIT={2285:'Harris back',148:'Harris out',9614:'Harris back',13224:'University west',13223:'Tryon south',1464:'University west'}; SHORT={3184:('Harris out',(10.,29.))}
def side(P,d):   # a line of points moved d metres to the left
    P=np.array(P,float); t=np.gradient(P,axis=0); t/=np.hypot(*t.T)[:,None]; return P+np.c_[-t[:,1],t[:,0]]*d
def stat(r,p): j=int(np.hypot(*(r.B.M-np.asarray(p,float)).T).argmin()); return float(r.g[j]+(np.asarray(p,float)-r.B.M[j])@r.B.T[j])
def meet(r,end,p,D):   # the right line of the through lane runs over to point p at its beginning | end
    g=stat(r,p); j=int(np.clip(round(g),0,len(r.g)-1)); d=float((np.asarray(p)-r.B.M[j])@r.B.N[j]-(r.r0[j]-r.nT[j]*r.w)); e=PF.ease((D-(r.g-g))/D) if not end else PF.ease((r.g-(g-D))/D); r.r0=r.r0+d*e; r.finish(); return round(d,2)
def cuts(r,c,CT):   # the pieces of a road with the stations of their ends: where the street file of the build has the node elsewhere than the map the profile was made on, its place on the road counts
    k=[]
    for (i,f),a in zip(r.ch,r.s0): k.append(i); k+=[j for j in SPLIT.get(i,()) if j<len(CT.ab)]
    s=[]; old={}; [old.__setitem__(c.E[i]['a'],a) or old.__setitem__(c.E[i]['b'],e) for (i,_),a,e in zip(r.ch,r.s0,r.s0[1:])]
    for n in [CT.ab[k[0]][0]]+[CT.ab[i][1] for i in k]: s.append(float(old[n]) if n in old and np.hypot(*(np.array(c.N[n])[:2]-CT.N[n]))<.3 else stat(r,CT.N[n]))
    assert min(np.diff(s))>.5,(r.name,list(zip(k,s))); return list(zip(k,s,s[1:]))
def final(verbose=False):   # the lap as it is built: exits end at their nodes, and the connecting road with its three roadways
    O,c=roads(verbose); W=12*PF.FT; note=[]
    import street as St; CT=St.City(CITY); cut={nm:cuts(r,c,CT) for nm,r in O.items()}   # the nodes stand where the delivered street file has them
    for i,h in list(EXIT.items())+[(i,q[0]) for i,q in SHORT.items()]:
        r=O[h]; n=CT.ab[i][0]; s=next(a for (q,a,b) in cut[h] if CT.ab[q][0]==n); z=min([x for x in r.slots if x.kind=='R' and -12<x.c1-s<60],key=lambda x:abs(x.c1-s)); note.append((h,'exit',i,'node at',round(s),'lane',str(z)))
        if i in SHORT: r.slots.remove(z)
        else: z.c0=z.c1=float(s); z.ex=i
    for r in O.values(): r.bands()
    new=lambda nm,ids,tr: O.__setitem__(nm,PF.Road(c,[(i,True) for i in ids],roads.P,roads.rd,roads.LN,40.,nm,wl=60.,trace=tr,w=W)) or O[nm]
    H=O['Harris out']; hz=next(z for z in H.slots if getattr(z,'ex',0)==148); hz.o0,hz.o1=795.,868.; H.bands(); hs=hz.c1; q=int(hs); r=new('Link out',[148,10103,3182,10102],np.r_[side(OUT_L,-W),np.array(OUT_R)]); r.edge=True; r.shR=.6; hb=next(b for b in H.band if b[0] is hz); p=H.B.M[q]+H.B.N[q]*hb[2][q-2]; note.append(('exit lane of Harris -> ramp: metres moved over 60 m',meet(r,0,p,60.)))
    s0=stat(r,H.B.M[q]+H.B.N[q]*(H.r0[q]-(hz.k+.5)*H.w)); cut['Link out']=[(148,s0,r.s0[1])]+[(i,float(a),float(b)) for i,a,b in zip((10103,3182,10102),r.s0[1:],r.s0[2:])]
    x=[z for z in r.slots if z.kind=='R'][0]; x.c0=x.c1=float(r.s0[3]); x.eo=0; x.o1=x.o0+62.; hz.dots=True; hz.eo=stat(H,GORE_OUT)-hs; r.wh=((0,stat(r,GORE_OUT),2),(stat(r,GORE_OUT),stat(r,GORE_END),0)); r.xl=.75*PF.ease((stat(r,(6556.,12440.))-r.g)/30.); m0,m1=stat(r,MED0),stat(r,MED1); r.flat=((0,m0),(m1,r.L)); RR=json.load(open('rd10/link8.json')); [setattr(r,k_,[[tuple(z) for z in RR[n_]]]) for k_,n_ in(('rgt','OUT_RGT'),('yel','OUT_YEL'))]; r.bands()
    b=new('Link back',[6288,284],side(BACK_L,-W)); b.edge=True; b.shR=.45; g0,g1=stat(b,GORE_IN),stat(b,TIP_IN); b.wh=((g0,g1,0),(g1,b.L+1,2)); b.eoff=((0,25),); P284=np.array(CT.P[284],float)[:,:2]; w284=lambda s,y:(lambda p,t:p+t*min(s,0.)+np.array([-t[1],t[0]])*y)(St.at(P284,[max(s,0.)])[0],np.array(St.tan(P284,max(s,.05)))); QB=next(q for q in json.load(open('rd10/slip.json')) if q['name']=='Link back'); b.rgt=[[tuple(map(float,b.sy(w284(*z)))) for z in QB['R']]+[tuple(z) for z in QB['OWN']]]; b.yel=[[tuple(z) for z in QB['OWN_YEL']]] if 'OWN_YEL' in QB else (); b.finish(); cut['Link back']=[(i,float(a),float(e)) for (i,_),a,e in zip(b.ch,b.s0,b.s0[1:])]; hj=min((z for z in H.slots if z.o0==z.o1 and z.o0>900),key=lambda z:z.o0); hj.tip=hj.o0-stat(H,TIP_IN); j=int(hj.o0)+2; hb=next(q for q in H.band if q[0] is hj); note.append(('ramp -> its lane on Harris',meet(b,1,H.B.M[j]+H.B.N[j]*hb[2][j],60.)))   # one lane as wide as the photo has it: its right line lies at the pavement's edge
    import slip; SL=json.load(open('rd10/slip.json')); SI=next(q for q in SL if q['name']=='Ramp in'); mk=lambda q:slip.make(O,c,cut,CT,q,roads.rd,roads.LN,roads.P,side,stat,W)
    U=O['University west']; u0=U.s0[[i for i,_ in U.ch].index(9716)]; uj=min((z for z in U.slots if z.kind=='R' and z.o0==z.o1),key=lambda z:abs(z.o0-u0)); u1=next(a for (e,a,b_) in cut['University west'] if e==9671); u2=next(b_ for (e,a,b_) in cut['University west'] if e==9671)
    uz=next(z for z in U.slots if z.side=='R' and z.k==2 and u1<z.o1<u2+5); uz.o0=uz.o1=float(u2); uz.tip=u2-next(q['tip'] for q in SL if q['piece']==3186); U.bands()   # the slip road from the link joins as a lane of its own: it is there from the node on, before it the lane is the slip road's
    j=int(r.s0[3]); rb=next(q for q in r.band if q[0] is x); k=int(uj.o0)+2; ub=next(q for q in U.band if q[0] is uj); q=next(q for q in SL if q['name']=='Link right'); q['ends']=tuple((R_.xy(b_[2])[a],R_.xy(b_[1])[a]) for R_,b_,a in((r,rb,j-2),(U,ub,k))); t=mk(q); sp=lambda s,y:float(t.sy(St.at(np.array(CT.P[3187],float)[:,:2],[s])[0])[0])
    t.shR=.45; t.wh=((sp(14.6,0),sp(40.4,0),0),(sp(40.4,0),t.L+1,2)); t.noy=True; t.blank=((0,sp(14.6,0)),); t.eoff=((0,1.2),(sp(14.3,0),t.L+1));  t.xr=(.45-getattr(uj,'sh',(.45,.45))[0])*PF.ease((t.g-(t.L-25))/23.); t.finish()
    q=json.load(open('rd10/sep4.json')); B=O['Harris back']; m=new('Ramp in',[9670],q['ramp_r']); m.edge=True; m.shR=.6; hp=lambda s,y:B.xy(np.full(len(B.g),float(y)))[int(round(s))]; g0,g1=stat(m,q['ramp_g'][0]),stat(m,hp(*SI['tip'])); m.wh=((g0,g1,0),(g1,m.L+1,2)); bj=min((z for z in B.slots if z.o0==z.o1 and z.kind=='T' and z.o0>300),key=lambda z:z.o0); bj.tip=bj.o0-SI['tip'][0]; B.bands(); j=int(bj.o0)+2; bb=next(q_ for q_ in B.band if q_[0] is bj); m.xr=-(max(B.shR,.45)-m.shR)*PF.ease((m.g-(m.L-60))/58.)
    meet(m,1,B.B.M[j]+B.B.N[j]*bb[2][j],90.); hs_=lambda z: float(m.sy(hp(*z))[0])>388; m.eoff=((0,2.5),); m.blank=((0,10),); m.rgt=[[tuple(z) for z in SI['OWN_R']]+[tuple(map(float,m.sy(hp(*z)))) for z in SI['R'] if hs_(z)]+[(float(m.L)+.5,float(m.sy(B.xy(bb[2])[j])[1]))]]; m.yel=[[tuple(z) for z in SI['OWN_L']]+[tuple(map(float,m.sy(hp(*z)))) for z in SI['L'] if hs_(z)]+[(float(m.L)+.5,float(m.sy(B.xy(bb[1])[j])[1]))]]; m.finish(); cut['Ramp in']=[(9670,0.,float(m.s0[1]))]
    for q in SL:
        if q.get('way') and q['host'] in O: mk(q)
        if q.get('mid'): slip.twin(O,c,cut,CT,q,roads.rd,roads.LN,roads.P,O[q['host']].w)
    import new6; CT.L=[float(St.cum(np.array(p)[:,:2])[-1]) if len(p)>1 else 0. for p in CT.P]; final.new=new6.streets(CT)
    for t in final.new.values(): O[t.A.name]=t.A; O[t.B.name]=t.B; cut[t.A.name]=[(i,float(a),float(b_)) for (i,_),a,b_ in zip(t.A.ch,t.A.s0,t.A.s0[1:])]; cut[t.B.name]=[(i,float(a),float(b_)) for (i,_),a,b_ in zip(t.B.ch,t.B.s0,t.B.s0[1:])]
    for nm_,(r_,i) in new6.ways(CT).items(): O[nm_]=r_; cut[nm_]=[(i,0.,float(r_.L))]
    if os.environ.get('ENDS','1')=='1': import eyeroads; E_,c_=eyeroads.build(c,roads.P,roads.rd,lambda r: cuts(r,c,CT)); O.update(E_); cut.update(c_); [mk(q) for q in SL if q.get('way') and q['host'] in E_]   # the redone area runs on to the next crossing, both directions
    for nm_,r_ in O.items():   # the arrows read on the photo: own['arrows'] = [[station, code[, lane]], ..] take the place of the computed ones
        if 'arrows' in PF.Road.own.get(nm_,{}): r_.photo_arrows=[(float(a),int(b_),*map(int,k)) for a,b_,*k in PF.Road.own[nm_]['arrows']]
    for a_,b_,za,zb in JOIN:   # two roads that follow each other: what is left between them (up to 3 ft, each fitted to the photo by itself) goes over in one ease, on the stretch where nothing is painted if there is one
        if a_ not in O or b_ not in O: continue
        A,B=O[a_],O[b_]; e=len(A.g)-3; p=A.xy(A.r0)[e]; j=int(np.clip(round(B.sy(p)[0]),2,len(B.g)-1)); d=float((p-B.xy(B.r0)[j])@B.B.N[j]); d-=round(d/W)*W; da=d*za/(za+zb) if za else 0.; note.append((a_,b_,'joint %.1f ft goes over in %d m'%(d/PF.FT,za+zb)))
        if za: A.B.M=A.B.M-A.B.N*(da*PF.ease((A.g-(e-za))/za))[:,None]
        B.B.M=B.B.M+B.B.N*((d-da)*(1-PF.ease((B.g-j)/zb)))[:,None]
    final.note=note; return O,c,cut
JOIN=[('Harris out','Harris south end',0,45.),('Harris back','Harris to Clay',22.,14.),('Harris from Clay','Harris out',0,50.),('University from Ikea','University east',0,40.),('University east','University beyond',0,30.)]+([('Harris south end','Harris at the drive, out',0,40.)] if os.environ.get('HO')=='1' else [])
PAIR=[('Harris out','Harris back'),('University west','University east'),('Tryon north','Tryon south'),('Link out','Link back')]
import numpy as np
if __name__=='__main__': roads()
