# rd10.py : the lane readings by eye (rd10/*.txt) as one table, own half and other half; OUT = piece s0 s1 lanes (from the left of a->b travel; one-way: median outward) grade note source
import glob,sys,collections; sys.argv=['x','none']; sys.path.insert(0,'.')
exec(open('ten_pages.py').read().split('# rows: a piece')[0].replace("M=sys.argv[1]; AR=sys.argv[2:]; ",""))
allnames=set(e['name'] for e in c.E)
rows=[]
for f in sorted(glob.glob('rd10/*.txt')):
    for ln in open(f,encoding='utf-8'):
        q=ln.rstrip('\n').split('|')
        if len(q)<5 or not q[0].isdigit(): continue
        i,a,b,x,g=int(q[0]),float(q[1]),float(q[2]),q[3].strip(),q[4].strip(); n=q[5].strip() if len(q)>5 else ''
        rows.append((i,a,b,x,g,n,f[5:-4]))
OUT=[]; bad=[]
for i,a,b,x,g,n,f in rows:
    L=cum(c.P[i])[-1]
    if a>L+2: bad.append((i,a,L)); continue
    own,oth=(x.split('##')+[''])[:2]; own=own.strip(); oth=oth.strip()
    OUT.append((i,a,min(b,L),own,g,n,f))
    if oth and '?' not in oth:
        J=collections.defaultdict(list)
        for s in np.arange(a+1,min(b,L),3.):
            w=beside(i,at(c.P[i],np.array([s]))[0],tan(c.P[i],s))
            if w: J[w[0]].append(w[1])
        t=[z.replace('<','>') for z in reversed(oth.split())]
        for j,v in J.items():
            if len(v)>=3 and c.E[j]['oneway']: OUT.append((j,max(0,min(v)-1.5),max(v)+1.5,' '.join(t),g,'(other half) '+n,f+':%d'%i))
if __name__=='__main__':
    open('rd10_all.tsv','w',encoding='utf-8',newline='\n').write('\n'.join('%d\t%.0f\t%.0f\t%s\t%s\t%s\t%s'%r for r in sorted(OUT))+'\n')
    print(len(rows),'rows read,',len(OUT),'after the other half,',len(set(r[0] for r in OUT)),'pieces; beyond end:',bad[:10]); print([ (r[0],r[1],r[2],r[6]) for r in rows if r[4]=='U' or '?' in r[3]])
