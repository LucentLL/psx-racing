# lo.py CMD ARGS.. : the command and everything it starts at Idle priority on processors 8 to 15 (they inherit it)
import ctypes,sys,subprocess,os; [os.environ.setdefault(q,"1") for q in ("OMP_NUM_THREADS","OPENBLAS_NUM_THREADS","MKL_NUM_THREADS")]
k=ctypes.windll.kernel32; k.GetCurrentProcess.restype=ctypes.c_void_p; k.SetPriorityClass(ctypes.c_void_p(k.GetCurrentProcess()),0x40); k.SetProcessAffinityMask(ctypes.c_void_p(k.GetCurrentProcess()),ctypes.c_size_t(0xFF00))
sys.exit(subprocess.run(sys.argv[1:],stdin=subprocess.DEVNULL).returncode)
