import re,sys
L=open(sys.argv[1],encoding='utf-8',errors='replace').read().split('\n'); a,b=int(sys.argv[2]),int(sys.argv[3]); cars=sys.argv[4].split(','); n=0
for l in L:
    m=re.match(r'\[FinishClear\]\s+(-?\d+) s (.+?) AI ([+-]\d+) m, (\S+) m/s, (.+?) \| oncoming within 150 m (.+?) \| (.*)',l)
    if l.startswith('[FinishClear]') and not m and 'stood' not in l: print('   ##',l[14:220]); continue
    if not m: continue
    t=int(m[1])
    if a<=t<=b and m[2] in cars:
        r=m[7]; g=lambda p:(re.search(p,r) or [None,'-'])[1]
        print(f"{t:3d} {m[2]:8s} {m[3]:>4} m v {m[4]:>4} | {m[5]:40s} | onc {m[6]:28s} | stand z {g(r'stand (\S+)'):>5} free {g(r'free (\S+)')} me {g(r'me (\S+)')} back {g(r'back (.+?) tries')} tries {g(r'tries (\S+)')} wait {g(r'wait (\S+)')} round {g(r'round (.+?) held')} held {g(r'held (\S+) rec')} | L {g(r'L (.+?) R ')} win {g(r'win (.+?) \|')}")
