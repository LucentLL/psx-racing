# piledraw.py READER OUTROOT [folder ...] : the pictures of tmp/pile2_list.tsv, one folder per call name (OUTROOT\A01 ...), pieces.tsv beside them. Folders that hold pieces.tsv already are left alone (resumable).
import sys,os,csv; RD,ROOT=sys.argv[1:3]; ONLY=[int(z) for z in sys.argv[3:]]; sys.argv=['x']; exec(open('pileview.py',encoding='utf-8').read().split("\nif __name__=='__main__'")[0])
T=[r for r in csv.DictReader(open('tmp/pile2_list.tsv',encoding='utf-8'),delimiter='\t') if r['reader']==RD]; curbs({int(r['piece']) for r in T}); FS=sorted({int(r['folder']) for r in T}); MAXM=290.; bad=open('tmp/pile2_nophoto.txt','a')
def busy():
    for f in('C:/Users/mcgee/PSXLab/EDITOR_CARD_LOCK.txt','C:/Users/mcgee/PSXLab/EXE_LOCK.txt'):
        if os.path.exists(f) and 'OWNER PLAYS' in open(f,errors='replace').read(): sys.exit('ENDED: the owner plays')
for f in FS:
    if ONLY and f not in ONLY: continue
    OUT='%s/%s%02d'%(ROOT,RD,f); os.makedirs(OUT,exist_ok=True)
    if os.path.exists(OUT+'/pieces.tsv'): continue
    R=[[]]; x=0; h=0; hs=0; p=1; J=[r for r in T if int(r['folder'])==f]; PL=[]
    red=mt=0.
    def flush():
        global R,p
        if R and R[0]: page(R,'%s/road_%02d.jpg'%(OUT,p)); p+=1
    for r in J:
        i=int(r['piece']); a0,b0=float(r['from']),float(r['to']); n=max(1,int(np.ceil((b0-a0)/MAXM)))
        for z in range(n):
            busy(); a,b=a0+(b0-a0)*z/n,a0+(b0-a0)*(z+1)/n; im,miss=row(i,a,b,'%d'%i+(' (%d of %d)'%(z+1,n) if n>1 else ''))
            red+=miss*(b-a); mt+=b-a
            if miss>.02: bad.write('%s%02d\t%d\t%.0f\t%.0f\t%.2f\n'%(RD,f,i,a,b,miss)); bad.flush()
            if x and x+im.width>1500: hs+=h+8; R.append([]); x=0; h=0
            if not x and hs+im.height>1760: R.pop() if not R[-1] else None; flush(); R=[[]]; hs=0
            R[-1].append(im); x+=im.width+10; h=max(h,im.height); PL.append((p,i,round(a,1),round(b,1)))
    flush()
    if red>.05*mt:   # no reader gets a folder with more than 5 percent red
        [os.remove(OUT+'/'+q) for q in os.listdir(OUT) if q.startswith('road_') and q.endswith('.jpg')]; print('REFUSED',OUT,'%.0f %% red'%(100*red/mt),flush=True); continue
    csv.writer(open(OUT+'/pieces.tsv','w',newline='',encoding='utf-8'),delimiter='\t').writerows([('picture','piece','from_m','to_m')]+PL); print(OUT,p-1,'pictures',len(PL),'strips',flush=True)
