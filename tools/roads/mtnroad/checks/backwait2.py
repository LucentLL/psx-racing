# backwait2.py <AIDriver.cs> : at the end of a back-up at a walk it brakes (on the climb it rolled on for 2 to 3 m, tail over the centre line)
import sys; f=sys.argv[1]; b=open(f,'rb').read().decode('utf-8'); bom=b.startswith('\ufeff'); crlf='\r\n' in b; s=b.lstrip('\ufeff').replace('\r\n','\n')
def rep(a,n):
    global s
    assert s.count(a)==1,(s.count(a),a[:90]); s=s.replace(a,n)
rep("""                    throttle = 0f; brake = 0f;
                    return true;
                }
            }
            car.allowReverse = false;
""","""                    // ...but on a hill it rolls on: the gas is the brake while the box is in reverse (under the 0.3 that puts it back in first)
                    throttle = BackWaitOn && !OldRules ? 0.29f : 0f; brake = 0f;
                    return true;
                }
            }
            car.allowReverse = false;
""")
rep("BackWalkM = 4.5f,","BackWalkM = 3.9f,"); rep("""<see cref="BackWalkM"/> (15 ft) at most""","""15 ft at most (<see cref="BackWalkM"/> and the way it needs to stop)"""); rep("BackCentreM = 0.1f;","BackCentreM = 0.2f;")
o=s.replace('\n','\r\n') if crlf else s
open(f,'wb').write((('\ufeff' if bom else '')+o).encode('utf-8')); print('ok',crlf)
