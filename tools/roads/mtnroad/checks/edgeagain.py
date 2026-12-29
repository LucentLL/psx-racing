# edgeagain.py <trace> : the race road's edges measured again with the search counted from the YELLOW line, not from the lap (12-29: at Mount Mitchell the road swings 1 m to either side of the lap, and an edge nearer than 2.5 m to the lap was not seen)
import sys,re,os; f=sys.argv[1]; src=open('jn/%s.py'%f,encoding='utf-8').read(); exec(re.search(r"^import os;.*$",src,re.M)[0]); sys.path.insert(0,'jn'); import io,contextlib
from jlib import *; from yframe import ST,SHF
for a in re.findall(r"auto(?:_lap)?\(([^)]*)\)",src):
    m0,m1=[float(eval(x.split('=')[-1])) for x in a.split(',')[:2]]
    with contextlib.redirect_stdout(io.StringIO()): old=eval(('auto_lap(%s)' if 'auto_lap(' in src else 'auto(%s)')%a)
    q=np.arange(m0,m1+.1,6.); E=[]
    for m in q:
        s=np.arange(m-3,m+3,.1); v=np.arange(-9,9.01,.08); P,r=ST.frame(st,s); I=ST.sample(st,P[:,None,0]+r[:,None,0]*v+SHF[0],P[:,None,1]+r[:,None,1]*v+SHF[1],12).astype(float); d=np.median(I[...,0],0)-np.median(I[...,2],0); lum=np.median(I.mean(-1),0); sat=gaussian_filter1d(d,2); mid=np.abs(v)<2.; g=np.median(sat[mid]); side=np.maximum(np.interp(v-.55,v,sat),np.interp(v+.55,v,sat)); pk=np.where(mid&(np.abs(v)<1.9),gaussian_filter1d(d,1)-side,-99.); y=v[pk.argmax()] if pk.max()>4 else np.nan; c=0. if np.isnan(y) else y; e=[]
        for sg in(-1,1): k=np.where((sg*(v-c)>1.9)&(np.abs(sat-g)>12))[0]; k=k if sg>0 else k[::-1]; e.append(v[k[0]] if len(k) else np.nan)
        E.append((y,*e))
    E=np.array(E); nx=lambda j,lo,hi:(np.isfinite(E[:,0])&(np.abs(E[:,j]-E[:,0])>lo)&(np.abs(E[:,j]-E[:,0])<hi))
    for nm,j,o in(('left',1,old[0]),('right',2,old[1]),('yellow',0,old[2])):
        ok=nx(j,2.3,4.3) if j else np.isfinite(E[:,0]); D=E[:,j]-np.interp(q,*np.array(o).T); D=np.where(ok,D,np.nan); D=np.array([np.nanmedian(D[max(0,i-1):i+2]) if np.isfinite(D[max(0,i-1):i+2]).sum()>1 else np.nan for i in range(len(D))]); b=np.abs(np.nan_to_num(D))>(.61 if j else .4)
        if b.any(): print('%-8s %-6s off by more than %s at %d of %d places seen: %s'%(f,nm,'2 ft' if j else '16 in',b.sum(),np.isfinite(D).sum(),[(int(m),round(float(x),1)) for m,x in zip(q[b],D[b])][:9]))
