# blind2.py TABLE KEY : settles a stretch with the reader's count put to the same machine test as mine (two10.py), sure only
import sys,re,csv,collections; T,K=sys.argv[1:3]; sys.argv=['x',T,K]; exec(open('blindcmp.py').read().split("if __name__")[0])
res=[]
for z in rows:
    n,m=z['his'],z['lines']; sure=z['sure'].strip().lower()=='yes'
    mine=n==z['mine']; mach=n-1<=m<=n+1
    lo,hi=[max(int(z['tl'][k]),int(z['tl'][k+2])) for k in(0,1)] ; ml=sum(t=='>l' for t in z['x'].split()); mr=sum(t in('>r','>tr') for t in z['x'].split())
    comp='' if (lo,hi)==(ml,mr) else 'turn lanes his l%d r%d, mine l%d r%d'%(lo,hi,ml,mr)
    w='not settled: 25 set aside' if z['no']==25 and 'key2' not in K else 'not settled: he is not sure' if not sure else 'LANES' if mine else 'machine' if mach else 'none'
    res.append(dict(z,who=w,comp=comp))
if __name__=='__main__' or 1:
    print(collections.Counter((r['kd'],r['who']) for r in res)); km=collections.Counter()
    for r in res: km[r['kd'],r['who']]+=r['b']-r['a']
    print(dict(km))
    for r in res:
        if r['who'] not in('LANES',) or r['comp']: print(r['no'],r['kd'],r['i'],r['street'],r['a'],r['b'],'|',r['x'],'| his',r['his'],'| lines',r['lines'],'|',r['who'],'|',r['comp'])
