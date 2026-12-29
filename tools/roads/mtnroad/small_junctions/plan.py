# plan.py <wide.json> <out.jpg> [ppm] : photo | built, north up, same scale (a junction bends: the straightened strip deceives there)
import sys; AR=sys.argv[:]; sys.path.insert(0,__import__('os').environ.get('PSX_MTN_WORK','').rstrip('/')+'/jn'); import importlib,os; importlib.import_module(os.environ['MTN_TRACE']); from yframe import *
J=json.load(open(AR[1])); P=float(AR[3]) if len(AR)>3 else 6.; q=np.concatenate([np.array(z['p']) for z in J['pave']]).reshape(-1,2); x0,z0=q.min(0)-14; x1,z1=q.max(0)+14
if len(AR)>7: x0,x1,z0,z1=(float(a) for a in AR[4:8])
xs=np.arange(x0,x1,1/P); zs=np.arange(z1,z0,-1/P); X,Z=np.meshgrid(xs,zs); ph=Image.fromarray(ST.sample(st,X+SHF[0],Z+SHF[1],12)); C={'floor':(104,92,62),'verge':(98,140,66),'median':(120,160,80),'asphalt':(96,98,104),'gravel':(186,170,136),'concrete':(176,172,164),'gutter':(150,150,150),'walk':(205,203,196),'curb':(235,235,230),'yellow':(250,200,40),'white':(255,255,255)}
o=Image.new('RGB',ph.size,(60,52,40)); d=ImageDraw.Draw(o); W2=lambda a: [((x-x0)*P,(z1-z)*P) for x,z in a]; pd=ImageDraw.Draw(ph)
for m in ('floor','verge','median','asphalt','gravel','gutter','walk','concrete','curb'):
    for p in J['parts']:
        if p['m']==m: v=np.array(p['v']).reshape(-1,3)[:,[0,2]]; [d.polygon(W2(v[t]),fill=C[m]) for t in np.array(p['t']).reshape(-1,3)]
for r in J['roads']: a=np.array(r['xz']).reshape(-1,2); d.line(W2(a),fill=(120,120,128),width=int(r['w']*P)); d.line(W2(a),fill=(255,90,90),width=1)
for m in ('asphalt','gutter','white','yellow'):
    for p in J['parts']:
        if p['m']==m: v=np.array(p['v']).reshape(-1,3)[:,[0,2]]; [d.polygon(W2(v[t]),fill=C[m]) for t in np.array(p['t']).reshape(-1,3)]
for t in range(int(J['from']),int(J['to'])+1,20): a=W2(Yf([t+OFF,t+OFF],np.array([-1.,1.]))); pd.line(a,fill=(255,0,0)); pd.text(a[1],str(t),fill=(255,255,0)); d.line(a,fill=(255,0,0))
w=Image.new('RGB',(ph.width*2+6,ph.height),(255,0,255)); w.paste(ph,(0,0)); w.paste(o,(ph.width+6,0)); w.save(AR[2],quality=88); print(w.size,x0,x1,z0,z1)
