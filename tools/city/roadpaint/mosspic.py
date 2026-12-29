# mosspic.py : photo | finished tile with the junctionFurniture mesh (crosswalk and stop bars laid on top, poles)
import sys,os; os.environ['KITP']='D:/Claude Code/scratch_1224/batch1/root40'; os.environ['PAINT_ZONES']=os.environ['KITP']+'/traces'; os.environ['H']='34'
import numpy as np; from PIL import Image,ImageDraw
F,P,A,O=sys.argv[1:5]
sys.argv=['furn.py',F,P,'45']; exec(open('furn.py').read().split("if __name__=='__main__':")[0])
h=34; I=Image.open(A).convert('RGB').crop((0,0,350,350)).resize((1050,1050),Image.LANCZOS); D=ImageDraw.Draw(I); s=1050/(2*h); n=0
for k,ix in enumerate(T):
    t=v[ix]; e=np.cross(t[:,1]-t[:,0],t[:,2]-t[:,0]); L=np.linalg.norm(e,axis=1)+1e-9; mid=t.mean(1); w=(abs(mid[:,0]-px)<h)&(abs(mid[:,2]-pz)<h)
    for i in np.where(w)[0]:
        q=[((p[0]-px+h)*s,(pz+h-p[2])*s) for p in t[i]]; c=col[ix[i,0]][:3].astype(int); up=e[i,1]/L[i]>.9
        if up and mid[i,1]<96 and abs(c-128).max()<4: D.polygon(q,fill=(255,255,255)); n+=1
        elif abs(e[i,1]/L[i])<.9 or not up: D.line(q+q[:1],fill=(255,120,40))
I.save(O); print(n,'paint faces drawn')
