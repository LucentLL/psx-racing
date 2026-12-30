# streetlines.py <in.json> <out.json> <table.py> : the lines of the streets that branch off, read off the photo (armphoto.py): metres out from where the street leaves the laid piece, metres right of its middle.
# What lies before 0 is painted on the laid piece itself, the rest goes to the street as its "marks". centre 0 = the photo has no line there.
import sys,json,runpy,numpy as np,soup,safejson
d=json.load(open(sys.argv[1])); TAB=runpy.run_path(sys.argv[3])['TAB']; tri=lambda p:np.array(p['v'],float).reshape(-1,3)[np.array(p['t'])].reshape(-1,3,3)
A=np.concatenate([tri(p) for p in d['parts'] if p['m']=='asphalt']); S=soup.Top(A[soup.up(A)]); laid=0
for st,(centre,marks) in TAB.items():
    r=min((r for r in d['roads']),key=lambda r:abs(r['st']-st)); assert abs(r['st']-st)<1.5 and r.get('cont')==3,(st,r['st']); r['centre']=centre; r['edge']=0; r.pop('marks',None); out=[]
    q=np.array(r['xz'],float).reshape(-1,2); t=q[min(3,len(q)-1)]-q[0]; t/=np.hypot(*t); N=np.array([t[1],-t[0]])
    for white,twin,dash,p in marks:
        p=np.array(p,float).reshape(-1,2)
        if p[0,0]<0:
            e=min(0.,p[-1,0]); s=np.unique(np.r_[np.arange(p[0,0],e,1.),e]); l=np.interp(s,p[:,0],p[:,1]); C=q[0]+s[:,None]*t+l[:,None]*N; T=np.gradient(C,axis=0); T/=np.hypot(*T.T)[:,None]; M=np.stack([T[:,1],-T[:,0]],1); L=np.r_[0,np.cumsum(np.hypot(*np.diff(C,axis=0).T))]
            part=min((x for x in d['parts'] if x['m']==('white' if white else 'yellow') and len(x['v'])),key=lambda x:np.hypot(np.array(x['v'][0::3])-q[0,0],np.array(x['v'][2::3])-q[0,1]).min()); assert not part['w']
            for off in((-.1,.1) if twin else (0.,)):
                b=len(part['v'])//3
                for k in range(len(s)):
                    for g,u in((-.05,0.),(.05,1.)): c=C[k]+M[k]*(off+g); h=S.at(c[None])[0][0]; assert h>-1e8,('no pavement under the line',st,s[k]); part['v']+=[round(float(c[0]),4),round(float(h)+.012,4),round(float(c[1]),4)]; part['u']+=[u,round(float(L[k]),3)]
                for k in range(len(s)-1):
                    a=b+2*k; V=np.array(part['v'][3*a:3*a+12]).reshape(4,3); f=[(0,1,2),(1,3,2)]; f=[x if soup.up(V[list(x)][None])[0] else (x[0],x[2],x[1]) for x in f]; part['t']+=[a+i for x in f for i in x]
            laid+=1; p=np.vstack([[0.,np.interp(0,p[:,0],p[:,1])],p[p[:,0]>0]]) if p[-1,0]>0 else p[:0]
        if len(p): h=r['w']/2-.12; p[:,1]=np.clip(p[:,1],-h,h); out.append(dict(white=int(white),twin=int(twin),dash=int(dash),p=[round(float(x),2) for x in p.ravel()]))
    if out: r['marks']=out
    print('%d m %s: centre %d, %d lines of its own'%(r['st'],r['name'] or r['cls'],centre,len(out)))
safejson.save(d,sys.argv[2]); print(laid,'lines carried on over the laid piece')
