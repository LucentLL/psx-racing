CITYCURB: the built curbs of all of Charlotte against the county's surveyed pavement edge. No tile and no picture needed; run it on every road package before the bake.

1. Any bake of one tile with PSX_EXT_DUMP=<ext.bin> writes the pavement edges of every piece as built, every 4 m: int piece, float s, float left, float right (CityMeshes.Outline145.cs). PSX_LANE_DUMP=<lane.bin>: the lanes' own outer edges, same layout.
2. export PSX_MAP=<package's charlotte_city.bytes>  PSX_COUNTY_GPKG=<the county's file, local, never in the repo>
3. for k in 0..7:  python citycurb.py ext.bin part_k.tsv k/8 ;  then  python citysum.py runs.tsv part_*.tsv        sums by kind, list of the runs over 6 ft
4. mkdir cc ; for k in 0..7:  python ocraw.py ext.bin cc/raw_TAG_k.npz k/8 ;  python outercurb.py TAG <lane plan .bytes> OUTDIR        outer_curb.tsv: piece, side, s, survey_m, status
   status: take (steady for 60 ft, at most 6 ft wrong in width or lanes read from a photo), read (more than 6 ft wrong and no lanes read: keeps today's lanes and curb), out:* (corner, bay, ragged, lot, other road, no survey), in (towards the other half)
   READ='list.tsv' names the stretches read from photos (columns piece, do = apply, today or stay, s0, s1, machine); two readers who disagree count as not read
5. python ocorder.py TAG <lane plan .bytes> ORDER.tsv        the runs over 6 ft in the order of work: beside a race, four lanes and more, the rest. TRIAL='Street A|Street B' marks streets
6. python notknown.py TAG        all miles, those without an answer counted as not known

A street counts as done with 95 % of its curb within 2 ft and nothing over 6 ft for 60 ft or longer, except places named with the reason. The number with "not known" in it is the one to quote.
