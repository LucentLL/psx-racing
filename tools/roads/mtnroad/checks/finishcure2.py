# finishcure2.py <AIDriver.cs> : the place near the road's end is reached (it stopped 15 m short of it), and the swing to the left starts earlier
import sys; f=sys.argv[1]; b=open(f,'rb').read().decode('utf-8'); bom=b.startswith('\ufeff'); crlf='\r\n' in b; s=b.lstrip('\ufeff').replace('\r\n','\n')
def rep(a,n):
    global s
    assert s.count(a)==1,(s.count(a),a[:90]); s=s.replace(a,n)
rep("Mathf.Max(0f, dEnd - 15f)));\n            want = Mathf.Min(want, TrafficCap());","Mathf.Max(0f, dEnd - (parks && FinishPlace >= 0 ? 7f : 15f))));\n            want = Mathf.Min(want, TrafficCap());")
rep("float left = FinishPlace * sp - myS; bool swing = left < ParkSwingM,","float left = FinishPlace * sp - myS, swingM = FinishPlaceLat < 0f ? ParkSwingLeftM : ParkSwingM; bool swing = left < swingM,")
rep("2f * 2.5f * (left - ParkSwingM)","2f * 2.5f * (left - swingM)")
rep("ParkSwingM = 24f, ","ParkSwingM = 24f, ParkSwingLeftM = 36f, ")
o=s.replace('\n','\r\n') if crlf else s
open(f,'wb').write((('\ufeff' if bom else '')+o).encode('utf-8')); print('ok',crlf)
