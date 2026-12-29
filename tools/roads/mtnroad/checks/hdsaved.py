# hdsaved.py <Assets/PSXRacing>: materials saved with an HD picture in place of the original: at run time they never get their relief (normal, roughness, shade maps), and are quicker for it
import os,re,sys,collections
r=sys.argv[1]; G={}
for d in ('HDSrc/TexHD','EnhancedSrc'):
    for b,_,fs in os.walk(r+'/'+d):
        for f in fs:
            if f.endswith('.png.meta') : G[re.search(r'guid: (\w+)',open(os.path.join(b,f)).read()).group(1)]=f[:-9]
o=collections.defaultdict(list)
for f in os.listdir(r+'/Materials'):
    if not f.endswith('.mat'): continue
    t=open(r+'/Materials/'+f,encoding='utf-8',errors='replace').read(); m=re.search(r'- _MainTex:\s+m_Texture: \{fileID: \d+, guid: (\w+)',t)
    if m and m.group(1) in G: o[G[m.group(1)]].append((f[:-4],'PSX_HD' in t))
for k,v in o.items(): print(k,len(v),v[:14])
print('pictures known',len(G))
