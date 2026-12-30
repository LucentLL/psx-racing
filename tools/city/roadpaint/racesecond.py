# racesecond.py FOLDER ANSWERS SEED OUTDIR : what the second reader gets of a folder the first one has read: every strip with a place that is not sure, and a random third of the others. Pictures, pieces.tsv (piece, from, to) and rules as in racelist.py; tmp/race_second_N.tsv remembers which strips are the random third (kept from the reader).
import sys,csv,random,subprocess,os,collections; N,AN,SD,OUT=sys.argv[1:5]; sys.argv=['x']; import streetnum as S
c=S.city(); R=[r for r in csv.DictReader(open('tmp/race_sheets.tsv',encoding='utf-8'),delimiter='\t') if r['folder']==N]; ids=list(dict.fromkeys(int(r['piece']) for r in R)); A=S.second(c,ids,[AN])[0]; q=[]
for r in R:
    i=int(r['piece']); a,b=float(r['from']),float(r['to']); v=A[i][int(a):max(int(a)+1,int(round(b)))]; ow=c.E[i]['oneway']
    def ok(z): return z[0]=='X' or z[0] is not None and (z[2]=='y' or z[2]=='w' and ow)
    bad=sum(not ok(z) for z in v); q.append((r,'not sure' if bad>2 else 'sure'))
U=[r for r,w in q if w=='not sure']; Z=[r for r,w in q if w=='sure']; random.Random(int(SD)).shuffle(Z); Z=Z[:-(-len(Z)//3)]; key=lambda r:(r['piece'],r['part']); keep={key(r):('not sure' if r in U else 'third') for r in U+Z}
o=[]; W=1500; k=12.; LM=46; rows=[]
for r in R:
    if key(r) not in keep: continue
    w=int((float(r['to'])-float(r['from']))*k)+LM+20
    if rows and rows[-1][0]+w<=W: rows[-1][0]+=w; rows[-1][1].append(r)
    else: rows.append([w,[r]])
for y,(w,rs) in enumerate(rows): o+=[{**r,'folder':'%s2'%N,'picture':y//3+1,'row':y%3+1} for r in rs]
f='tmp/race_second_%s.tsv'%N; H=list(o[0])+['why']; csv.writer(open(f,'w',newline='',encoding='utf-8'),delimiter='\t').writerows([H]+[[*r.values(),keep[key(r)]] for r in o])
l=lambda t:sum(float(r['to'])-float(r['from']) for r in t); print('folder %s: %d strips, %.0f m | not sure %d strips %.0f m | random third of the sure ones %d strips %.0f m | second reader reads %.0f %% on %d pictures'%(N,len(R),l(R),len(U),l(U),len(Z),l(Z),100*l(o)/l(R),-(-len(rows)//3)))
e={**os.environ,'SHEETS':f,'STRIPS':'1'}; print(subprocess.run(['py','-3','racelist.py','draw','%s2'%N,OUT],env=e,capture_output=True,text=True,stdin=subprocess.DEVNULL).stdout[-300:])
