# built.py <dump.txt> <out prefix> : the built stage from straight above, the uppermost face at every pixel (no card needed), and the photo of the same strip beside it, in the road's own frame
import sys; from yframe import *
import soup
G=soup.read(sys.argv[1]); PPM=14; V0,V1=-20.,18.; TA_,TB_=float(YT[0]),float(YT[-1]); W_=int((V1-V0)*PPM); H_=int((TB_-TA_)*PPM); TREE=cKDTree(YL[::4])
Z=np.full((H_,W_),-1e9,np.float32); C=np.zeros((H_,W_,3),np.uint8); C[:]=(255,0,255); seen={}
def colour(n,m):
    for k,c in (('Paint',(236,234,226)),('SideAsphalt',(118,117,113)),('Sand',(214,200,170)),('Gravel',(178,172,160)),('Rail',(196,198,200)),('Post',(40,42,46)),('Bank',(120,104,92)),('Rock',(120,104,92)),('RoadEdge',(139,128,78)),('Lawn',(110,128,70)),('Ground',(138,100,66)),('Floor',(138,100,66)),('Road',(112,111,108)),('Kerb',(150,146,136))):
        if k in m: return c
    return (200,60,200)
sun=np.array([-.45,.75,.48]); sun/=np.linalg.norm(sun)
for (n,m),t in G.items():
    a=t.reshape(-1,3); d,_=TREE.query(a[:,[0,2]]); near=(d<24).reshape(-1,3).all(1)
    if not near.any(): continue
    t=t[near]; a=t.reshape(-1,3); tt,vv=toY(a[:,[0,2]]); q=np.column_stack([(TB_-tt)*PPM,(vv-V0)*PPM]).reshape(-1,3,2); nn=np.cross(t[:,1]-t[:,0],t[:,2]-t[:,0]); nn/=np.linalg.norm(nn,axis=1)[:,None]+1e-12; col=np.array(colour(n,m),float); k_=(n.rstrip('0123456789_-'),m); seen[k_]=seen.get(k_,0)+len(t); vm=vv.reshape(-1,3).mean(1)
    for k in range(len(t)):
        if nn[k,1]<1e-3: continue
        p=q[k]; r0,r1=max(0,int(p[:,0].min())),min(H_-1,int(p[:,0].max())+1); c0,c1=max(0,int(p[:,1].min())),min(W_-1,int(p[:,1].max())+1)
        if r1<r0 or c1<c0 or r1-r0>3000: continue
        A,B,D=p; de=(B[0]-A[0])*(D[1]-A[1])-(D[0]-A[0])*(B[1]-A[1])
        if abs(de)<1e-9: continue
        R_=np.arange(r0,r1+1)[:,None]+.5-A[0]; C_=np.arange(c0,c1+1)[None]+.5-A[1]; u=(R_*(D[1]-A[1])-(D[0]-A[0])*C_)/de; w=((B[0]-A[0])*C_-R_*(B[1]-A[1]))/de; i=(u>=-1e-3)&(w>=-1e-3)&(u+w<=1.001); y=t[k,0,1]+u*(t[k,1,1]-t[k,0,1])+w*(t[k,2,1]-t[k,0,1]); z=Z[r0:r1+1,c0:c1+1]; i&=y>z
        if not i.any(): continue
        z[i]=y[i]; c=np.array((226,178,40.)) if 'Paint' in m and abs(vm[k])<.45 else col; C[r0:r1+1,c0:c1+1][i]=np.clip(c*(.5+.6*max(0.,float(nn[k]@sun))),0,255)
print('faces drawn:',{f'{a} | {b}':c for (a,b),c in sorted(seen.items(),key=lambda x:-x[1])[:24]}); im=Image.fromarray(C); im.save(sys.argv[2]+'_all.png')
hole=(Z<-1e8); print('empty pixels in the strip: %.2f %%'%(hole.mean()*100))
def pair(t0,t1,out,cols=4):
    L=(t1-t0)/cols; o=[]
    for k in range(cols):
        a,b=t0+k*L,t0+(k+1)*L; ph=ystrip(a,b,V0,V1,PPM); bu=im.crop((0,int((TB_-b)*PPM),W_,int((TB_-b)*PPM)+ph.height)); d=ImageDraw.Draw(ph); [d.text((3,(b-s)*PPM-5),str(int(s)),fill=(255,255,0)) for s in range(int(a//10*10+10),int(b)+1,10)]; o+=[ph,bu]
    w=sum(x.width+4 for x in o); s_=Image.new('RGB',(w,max(x.height for x in o)),(255,0,255)); x=0
    for i,g in enumerate(o): s_.paste(g,(x,0)); x+=g.width+(8 if i%2 else 2)
    s_=s_.resize((s_.width*6//10,s_.height*6//10),Image.LANCZOS); s_.save(out,quality=90); return s_.size
for k in range(7): print(pair(3283+k*314,3283+(k+1)*314,sys.argv[2]+f'_{k}.jpg'))
