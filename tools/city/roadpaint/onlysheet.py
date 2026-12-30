# onlysheet.py OUT.png : every ONLY the readers named, cut from the best photo on file, turned so that the word reads upright (driver up), 24 px a meter; sorted by photo sharpness
import sys,re,glob,os; AV=sys.argv; sys.argv=['x']; import streetnum as S,mos,numpy as np; from street import at,tan
from PIL import Image,ImageDraw; from scipy.ndimage import map_coordinates; sys.argv=AV
c=S.city(); IX=[(f,px,pz,m,p/m) for f,px,pz,m,p in mos.J.IX if os.path.exists(f)]; Q={}
for f in glob.glob('C:/Users/mcgee/PSXWork/lanepile/[AB]??/answers.txt'):
    for l in open(f,encoding='utf-8-sig'):
        q=l.split('|')
        if len(q)<7 or 'ONLY' not in q[6] or q[3].startswith('cross'): continue
        for m in re.finditer(r'(?:ONLY(?:, ONLY)? at )(\d+)(?: and (\d+))?',q[6]):
            for s in m.groups():
                if s: Q[int(q[0]),int(s)]=(q[3],q[4],q[6])
def best(i,s):
    x,z=at(c.P[i],np.array([float(s)]))[0]; u,v=mos.city_to_photo(x,z); b=[r[4] for r in IX if abs(r[1]-u)<r[3]/2-8 and abs(r[2]-v)<r[3]/2-8]; return max(b) if b else 0
if __name__=='__main__':
    L=sorted(((best(i,s),i,s) for (i,s) in Q),reverse=True); print(len(L),'places; sharpness',[round(z[0],1) for z in L[::12]])
    K=24; T=[]
    for r,i,s in L[:28]:
        o=at(c.P[i],np.array([float(s)]))[0]; t=tan(c.P[i],min(max(float(s),1),c.L[i]-1)); W,H=16.,9.; ph=np.array(mos.pmos(o[0],o[1],26,26*K)[0]).astype('f4'); y,x=np.mgrid[0:int(H*K),0:int(W*K)]; a=(x+.5)/K-W/2; b=H/2-(y+.5)/K
        X=a*t[1]+b*t[0]; Z=-a*t[0]+b*t[1]; im=np.stack([map_coordinates(ph[...,j],[(13-Z)*K,(X+13)*K],order=1) for j in range(3)],-1); I=Image.fromarray(np.clip(im,0,255).astype('u1')); ImageDraw.Draw(I).text((3,3),'%d @%d  %.0f px/m'%(i,s,r),fill=(255,255,0)); T.append(I)
    w,h=T[0].size; O=Image.new('RGB',(w*4+12,(h+4)*7)); [O.paste(z,((w+4)*(n%4),(h+4)*(n//4))) for n,z in enumerate(T)]; O.save(AV[1]); print(O.size)
