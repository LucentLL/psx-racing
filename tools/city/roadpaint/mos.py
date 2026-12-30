# mos.py : overhead photo of any window (x, z = middle, M metres wide, H pixels), put together from all the photos on file; also gives the share that is covered
import io,contextlib,sys,os
_a=sys.argv; sys.argv=['x']
with contextlib.redirect_stdout(io.StringIO()): import j_strips as J
sys.argv=_a
from PIL import Image
XN='C:/Users/mcgee/PSXWork/lanes145/photos/NEW.tsv'
if os.path.exists(XN):
    for l in open(XN): f,x,z,m,p=l.split('\t'); f='C:/Users/mcgee/PSXWork/lanes145/photos/'+f; J.IX.append((f,float(x),float(z),float(m),float(p))) if os.path.exists(f) else 0
XP='C:/Users/mcgee/PSXWork/lanes145/paint/ph/'      # fine photos of the paint zones, 24 px a meter
if os.path.exists(XP+'NEW.tsv'):
    for l in open(XP+'NEW.tsv'): f,x,z,m,p=l.split('\t'); J.IX.append((XP+f,float(x),float(z),float(m),float(p))) if os.path.exists(XP+f) else 0
XM='C:/Users/mcgee/PSXWork/batch1/from_medians/photos_ten4_ten5.tsv'      # MEDIANS' photos of the fourth and fifth ten, 12 px a meter, full paths
if os.path.exists(XM):
    for l in open(XM): f,x,z,m,p=l.split('\t'); J.IX.append((f,float(x),float(z),float(m),float(p))) if os.path.exists(f) else 0
sys.path.insert(0,'C:/Users/mcgee/PSXWork/ground')
from photo_to_city import city_to_photo      # (12-26 11:30, the coordinator) x, z are CITY positions: the photo lies 2.3 ft west and 4.1 ft north of the survey
PH=(0,0)   # set by paintzones.frame
def pmos(x,z,M,H):
    x,z=city_to_photo(x-PH[0],z-PH[1])
    S=Image.new('RGB',(H,H),(60,0,0)); done=Image.new('L',(H,H),0)
    q=sorted(((max(abs(px-x),abs(pz-z)),f,px,pz,m,p) for f,px,pz,m,p in J.IX if abs(px-x)<(M+m)/2 and abs(pz-z)<(M+m)/2 and os.path.exists(f)),key=lambda t:(t[5]/t[4]<20,t[0]))
    for r,f,px,pz,m,p in q[:14]:
        a=p/m; k=H/M
        # the part of the window this photo holds
        u0,u1=max(0,(px-m/2-(x-M/2))*k),min(H,(px+m/2-(x-M/2))*k); v0,v1=max(0,((z+M/2)-(pz+m/2))*k),min(H,((z+M/2)-(pz-m/2))*k); b=tuple(int(round(t)) for t in (u0,v0,u1,v1))
        if b[2]-b[0]<2 or b[3]-b[1]<2: continue
        g=lambda u,v:(((x-M/2+u/k)-px+m/2)*a,p-((z+M/2-v/k)-pz+m/2)*a); c0,c1=g(b[0],b[1]),g(b[2],b[3])
        im=Image.open(f).convert('RGB').transform((b[2]-b[0],b[3]-b[1]),Image.EXTENT,(*c0,*c1),Image.BICUBIC); mask=Image.eval(done.crop(b),lambda t:255-t); S.paste(im,b[:2],mask); done.paste(255,b)
        if r<=(m-M)/2: break
    return S,sum(1 for t in done.resize((40,40)).getdata() if t>127)/1600
