# one.py CMD ARGS.. : the command and everything it starts Idle on processor 15 alone (a speed test runs beside it)
import ctypes,sys,subprocess,os; 
LOCKS=[f for f in ("C:/Users/mcgee/PSXLab/EDITOR_CARD_LOCK.txt","C:/Users/mcgee/PSXLab/EXE_LOCK.txt") if os.path.exists(f) and "OWNER PLAYS" in open(f,encoding="utf-8",errors="replace").read()[:400]]
if LOCKS: print("NOT STARTED, the owner plays:",LOCKS[0],flush=True); sys.exit(99)   # every step of every chain asks first (12-29 21:47)
[os.environ.setdefault(q,"1") for q in ("OMP_NUM_THREADS","OPENBLAS_NUM_THREADS","MKL_NUM_THREADS")]
k=ctypes.windll.kernel32; k.GetCurrentProcess.restype=ctypes.c_void_p; k.SetPriorityClass(ctypes.c_void_p(k.GetCurrentProcess()),0x40); k.SetProcessAffinityMask(ctypes.c_void_p(k.GetCurrentProcess()),ctypes.c_size_t(0x8000))
sys.exit(subprocess.run(sys.argv[1:],stdin=subprocess.DEVNULL).returncode)
