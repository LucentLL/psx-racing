# tb.sh TAG BIN TILES(;) [ROOT] : a few finished tiles of the lap from my lane plan with the one settings file, to look at the paint (no delivery)
export MSYS2_ARG_CONV_EXCL="*"; . /c/Users/mcgee/PSXWork/batch1/setcheck.sh; X=$(tr -d '\r' < $SETF | grep '^PSX_' | tr '\n' ';')
[ -n "$3" ] || { echo "no tiles named"; exit 1; }
BD='C:\Users\mcgee\AppData\Local\Temp\claude\be91fcb74e64226b\40ca151a-c5be-4aaa-9ea2-b8dd0e7c98a9\scratchpad\pc144\bakedata;D:\Claude Code\wt\lanes1224'; O="D:\\Claude Code\\scratch_1224\\lanes145_old\\sim\\$1"; mkdir -p "/d/Claude Code/scratch_1224/lanes145_old/sim/$1/tiles"
powershell -NoProfile -ExecutionPolicy Bypass -File sim5.ps1 -Tag $1 -Bin $2 -Roots "D:\\Claude Code\\scratch_1224\\lanes\\${4:-lap8a};D:\\Claude Code\\scratch_1224\\batch1\\ten;$BD" -Method CityTileBake.BakeFromCommandLine -Extra "$X;CITYSIM_KIT=1;PSX_CITY_SMALLBLDG3=0;PSX_TILECACHE_TILES=$(echo $3 | tr ';' '~');PSX_BAKE_PROJECT=0;$XTRA;PSX_TILECACHE_DIR=$O\\tiles" | tail -${TBN:-3}
ls "/d/Claude Code/scratch_1224/lanes145_old/sim/$1/tiles" | head -12; date +%H:%M
