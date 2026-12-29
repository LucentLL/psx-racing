# 12-28 21:57: always Idle, processors 8 to 15 (he plays another game), until the coordinator says so
# idle.py script args : runs it at Idle priority (one thread) on processors 1-3 and 8-15, while the game runs 8-15 (the coordinator, 12-26 10:57)
import os; [os.environ.setdefault(q,"1") for q in ("OMP_NUM_THREADS","OPENBLAS_NUM_THREADS","MKL_NUM_THREADS")]
import ctypes,sys,runpy,subprocess
PLAY=True; MASK=0xFF00 if PLAY else 0xFFF0
sys.path=[p for p in sys.path if p not in ("",sys.path[0])]
import pathlib,zipfile,json,numpy
k=ctypes.windll.kernel32; k.GetCurrentProcess.restype=ctypes.c_void_p; k.SetPriorityClass(ctypes.c_void_p(k.GetCurrentProcess()),0x40 if PLAY else 0x4000); k.SetProcessAffinityMask(ctypes.c_void_p(k.GetCurrentProcess()),ctypes.c_size_t(MASK))
sys.argv=sys.argv[1:]; sys.path.insert(0,'.'); runpy.run_path(sys.argv[0],run_name='__main__')
