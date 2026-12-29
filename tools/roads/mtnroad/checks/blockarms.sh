# blockarms.sh <seed> : rivals behind a blocked road at three places, one run per arm; the number is how many DRIVE past within 60 s of the lane opening. A run whose result is there is not driven again.
cd $PSX_MTN_WORK; export SEED=${1:-1} AT=1200,3352,4700 BACK=1 METHOD=BackUp MAX=30
one() { [ -s drive/finish/$1${SEED}_GillespieGap.txt ] && grep -q "RESULT BACKUP" drive/finish/$1${SEED}_GillespieGap.txt || PSX_AI_CRAWL_STEER=$2 PSX_AI_HELD_WAIT=$2 PSX_AI_ONCOMING_LAST=$3 PSX_AI_ONCOMING_LAST_S=$4 bash finishtest.sh $1$SEED 1 GillespieGap; }
one blkC0_ 0 0 0; one blkC1_ 1 0 0; one blkC3_ 1 1 3
for a in C0 C1 C3; do echo "$a: $(grep 'RESULT BACKUP' drive/finish/blk${a}_${SEED}_GillespieGap.txt | cut -c1-330)"; done; echo "== block arms done $(date +%H:%M:%S)"
