# safejson.save(d, file): the whole file is written beside the old one first and only then takes its place, so a program ended in the middle leaves the old file whole (12-29 16:05: sidestep.py was ended while it wrote, Main Street's file was cut off at 4 of 16 MB)
import json,os
def save(d,f):
    t=f'{f}.part{os.getpid()}'
    with open(t,'w') as h: json.dump(d,h,separators=(',',':'),allow_nan=False); h.flush(); os.fsync(h.fileno())
    os.replace(t,f)
