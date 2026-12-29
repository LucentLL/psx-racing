# trcopy.py FROM TO PLACE.. : the traces of these places only (their files, areas and car lanes) into a package's traces folder
import sys,os,json,glob,shutil
A,B,*P=sys.argv[1:]; z=json.load(open(A+'/zones.json')); f={k:v for k,v in z.items() if v['file'] in P}; json.dump(f,open(B+'/zones.json','w'),indent=0)
for q in glob.glob(B+'/??.txt'):
    if os.path.basename(q)[:2] not in P: os.remove(q)
for p in P: shutil.copy(A+'/%s.txt'%p,B)
o=[l for l in open(A+'/tracks.txt') if l[0]=='#' or not l.strip() or l.split()[0] in f]; open(B+'/tracks.txt','w',newline='\n').writelines(o); print('areas',len(f),'car lanes',sum(':' in l for l in o))
