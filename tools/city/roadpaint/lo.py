# lo.py CMD ARGS.. : Idle on processors 12 to 15 while tmp/quiet.txt lies there; else the command and everything it starts BelowNormal on processors 4 to 15, Idle on 8 to 15 while PSXRacing.exe runs (they inherit it)
import ctypes,sys,subprocess,os; [os.environ.setdefault(q,"1") for q in ("OMP_NUM_THREADS","OPENBLAS_NUM_THREADS","MKL_NUM_THREADS")]
PLAY="PSXRacing.exe" in subprocess.run(["tasklist","/FI","IMAGENAME eq PSXRacing.exe","/NH"],capture_output=True,text=True).stdout
Q=os.path.exists("D:/Claude Code/scratch_1224/lanes/tmp/quiet.txt"); k=ctypes.windll.kernel32; k.GetCurrentProcess.restype=ctypes.c_void_p; k.SetPriorityClass(ctypes.c_void_p(k.GetCurrentProcess()),0x40 if PLAY or Q else 0x4000); k.SetProcessAffinityMask(ctypes.c_void_p(k.GetCurrentProcess()),ctypes.c_size_t(0xF000 if Q else 0xFF00 if PLAY else 0xFFF0))
sys.exit(subprocess.run(sys.argv[1:],stdin=subprocess.DEVNULL).returncode)
