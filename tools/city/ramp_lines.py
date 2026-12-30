# ramp_lines.py RAMPWIDTH.bytes CITY.bytes OUT.tsv (PSX_PHOTO_TOOLS = folder(s) with ph.py, the crop out of the state's overhead photos on disk, and photo_to_city.py) : where a photo of a ramp is on disk: the two painted edge lines between the surveyed pavement edges (bright narrow stripe, averaged over 5 m along the ramp, median of the windows)
import sys,struct,os,numpy as np; B,C,OUT=sys.argv[1:4]; sys.path[:0]=[os.path.dirname(os.path.abspath(__file__))]+os.environ.get('PSX_PHOTO_TOOLS','').split(';'); import ph,county_pavement as cp; from photo_to_city import city_to_photo; from scipy.ndimage import map_coordinates,median_filter
E=cp.read_map(C)[2]; b=open(B,'rb').read(); n=struct.unpack_from('<Iii',b,0)[2]; at=12; R={}
for _ in range(n): e,w,k=struct.unpack_from('<iBH',b,at); at+=7; R.setdefault(e,{}).setdefault(w,[]).append(np.frombuffer(b,'<f4',2*k,at).reshape(-1,2)); at+=8*k
PH=[q for q in ph.IDX if os.path.exists(q[3])]; Pc=np.array([[q[0],q[1],q[2]] for q in PH]); rows=[]
for e,r in sorted(R.items()):
    p=np.asarray(E[e]['pts'],float); d=np.r_[0,np.cumsum(np.hypot(*np.diff(p,axis=0).T))]; pl,pr=[],[]; W=[]
    for l,rr in zip(r[0],r[1]):
        for t0 in np.arange(l[0,0]+5,l[-1,0]-10,8.):
            S=np.arange(t0,t0+6,.12); X=np.c_[np.interp(S,d,p[:,0]),np.interp(S,d,p[:,1])]; c=X.mean(0)
            if not ((np.abs(Pc[:,0]-c[0])<Pc[:,2]/2-14)&(np.abs(Pc[:,1]-c[1])<Pc[:,2]/2-14)).any(): continue
            t=np.c_[np.interp(S+.5,d,p[:,0])-np.interp(S-.5,d,p[:,0]),np.interp(S+.5,d,p[:,1])-np.interp(S-.5,d,p[:,1])]; t/=np.hypot(*t.T)[:,None]; nl=np.c_[-t[:,1],t[:,0]]; a=np.interp(S,l[:,0],l[:,1]); bb=np.interp(S,rr[:,0],rr[:,1]); H=13.; Z=int(2*H/.08); im,_=ph.crop(*city_to_photo(*c),H,Z); im=np.asarray(im.convert('L')).astype(float)
            if (im==0).mean()>.02: continue
            U=np.arange(-1.,7.,.08)      # inward from the edge
            def prof(side):
                o=a[:,None]-U[None] if side==0 else -bb[:,None]+U[None]; G=X[:,None]+nl[:,None]*o[...,None]; v=map_coordinates(im,[(c[1]+H-G[...,1])*Z/2/H,(G[...,0]-c[0]+H)*Z/2/H],order=1,mode='nearest'); q=np.median(v,0); return q-median_filter(q,17)
            pl.append(prof(0)); pr.append(prof(1)); W.append((a+bb).mean())
    if len(W)<4: continue
    U=np.arange(-1.,7.,.08); f=lambda P,w:(lambda m:(U[m.argmax()],m.max()))(np.where((U>.1)&(U<w*.62),np.median(np.array(P),0),-9)); w=float(np.median(W)); (ul,hl),(ur,hr)=f(pl,w),f(pr,w); rows.append((e,E[e]['lanes'],len(W),w*3.28084,ul*3.28084,ur*3.28084,(w-ul-ur)*3.28084,hl,hr,E[e]['length'] if 'length' in E[e] else d[-1]))
rows.sort(key=lambda r:(r[1],r[3])); open(OUT,'w').write('ramp\tlanes\twindows\tpavement_ft\tleft_shoulder_ft\tright_shoulder_ft\tpainted_ft\tbright_left\tbright_right\tlength\n'+''.join('%d\t%d\t%d\t%.1f\t%.1f\t%.1f\t%.1f\t%.1f\t%.1f\t%.0f\n'%r for r in rows))
g=[r for r in rows if r[7]>6 and r[8]>6 and r[6]>9]; print(len(rows),'ramps with photo,',len(g),'with both lines clear')
for k in (1,2):
    q=np.array([r[3:7] for r in g if r[1]==k])
    if len(q): print(k,'lanes:',len(q),'median pavement %.1f, left shoulder %.1f, right %.1f, painted %.1f'%tuple(np.median(q,0)),'quartiles left',np.percentile(q[:,1],[10,25,75,90]).round(1),'right',np.percentile(q[:,2],[10,25,75,90]).round(1),'painted',np.percentile(q[:,3],[10,25,75,90]).round(1))
for r in g: print('%d %d n%d pave %.1f L %.1f R %.1f painted %.1f (%.0f %.0f)'%r[:9])
