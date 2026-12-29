# scenelist.py : every scene the sandbox has into its build list (a build for one stage leaves seven of them behind, and the race test then says "the venue is not built": 12-29)
import glob,re,os; S=__import__('os').environ.get('PSX_MTN_SANDBOX','')+'/'; L=open(__import__('os').environ.get('PSX_MAIN',__import__('os').path.expanduser('~/PSXLab'))+'/ProjectSettings/EditorBuildSettings.asset').read(); P=re.findall(r'path: (\S+\.unity)',L); o=[]
for p in P:
    if os.path.exists(S+p): o.append('  - enabled: 1\n    path: %s\n    guid: %s\n'%(p,re.search(r'guid: (\w+)',open(S+p+'.meta').read()).group(1)))
f=S+'ProjectSettings/EditorBuildSettings.asset'; s=open(f).read(); a=s.index('  m_Scenes:\n')+len('  m_Scenes:\n'); e=re.search(r'^  m_configObjects',s,re.M); s=s[:a]+''.join(o)+(s[e.start():] if e else ''); open(f,'w',newline='\n').write(s); print('scenes in the list',len(o))
