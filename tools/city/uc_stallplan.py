# uc/stallplan.py OUT.bytes s0 s1 [ROWS.json ..] : CityPlan/charlotte_stallplan.bytes ("STAL" v1): no made-up parking rows within 110 m of the traced road and its signals' legs; ROWS = rows read off the photo [{"foot":[x,z],"step":[x,z],"line":[x,z],"n":lines}, ..]
import os,sys,json,struct,numpy as np; os.environ['OWEND']='4300'; sys.path[:0]=['uc','.']; import ow,legs as LG
s0,s1=map(float,sys.argv[2:4]); Z=set(); add=lambda P:[Z.add((round(x/28)*28,round(z/28)*28)) for x,z in P]
for y in range(-110,130,14): add(ow.xy([(s,y) for s in np.arange(s0,s1+.1,14.)]))
if s0>799 and os.path.exists(ow.WD+'legs.json'):
    for l in json.load(open(ow.WD+'legs.json')):
        P=np.array(l['P']); t=np.arange(0,l['row'],14.); M,N=LG.frame(P,t); [add(M+N*y) for y in range(-91,92,14)]
R=[]; ZP=np.array(sorted(Z)); left=0; dark=0
def take(foot,line,step,n):
    foot,line,step=[np.array(v,float) for v in(foot,line,step)]
    if np.hypot(*step)<.1: step=np.array([line[1],-line[0]])/np.hypot(*line)   # (one line alone)
    if step[0]*line[1]-step[1]*line[0]<0: foot=foot+step*(n-1); step=-step   # (the game wants the lines to the left of the way along the row)
    R.append(dict(foot=[float(v) for v in foot],step=[float(v) for v in step],line=[float(v) for v in line],n=int(n)))
for f in sys.argv[4:]:
    J=json.load(open(f)); J=J if isinstance(J,list) else J.get('rows',[])
    for r in J:   # (MEDIANS' parking_rows.json: foot, step, line, n; line_last = the last line's own vector, blended; spine = painted middle line of a double row)
        ft,sp,ln=[np.array(r[k],float) for k in('foot','step','line')]; mid=ft+sp*(r['n']-1)/2+ln/2
        if np.hypot(*(ZP-mid).T).min()>21: left+=1; continue   # (beside a street that is not traced yet: stays on file)
        sk=set(r.get('skip') or ()); u=ln/np.hypot(*ln); lg=float(np.hypot(*ln))
        for i in r.get('striped') or (): take(ft+sp*i+u*.25,sp+u*.8,u*1.05,max(1,int((lg-1.2)/1.05)+1))   # (the striped strip beside a wheelchair stall)
        if r.get('dark'): dark+=1
        if sk: [take(ft+sp*i,ln,sp,1) for i in range(r['n']) if i not in sk]
        elif r.get('line_last'): la=np.array(r['line_last'],float); [take(ft+sp*i,ln+(la-ln)*i/max(1,r['n']-1),sp,1) for i in range(r['n'])]
        else: take(ft,ln,sp,r['n'])
        if r.get('spine'): q=np.array(r['spine'],float); take(q[0],q[1]-q[0],(0,0),1)
if dark: print(dark,'rows are dark on light concrete, drawn in the lots\' white')
if left: print(left,'rows beside a street not traced yet, left out')
if os.environ.get('STALBASE'):   # the zones and rows of the roads traced before stay
    o=open(os.environ['STALBASE'],'rb').read(); _,n=struct.unpack_from('<ii',o,4); p=12
    for i in range(n): x,z,_r=struct.unpack_from('<3f',o,p); Z.add((x,z)); p+=12
    n,=struct.unpack_from('<i',o,p); p+=4
    for i in range(n): v=struct.unpack_from('<6fB',o,p); p+=25; R.append(dict(foot=v[:2],step=v[2:4],line=v[4:6],n=v[6]))
b=b'STAL'+struct.pack('<ii',1,len(Z))+b''.join(struct.pack('<3f',x,z,20.) for x,z in sorted(Z))+struct.pack('<i',len(R))+b''.join(struct.pack('<6fB',*r['foot'],*r['step'],*r['line'],int(r['n'])) for r in R); open(sys.argv[1],'wb').write(b); print(len(Z),'zones',len(R),'rows',len(b),'bytes')
