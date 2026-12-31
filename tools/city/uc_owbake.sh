# uc/owbake.sh TAG NUMBER : compile W as csbNUMBER (when it is not there) and bake the owner's stretch with it
cd "/d/Claude Code/scratch_1224/ground"; . /c/Users/mcgee/PSXWork/ground/j145/lowbn.sh; [ -f csb$2/citysim.exe ] || { CBPRI=BelowNormal CBAFF=FF00 DOTNET_PROCESSOR_COUNT=8 bash p145/mkb.sh $2 > p145/mk$2.log 2>&1; grep -m5 "error CS" p145/mk$2.log | cut -c1-300; }
grep -q "build ready" p145/mk$2.log || { echo "NOT COMPILED"; exit 1; }
cd /c/Users/mcgee/PSXWork/ground/j145; TRY="PSX_CITY_TRACED=1|PSX_CITY_PAVEGRAIN=1|PSX_CITY_ROWCURB=1|PSX_CITY_EDGEFACE=1${MORE:+|$MORE}" bash uc/chain13.sh $1 ${LI:-listOW.txt} ${DA:-data116} $2 > uc/$1.log 2>&1; tail -1 uc/$1.log | cut -c1-200; date +%H:%M; bash uc/owpix.sh $1
