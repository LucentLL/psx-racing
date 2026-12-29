# plan.py <wide.json> <out prefix> [t0 t1 n ppm] : photo | built from above, same scale, in the street's own frame
import sys; AR=sys.argv[:]; sys.path.insert(0,__import__('os').path.dirname(__file__)); from yframe import *
J=json.load(open(AR[1])); T0,T1,N,PPM=(float(x) for x in (AR[3:7] if len(AR)>6 else (6200,7750,10,6))); N=int(N); V0,V1=-24.,24.
C={'floor':(104,92,62),'verge':(98,140,66),'median':(98,140,66),'asphalt':(96,98,104),'gravel':(186,170,136),'gutter':(150,150,150),'walk':(205,203,196),'concrete':(205,203,196),'curb':(235,235,230),'curbface':(235,235,230),'ramp':(150,150,150),'yellow':(250,200,40),'white':(255,255,255)}
TR=[]
for m in C:
    for p in J['parts']:
        if p['m']==m and p['t']: v=np.array(p['v']).reshape(-1,3); t,u=toY(v[:,[0,2]]); q=np.array(p['t']).reshape(-1,3); TR.append((m,np.stack([t,u],1)[q]))
SR=[(r,toY(np.array(r['xz']).reshape(-1,2))) for r in J['roads']]
L=(T1-T0)/N; ims=[]
for k in range(N):
    a,b=T0+k*L,T0+(k+1)*L; ph=grid(ystrip(a,b,V0,V1,PPM),a,b,V0,V1,PPM,du=10,dv=10); S_=2; o=Image.new('RGB',(ph.width*S_,ph.height*S_),(70,60,45)); d=ImageDraw.Draw(o); pp=PPM*S_; X=lambda t,v:((v-V0)*pp,(b-t)*pp)
    for r,(t,v) in SR:
        if t.min()<b+20 and t.max()>a-20: d.line([X(x,y) for x,y in zip(t,v)],fill=(120,118,120),width=int(r['w']*pp))
    for m,q in TR:
        s=(q[:,:,0].min(1)<b)&(q[:,:,0].max(1)>a)&(q[:,:,1].min(1)<V1)&(q[:,:,1].max(1)>V0)
        for w in q[s]: d.polygon([X(*c) for c in w],fill=C[m])
    ims+=[ph,o.resize(ph.size,Image.LANCZOS)]
h=N//2 if N>5 else N
for j,s in enumerate(range(0,N,h)):
    g=ims[2*s:2*(s+h)]; o=Image.new('RGB',(sum(i.width+4 for i in g),max(i.height for i in g)),(255,0,255)); x=0
    for i in g: o.paste(i,(x,0)); x+=i.width+4
    o.save(f'{AR[2]}{j}.jpg',quality=88); print(o.size)
