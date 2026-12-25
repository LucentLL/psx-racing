using UnityEngine;

namespace PSXRacing.City
{
    public static partial class CityMeshes
    {
        // Projecting returns give the towers a profile when viewed along the street.
        // Use the existing solid stone/metal strip, never an extra window tile.
        static void UptownTrim(TileMeshes tm, Vector2 a, Vector2 b, float y0, float y1, Vector2 outward)
        {
            int id = Bucket.UptownWall;
            float span = Bucket.FacLen;
            if (id == 0 || !Bucket.FacOn || span < 6 || y1-y0 < 6 || skylineBuild || proxyBuild ||
                facFloorH < 1 || (Bucket.Tint.a & FacadeMetalBit) != 0 || facLook == 7) return;
            bool nearby = id > 9;
            if (nearby && (y1-y0 < 11 || span < 10 || span > 120)) return;
            bool slab = id == 2 || id == 7 || id == 8 || id == 9;
            bool fin = id == 3 || id == 5;
            var bk = buckets[(int)Slot.FacadeGlass];
            var before = Bucket.Tint;
            bool collision = Bucket.NoCollide;
            float z = Bucket.FacZ, w = Bucket.FacW;
            var dir = (b-a)/span;
            void Beam(float lo, float hi, float baseY, float upperY, float depth)
            {
                Vector3 n = new Vector3(outward.x,0,outward.y);
                Vector3 e = new Vector3(dir.x,0,dir.y);
                Vector3 A = L(a+dir*lo,baseY,tm), B = L(a+dir*hi,baseY,tm);
                Vector3 H = Vector3.up*(upperY-baseY), D = n*depth;
                void Panel(Vector3 p,Vector3 q,Vector3 u,Vector3 normal)
                {
                    float x = (q-p).magnitude/2f, v = u.magnitude/8f;
                    bk.Face(p,p+u,q+u,q,normal,Vector2.zero,new Vector2(0,v),new Vector2(x,v),new Vector2(x,0));
                }
                Panel(A+D,B+D,H,n);
                Panel(A,A+D,H,-e);
                Panel(B,B+D,H,e);
                Panel(A+H,B+H,D,Vector3.up);
                Panel(A,B,D,Vector3.down);
            }
            try
            {
                Bucket.NoCollide = true;
                Bucket.FacZ = -8192;
                Bucket.FacW = 0;
                // Even red byte preserves column 7. FacZ gates this trim on the PC tier.
                Bucket.Tint = id == 6 ? new Color32(144,101,92,224) :
                    fin || slab ? new Color32(154,159,163,240) :
                    nearby ? new Color32(98,93,86,224) : new Color32(164,158,145,224);
                float bottom = Mathf.Max(y0+0.04f,facBase+facFloorH*1.1f);
                if (bottom >= y1-0.4f) return;
                if (slab)
                {
                    int every = id == 8 ? 2 : 1;
                    int first = Mathf.CeilToInt((bottom-facBase)/facFloorH);
                    for(int j=first;j<100;j+=every)
                    {
                        float y = facBase+facFloorH*j;
                        float t = id == 9 ? 0.40f : id == 7 ? 0.26f : 0.17f;
                        if (y+t >= y1) break;
                        Beam(0.05f,span-0.05f,y,y+t,id == 7 ? 0.94f : id == 8 ? 0.53f : 0.30f);
                    }
                }
                else if (!nearby)
                {
                    int col = id == 4 ? LookBlue : id == 5 ? LookTeal : LookGranite;
                    int bays = Mathf.Max(2,Mathf.RoundToInt(FacadeReps(span,col)*8));
                    int step = id == 3 ? 1 : id == 4 || id == 5 ? 3 : 2;
                    for(int k=0;k<=bays;k+=step)
                    {
                        float half = id == 4 ? 0.40f : id == 1 ? 0.31f : id == 6 ? 0.22f : 0.11f;
                        float x = Mathf.Clamp(k*span/bays,half+0.05f,span-half-0.05f);
                        Beam(x-half,x+half,bottom,y1-0.08f,fin ? 0.53f : id == 1 ? 0.64f : 0.40f);
                    }
                }
                else
                {
                    // The district gets coping and a street-level lintel, leaving entrances clear.
                    Beam(0.03f,span-0.03f,y1-0.32f,y1-0.04f,0.28f);
                    float belt = facBase+facFloorH*2f;
                    if (belt > bottom && belt+0.7f < y1) Beam(0.05f,span-0.05f,belt,belt+0.24f,0.43f);
                }
            }
            finally
            {
                Bucket.Tint = before;
                Bucket.FacZ = z;
                Bucket.FacW = w;
                Bucket.NoCollide = collision;
            }
        }
    }
}
