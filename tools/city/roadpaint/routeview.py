# routeview.py ROUTE PREFIX [PX] [HALF] : a race route laid straight along its map line, photo over the game's tiles of today, 5 stretches to a picture. TILES = the tiles
import sys,os; ID,PRE=sys.argv[1:3]; os.environ['PX']=sys.argv[3] if len(sys.argv)>3 else '3'; HW=float(sys.argv[4]) if len(sys.argv)>4 else 24.; WHICH=[int(x) for x in sys.argv[5:]]; sys.argv=['x']; sys.path[:0]=['.']
import lapview as V,json,glob,numpy as np,roadline as RL,streetnum as S; from PIL import Image,ImageDraw
c=S.city(); R='D:/Claude Code/wt/lanes1224/Assets/PSXRacing/Resources/CityTracks/'; d=json.load(open(R+ID+'.json',encoding='utf-8-sig'))['route']; ch=[(i,f>=0) for i,f in zip(d['edges'],d['dirs'])]; P={i:np.array(c.P[i],float)[:,:2] for i,_ in ch}
class F: pass
Q,s0=RL.line(P,ch); r=F(); r.L=s0[-1]; r.B=RL.Smooth(Q,40.,1.); r.g=r.B.g; PX=V.PX; g=V.tiles(); W=1500; n=int(np.ceil(r.L*PX/W)); D_='C:/Users/mcgee/PSXWork/lanes145/paint/v/'
for k in range(0,n,4):
    if WHICH and k//4 not in WHICH: continue
    rows=[]
    for j in range(k,min(n,k+4)):
        a=j*W/PX; b=min(r.L,a+W/PX); s,y,X=V.frame(r,a,b,-HW,HW); ph=Image.fromarray(V.photo(X)); gm=Image.fromarray(V.game(X,s,g)); I=Image.new('RGB',(W,ph.height*2+22),(0,0,0)); I.paste(ph,(0,20)); I.paste(gm,(0,22+ph.height)); D=ImageDraw.Draw(I)
        for x in range(int(np.ceil(a/50))*50,int(b),50): D.text(((x-a)*PX+2,2),'%d'%x,fill=(255,170,60),font=V.F); D.line([((x-a)*PX,14),((x-a)*PX,20)],fill=(255,170,60),width=2)
        for (i,_),u in zip(ch,s0):
            if a<=u<b: D.text(((u-a)*PX+2,20),'%d'%i,fill=(255,255,0),font=V.F); D.line([((u-a)*PX,20),((u-a)*PX,40)],fill=(255,255,0))
        rows.append(I)
    O=Image.new('RGB',(W,sum(i.height+4 for i in rows)),(90,0,0)); y=0
    for i in rows: O.paste(i,(0,y)); y+=i.height+4
    O.save(D_+'%s%d.jpg'%(PRE,k//4),quality=88); print(D_+'%s%d.jpg'%(PRE,k//4),O.size,flush=True)
