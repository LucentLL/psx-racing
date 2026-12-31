# citymod.py : LAP module for prof2plan: lapcity.py's streets, and cityrun.py's numbers out of the same run (CITYOUT = folder for the lists)
import os,sys,time,runpy,traceback,lapcity as LC
for k in dir(LC):
    if not k.startswith('__'): globals()[k]=getattr(LC,k)
def final():
    t0=time.time(); O,c,cut=LC.final(); print('laid in %.0f s'%(time.time()-t0),flush=True); LC.done=(O,c,cut); a=sys.argv; sys.argv=['cityrun.py',os.environ['CITYOUT']]
    try: runpy.run_path('cityrun.py')
    except Exception: traceback.print_exc()
    sys.argv=a; final.note=LC.final.note; return O,c,cut
