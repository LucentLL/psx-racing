# paintjoin2.py STRIPS CHAIN METRE OUT.jpg [TILES] : my lines over the pavement of today's game around one metre of a chain, to see that nothing jumps at a join
import os,sys,json; A=sys.argv[1:]; os.environ['TILES']=A[4] if len(A)>4 else 'C:/Users/mcgee/PSXWork/tiles144f'; sys.path[:0]=['.']; sys.argv=['x']
import numpy as np,lapview as V,street as St,roadline as RL; from PIL import Image,ImageDraw; from scipy.spatial import cKDTree
c=St.City('C:/Users/mcgee/PSXWork/batch1/from_ground/uc_set10e/Assets/PSXRacing/Resources/charlotte_city.bytes'); CH,P=RL.chains(c); h=next(h for h in CH if h[0][0]==int(A[1])); Q,_=RL.line(P,h); K=RL.cum(Q); gg=np.arange(0,K[-1],1.); MM=RL.at(Q,K,gg); TT=RL.at(Q,K,np.clip(gg+15,0,K[-1]))-RL.at(Q,K,np.clip(gg-15,0,K[-1])); TT/=np.hypot(*TT.T)[:,None]+1e-9; NN=np.c_[-TT[:,1],TT[:,0]]; tr=cKDTree(MM)
g0=float(A[2])-80; px=10; s=g0+np.arange(1600)/px; y=np.arange(26,-16,-1/px); f=lambda V_:np.c_[np.interp(s,gg,V_[:,0]),np.interp(s,gg,V_[:,1])]; X=f(MM)[None]+f(NN)[None]*y[:,None,None]
im=Image.fromarray(np.asarray(V.game(X,s,V.tiles())).astype(np.uint8)); raw=im.copy(); d=ImageDraw.Draw(im); m0=RL.at(Q,K,[float(A[2])])[0]
for o in json.load(open(A[0])):
    q=np.array(o['pts']); k_=np.hypot(*(q-m0).T)<95
    if len(q)<2 or k_.sum()<2: continue
    q=q[k_]; k=tr.query(q)[1]; e=q-MM[k]; d.line([((gg[i]+a@TT[i]-g0)*px,(26-a@NN[i])*px) for i,a in zip(k,e)],fill=(60,120,255) if o['kind']=='stop bar' else (255,150,0) if o['col']=='y' else (255,0,0),width=2)
W=Image.new('RGB',(1600,im.height*2+24)); W.paste(raw,(0,18)); W.paste(im,(0,im.height+24)); d=ImageDraw.Draw(W); [d.text(((t-g0)*px,2),str(int(t)),fill=(255,255,0)) for t in np.arange(np.ceil(g0/20)*20,g0+160,20)]; W.save(A[3],quality=90); print(W.size)
