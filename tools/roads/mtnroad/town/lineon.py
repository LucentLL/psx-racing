# lineon.py <json> <st> <s0> <s1> <v0> <v1> <out> [ppm] : photo along Valley's frame with a side road's line on it (red, metres out)
import sys,json; AR=sys.argv[:]; sys.path.insert(0,__import__('os').path.dirname(__file__)); from yframe import *; from hw import S; from scipy.spatial import cKDTree
s0,s1,v0,v1=map(float,AR[3:7]); pp=float(AR[8]) if len(AR)>8 else 12; h=int((s1-s0)*pp); w=int((v1-v0)*pp); ss=s1-(np.arange(h)+.5)/pp; vv=v0+(np.arange(w)+.5)/pp; C=S.at(ss); R=S.right(ss); X=C[:,None,0]+R[:,None,0]*vv; Z=C[:,None,1]+R[:,None,1]*vv; ph=Image.fromarray(ST.sample(st,X+SHF[0],Z+SHF[1],12).astype(np.uint8)).convert('RGB'); o=ph.copy(); d=ImageDraw.Draw(o); q=np.arange(s0-20,s1+20,.1); KT=cKDTree(S.at(q)); Rq=S.right(q)
for f,c in zip(AR[1].split(','),((255,40,40),(80,200,255))):
    r=min((r for r in json.load(open(f))['roads'] if r.get('cont')==3),key=lambda r:abs(r['st']-float(AR[2]))); P=np.array(r['xz']).reshape(-1,2); i=KT.query(P)[1]; e=P-S.at(q[i]); sv=[(q[k],float(a@Rq[k])) for k,a in zip(i,e)]; d.line([((b-v0)*pp,(s1-a)*pp) for a,b in sv],fill=c,width=2)
for s in range(int(s0//10*10)+10,int(s1),10): d.text((4,(s1-s)*pp-5),str(s),fill=(255,255,0))
a=Image.new('RGB',(2*w+6,h)); a.paste(ph,(0,0)); a.paste(o,(w+6,0)); a.save(AR[7],quality=90); print(a.size)
