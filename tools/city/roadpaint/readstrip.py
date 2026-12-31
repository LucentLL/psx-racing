# readstrip.py CITY OUT CHAINFIRST FROM TO [PXM 3] [LOW -14] [HIGH 34] : the photo of a street along its own axis, rows of 1600/PXM m with a scale every 10 m; colored bars: green = lanes read on the photo, red = from the map only (upper bar the other half, lower bar this half)
import sys,os; A=sys.argv[1:]; sys.path[:0]=['.']; sys.argv=['x']
import lapview as V,street as St,numpy as np,roadline as RL; from PIL import Image,ImageDraw,ImageFont
c=St.City(A[0]); PX=float(A[5]) if len(A)>5 else 3.; LO=float(A[6]) if len(A)>6 else -14.; HI=float(A[7]) if len(A)>7 else 34.; V.PX=PX; ROW=1600./PX; CH,P=RL.chains(c); h=next(h for h in CH if h[0][0]==int(A[2])); Q,s0=RL.line(P,h); K=RL.cum(Q); g=float(A[3]); g2=min(float(A[4]),K[-1]); F=ImageFont.truetype('arialbd.ttf',12); rows=[]
R={}
for x in open('rd10/city_all.txt'):
    q=x.split('|'); R.setdefault(int(q[0]),[]).append((float(q[1]),float(q[2]),q[4]))
nm=c.E[int(A[2])]['name']; PT=[]   # the pieces of the street: points with their mark
for e in c.E:
    if e['name']!=nm or not isinstance(P[e['i']],(list,np.ndarray)) or len(P[e['i']])<2: continue
    X=np.array(P[e['i']],float)[:,:2]; k=RL.cum(X); u=np.arange(1,k[-1],4.); z=RL.at(X,k,u); own=any(i==e['i'] for i,_ in h)
    for t,p in zip(u,z): PT.append((p[0],p[1],own,next((m for a,b,m in R.get(e['i'],()) if a<=t<=b),'-')))
XY=np.array([q[:2] for q in PT]); OWN=np.array([q[2] for q in PT])
while g<g2-5:
    n=int(ROW*PX); st=np.clip(g+(np.arange(n)+.5)/PX,0,K[-1]); M=RL.at(Q,K,st); T=RL.at(Q,K,np.clip(st+15,0,K[-1]))-RL.at(Q,K,np.clip(st-15,0,K[-1])); T/=np.hypot(*T.T)[:,None]+1e-9; N=np.c_[-T[:,1],T[:,0]]; m=int((HI-LO)*PX); y=HI-(np.arange(m)+.5)/PX; X=M[None]+N[None]*y[:,None,None]; o=Image.new('RGB',(n,m+22),(0,0,0)); o.paste(Image.fromarray(V.photo(X)),(0,17)); d=ImageDraw.Draw(o)
    for j in range(0,n,12):
        for own,yy in((False,14),(True,m+18)):
            D=np.hypot(*(XY-M[j]).T)+1e6*(OWN!=own); b=int(D.argmin())
            if D[b]<45: d.rectangle((j,yy,j+11,yy+2),fill={'S':(0,200,0),'M':(255,40,40)}.get(PT[b][3],(120,120,120)))
    for t in range(int(g//10+1)*10,int(g+ROW),10):
        x=(t-g)*PX; L=7 if t%50==0 else 3; d.line((x,17,x,17+L),fill=(255,255,0)); d.line((x,m+16,x,m+16-L),fill=(255,255,0))
        if t%50==0: d.text((x+2,1),'%d'%t,fill=(255,255,0),font=F)
    rows.append(o); g+=ROW
O=Image.new('RGB',(1600,sum(r.height+3 for r in rows))); y=0
for r in rows: O.paste(r,(0,y)); y+=r.height+3
O.save(A[1],quality=90); print(O.size)
