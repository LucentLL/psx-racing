# uc/pix9.sh TILES NAME : the pictures the coordinator asked for on 12-30 17:27, photo above, tiles below, with captions -> batch1\from_ground\uc_look\NAME_1.jpg ..
cd /c/Users/mcgee/PSXWork/ground/j145; . ./lowme.sh; export RAD=60; T="$1"; N=$2; R="/d/Claude Code/scratch_1224/ground/rounds/uc"; O=/c/Users/mcgee/PSXWork/batch1/from_ground/uc_look
bash uc/quad.sh ${N}1 "$T" 5948,13683,42 6672,12187,24 6020,13203,30 | tail -1; bash uc/quad.sh ${N}2 "$T" 5814,11894,38 6785,12415,40 6488,12861,34 | tail -1
bash uc/quad.sh ${N}3 "$T" 5990,13670,24 6520,12249,24 5720,12336,24 | tail -1; bash uc/quad.sh ${N}4 "$T" 6235,12110,24 6436,12204,24 6975,12190,34 | tail -1
py -3 uc/capt.py "$R/${N}1_s.png" $O/${N}_1.jpg "Harris at J W Clay (5948,13683)|photo above, tiles below" "Drive to the link road (6672,12187)" "Restaurant leg (6020,13203)"
py -3 uc/capt.py "$R/${N}2_s.png" $O/${N}_2.jpg "Street and old lot (5814,11894)" "Harris inbound, ramp (6785,12415)" "Beside Harris (6488,12861)"
py -3 uc/capt.py "$R/${N}3_s.png" $O/${N}_3.jpg "Closed: (5990,13670)" "Closed: (6520,12249)" "Closed: (5720,12336)"
py -3 uc/capt.py "$R/${N}4_s.png" $O/${N}_4.jpg "Closed: (6229,12122)" "Closed: (6436,12204)" "Harris inbound (6975,12190)"
ls $O/${N}_*
