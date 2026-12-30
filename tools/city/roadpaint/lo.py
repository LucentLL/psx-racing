# lo.py CMD ARGS.. : the command and everything it starts Idle on processors 8 to 15 while tmp/quiet.txt lies there or PSXRacing.exe runs, else BelowNormal on 4 to 15 (they inherit it)
import ctypes,sys,subprocess,os; 
LOCKS=[f for f in ("C:/Users/mcgee/PSXLab/EDITOR_CARD_LOCK.txt","C:/Users/mcgee/PSXLab/EXE_LOCK.txt") if os.path.exists(f) and "OWNER PLAYS" in open(f,encoding="utf-8",errors="replace").read()[:400]]
if LOCKS: print("NOT STARTED, the owner plays:",LOCKS[0],flush=True); sys.exit(99)   # every step of every chain asks first (12-29 21:47)
[os.environ.setdefault(q,"1") for q in ("OMP_NUM_THREADS","OPENBLAS_NUM_THREADS","MKL_NUM_THREADS")]
PLAY="PSXRacing.exe" in subprocess.run(["tasklist","/FI","IMAGENAME eq PSXRacing.exe","/NH"],capture_output=True,text=True).stdout
Q=os.path.exists("D:/Claude Code/scratch_1224/lanes/tmp/quiet.txt"); k=ctypes.windll.kernel32; k.GetCurrentProcess.restype=ctypes.c_void_p; k.SetPriorityClass(ctypes.c_void_p(k.GetCurrentProcess()),0x40 if PLAY or Q else 0x4000); k.SetProcessAffinityMask(ctypes.c_void_p(k.GetCurrentProcess()),ctypes.c_size_t(0xFF00 if Q or PLAY else 0xFFF0))
sys.exit(subprocess.run(sys.argv[1:],stdin=subprocess.DEVNULL).returncode)
