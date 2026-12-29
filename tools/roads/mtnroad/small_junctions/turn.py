# turn.py <stage> : the files of a stage driven the other way (rev/<stage>r_side.json, _bank.json, wp/<stage>r.npy), so that a junction the lap ends in can be laid with the recipe for one it begins in; turn.py <stage> back <piece.json> <out.json> : the piece laid so, as a piece of the stage itself
import sys,json,os,numpy as np; sys.path.insert(0,__import__('os').path.join(__import__('os').path.dirname(__file__),'..')); from stages import *
p=sys.argv[1]; D=R+f'Assets/PSXRacing/Art/{ART[p]}/{p}_'
if len(sys.argv)<3:
    N=len(Stage(p).s); E=4.*(N-1); J=json.load(open(D+'side.json'))
    for r in J['roads']:
        r['st']=round(E-r['st'],3); r['side']=-r['side']
        if r.get('st2',-1)>=0: r['st2']=round(E-r['st2'],3); r['side2']=-r['side2']
        if r.get('cont') in(1,2): r['cont']=3-r['cont']
    os.makedirs(W+'rev',exist_ok=True); json.dump(J,open(W+f'rev/{p}r_side.json','w')); b=json.load(open(__import__('os').environ.get('PSX_MTN_SANDBOX','')+'/Assets/PSXRacing/Art/'+ART[p]+'/'+p+'_bank.json')); b['left'],b['right']=b['right'][::-1],b['left'][::-1]; b['source']=b['source'][::-1]; json.dump(b,open(W+f'rev/{p}r_bank.json','w'))
    np.save(W+f'wp/{p}r.npy',np.load(W+f'wp/{p}.npy')[::-1]); print('turned',p,N)
else:
    d=json.load(open(sys.argv[3])); N=len(Stage(p).s); E=4.*(N-1); i1=d['i0']+len(d['wl'])-1; f=lambda a: [round(E-x,3) for x in a]
    d['from'],d['to']=E-d['to'],E-d['from']; d['i0']=N-1-i1; d['wl'],d['wr']=d['wr'][::-1],d['wl'][::-1]; d['lf'],d['lb']=[-x for x in d['lb'][::-1]],[-x for x in d['lf'][::-1]] ; d['own']=list(d['lf']); d['drop']=sorted(f(d['drop']))
    for k in('noBack','divided','trim','rest'):
        if d.get(k): q=np.array(d[k],float).reshape(-1,2); d[k]=[round(E-x,3) for a,b in q[::-1].tolist() for x in(b,a)]
    for r in d['roads']: r['st']=E-r['st']; r['side']=-r['side']
    if d['to']>E: d['pastEnd']=1      # the builder: no end pad there
    json.dump(d,open(sys.argv[4],'w'),separators=(',',':'),allow_nan=False); print('turned back: from',d['from'],'to',d['to'],'i0',d['i0'],'of',N,'drop',d['drop'])
