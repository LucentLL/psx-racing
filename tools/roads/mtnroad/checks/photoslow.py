# photoslow.py : one frame every ten minutes at most, from WANT.txt ("stage i j"), until none is missing (12-29 11:12, the coordinator's limit; lib.fetch refuses more by itself)
import time,os
from strip import *
S={}
while True:
    todo=[l.split()[:3] for l in open(W+'WANT.txt') if l.strip() and l[0]!='#']; todo=[q for q in todo if not os.path.exists(W+f'photos/{q[0]}/t12_{q[1]}_{q[2]}.jpg')]
    if not todo: print('all there'); break
    n=len(open(W+'photos/COUNT.txt').read().split('\n'))
    if n>388: print('photo limit near',n); break
    k,i,j=todo[0]; st=S.setdefault(k,Stage(k)); L=TL(12); f=W+f'photos/{k}/t12_{i}_{j}.jpg'; os.makedirs(W+'photos/'+k,exist_ok=True); i=int(i); j=int(j)
    try: fetch(st,i*L,j*L,(i+1)*L,(j+1)*L,12,f); print(time.strftime('%H:%M:%S'),'got',k,i,j,'left',len(todo)-1,flush=True)
    except PhotoWaits: pass
    except Exception as e: print(time.strftime('%H:%M:%S'),'server:',str(e)[:80],flush=True)
    time.sleep(20)
