# why18.py JT.tsv : the joints between two pieces that keep today's lanes: why each piece keeps them, and in which reader's folder its open stretches are
import sys,csv,json,collections; JT=sys.argv[1]; sys.argv=['x','tmp/x.bytes','tmp/x.tsv']; src=open('set12.py',encoding='utf-8').read().split("\nif MAIN:")[0].replace("MAIN=__name__=='__main__'","MAIN=False"); exec(src)
H=set(json.load(open('tmp/hold.json'))); H={int(z) for z in H}; HJ=json.load(open('tmp/hold_joint.json')); A=collections.defaultdict(list); K=collections.defaultdict(set)
for r in csv.reader(open('tmp/ask.tsv',encoding='utf-8'),delimiter='\t'): A[int(r[0])].append((r[1],r[2],r[3],r[4]))
for n in(5,6,7,8,9):
    for r in csv.reader(open('tmp/blind_key%d.tsv'%n),delimiter='\t'): K[int(r[1])].add(n)
def why(i):
    k,_=make(i)
    if i in KEEP: return 'kept by hand: '+KEEP[i][:60]
    if i in hands: return 'hands off'
    if k!='ok': return k
    if i in H: return 'waits for a reader %s folder %s'%([tuple(z) for z in A[i]],sorted(K[i]))
    if str(i) in HJ: return HJ[str(i)]
    return 'free'
for r in csv.DictReader(open(JT,encoding='utf-8'),delimiter='\t'):
    a,b=int(r['from']),int(r['to']); print(r['lanes_lost'],r['street'],'node',r['node'],'(%s,%s)'%(r['x'],r['z']),a,'->',b,r['read'],r['cars'],'\n     ',a,why(a),'\n     ',b,why(b))
