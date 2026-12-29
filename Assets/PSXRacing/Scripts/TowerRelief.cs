using System.Collections.Generic;
using UnityEngine;

namespace PSXRacing.City
{
    /// <summary>
    /// Projecting wall profiles for the HD towers. Read the same physical wall descriptors
    /// from each skyline element and from the shipping tile. No dependency on build order,
    /// triangle IDs, tile cache version or a second map of where the buildings stand.
    ///
    /// (Codex, Charlotte_PC146_Uptown_R4; uptown4 12-29) It stands outside Scripts/City: the baked tiles' number is made from the files there,
    /// and nothing of this is baked. UptownProfiles.cs makes the meshes, only while LAB "UPTOWN LOOK" is on.
    /// </summary>
    internal sealed class TowerRelief
    {
        struct Run
        {
            internal Vector3 start, along, normal;
            internal float width, bottom, top, floorH, datum, height;
            internal int id, column;
        }

        readonly Dictionary<Vector3Int, Run> runs = new Dictionary<Vector3Int, Run>();
        readonly List<Vector3> vertices;
        readonly List<Vector2> uv;
        readonly List<Vector4> data;
        readonly List<Color32> colours;
        readonly List<int> triangles;
        readonly bool distance;
        static readonly float[] Floors = {8,8,8,4,4,8,8,2.105f,6,4,4,4,6,4,4,8};
        static readonly Vector3 up = Vector3.up;

        internal TowerRelief(bool low, List<Vector3> v, List<Vector2> u, List<Vector4> d, List<Color32> c, List<int> t)
        {
            vertices = v; uv = u; data = d; colours = c; triangles = t; distance = low;
        }

        // Unity mesh reads here are synchronous on the main thread. Retain only the
        // scratch lists for the source data, never a reference to a tile or output mesh.
        static readonly List<Vector4> fields = new List<Vector4>();
        static readonly List<Vector3> positions = new List<Vector3>();
        static readonly List<Vector2> texture = new List<Vector2>();
        static readonly List<Color32> palette = new List<Color32>();
        static readonly List<int> faces = new List<int>();

        // For streamed tiles this is a visual child of the tile, never collider input.
        internal static Mesh Build(Mesh source, int slot, bool low = false)
        {
            if (slot < 0 || source == null || !source.isReadable || source.bounds.max.y < 203f ||
                !source.HasVertexAttribute(UnityEngine.Rendering.VertexAttribute.TexCoord1)) return null;
            source.GetVertices(positions);
            source.GetUVs(0, texture);
            source.GetColors(palette);
            source.GetTriangles(faces,slot);
            source.GetUVs(1, fields);
            var builder = new TowerRelief(low, new List<Vector3>(), new List<Vector2>(),
                new List<Vector4>(), new List<Color32>(), new List<int>());
            builder.Collect(positions,texture,fields,palette,faces,0,faces.Count);
            if (builder.triangles.Count == 0) return null;
            var mesh = new Mesh {name = "Uptown | tower profiles"};
            if (builder.vertices.Count > 65000) mesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
            mesh.SetVertices(builder.vertices);
            mesh.SetUVs(0, builder.uv);
            mesh.SetUVs(1, builder.data);
            mesh.SetColors(builder.colours);
            mesh.SetTriangles(builder.triangles, 0);
            mesh.RecalculateNormals();
            return mesh;
        }

        // A long wall in a tile is split into panels. The left panel of each vertical
        // section already gives its full width in UV1.x+y. Join sections of one wall
        // before detailing it. This also joins the separately floodlit head storeys.
        internal void Collect(IList<Vector3> v, IList<Vector2> u, IList<Vector4> d,
                              IList<Color32> c, IList<int> indices, int begin, int stop)
        {
            if (d == null || c == null || d.Count != v.Count || c.Count != v.Count || u.Count != v.Count) return;
            runs.Clear();
            for (int i = begin; i + 2 < stop; i += 3)
            {
                int a = indices[i], b = indices[i + 1], k = indices[i + 2];
                Vector4 q = d[a];
                // GlassCrownLook emits four untagged triangles for the South
                // Tryon glass roof. Match the material, pitch and span, not tile
                // coordinates (the skyline and the tile use different origins).
                if (q.w == 0f && c[a].a == 26 && c[a].r == 166 && v[b].y > 300f &&
                    Mathf.Abs(v[b].y-v[a].y-30f) < 0.1f && Mathf.Abs(v[k].y-v[a].y) < 0.01f &&
                    (v[k]-v[a]).sqrMagnitude > 900f && (v[k]-v[a]).sqrMagnitude < 1300f)
                {
                    Pyramid(v[a],v[b],v[k]);
                    continue;
                }
                if (q.w < 4095.5f || q.z <= 0f || q.x+q.y < 6f || q.x+q.y > 126f) continue;
                int tag = Mathf.FloorToInt((q.w + 0.5f) / 4096f);
                int id = tag > 9 ? Mathf.FloorToInt((q.z+0.25f)/128f) : tag;
                float height = tag > 9 ? q.z - 128f*id : q.z;
                if (id < 1 || height < 15f || (c[a].a & 16) != 0) continue;
                // One horizontal edge at the foot of each panel; work with either winding.
                if (Mathf.Abs(v[a].y-v[b].y) < 0.002f) { int old = a; a = b; b = k; k = old; }
                else if (Mathf.Abs(v[b].y-v[k].y) < 0.002f) { int old = b; b = a; a = k; k = old; }
                if (v[b].y-v[a].y < 0.05f || Mathf.Abs(v[a].y-v[k].y) > 0.003f) continue;
                int l = d[a].x < d[k].x ? a : k;
                int r = l == a ? k : a;
                if (Mathf.Abs(d[l].x) > 0.025f || d[r].x-d[l].x < 0.2f) continue;
                int col = (c[l].a>>5)+8*(c[l].r&1);
                float stories = Mathf.Abs(u[b].y-u[l].y)*Floors[col];
                if (stories < 0.01f) continue;
                float fh = (v[b].y-v[l].y)/stories;
                if (fh < 2.2f || fh > 5.9f) continue;
                Vector3 tangent = (v[r]-v[l]).normalized;
                Vector3 n = Vector3.Cross(v[b]-v[a],v[k]-v[a]).normalized;
                if (Mathf.Abs(n.y) > 0.005f) continue;
                Vector3 p = v[l]; p.y = 0f;
                int angle = Mathf.RoundToInt(1000f*Mathf.Atan2(n.z,n.x));
                var key = new Vector3Int(Mathf.RoundToInt(p.x*16f),id*8192+angle,Mathf.RoundToInt(p.z*16f));
                float datum = v[l].y - u[l].y*Floors[col]*fh;
                if (!runs.TryGetValue(key,out Run w))
                    w = new Run {id = id, column = col, width = q.x+q.y, bottom = v[l].y, top = v[b].y,
                                 floorH = fh, datum = datum, height = height, start = p, along = tangent, normal = n};
                w.bottom = Mathf.Min(w.bottom, v[l].y);
                w.top = Mathf.Max(w.top, v[b].y);
                runs[key] = w;
            }
            plans.Clear();
            foreach (var w in runs.Values)
            {
                if (w.top <= 203f || w.top-w.bottom <= 5f) continue;
                Profile(w);
                if (Deck(w) && (!plans.TryGetValue(w.id,out Run a) || w.width>a.width))
                    plans[w.id]=w;
            }
            foreach (var w in plans.Values) Roof(w);
        }

        // Stone, bronze, anodised metal and the dark inside of the return. An even
        // red channel keeps the solid atlas column 7. The mesh's UVs are in metres.
        static readonly Color32 Limestone = new Color32(176,165,147,224);
        static readonly Color32 Aluminium = new Color32(156,167,179,224);
        static readonly Color32 Bronze = new Color32(122,94,72,224);
        static readonly Color32 Shadow = new Color32(44,51,61,224);
        static readonly Color32 Rose = new Color32(166,108,88,224);
        static readonly Color32 Steel = new Color32(88,105,121,224);
        static readonly Color32 Champagne = new Color32(182,155,113,224);
        static readonly Color32 Copper = new Color32(88,119,116,224);

        void Quad(Vector3 a,Vector3 b,Vector3 c,Vector3 d,Vector3 outward,Color32 tint,float shade,float flood)
        {
            int n = vertices.Count;
            bool flip = Vector3.Dot(Vector3.Cross(b-a,c-a),outward)<0f;
            vertices.Add(a); vertices.Add(b); vertices.Add(c); vertices.Add(d);
            float x = (b-a).magnitude*0.5f, y = (d-a).magnitude*0.125f;
            uv.Add(Vector2.zero); uv.Add(new Vector2(x,0)); uv.Add(new Vector2(x,y)); uv.Add(new Vector2(0,y));
            for (int j=0;j<4;j++)
            {
                colours.Add(tint);
                data.Add(new Vector4(0f,shade,-9100f,flood));
            }
            triangles.Add(n); triangles.Add(n+(flip?2:1)); triangles.Add(n+(flip?1:2));
            triangles.Add(n); triangles.Add(n+(flip?3:2)); triangles.Add(n+(flip?2:3));
        }

        // All strips have returns and caps. Close profiles get a pair of bevels to
        // catch the sky and a darker recessed edge. The far profile keeps its depth.
        void Extrude(Run w,float l,float r,float bottom,float top,float back,float depth,
                     Color32 tint,float light=0f,bool bevel=false)
        {
            if (top-bottom < 0.035f || r-l < 0.035f || depth-back < 0.03f) return;
            Vector3 e=w.along,n=w.normal,h=(top-bottom)*up;
            Vector3 a=w.start+l*e+up*bottom+back*n,b=a+e*(r-l);
            float cut=bevel&&!distance?Mathf.Min(Mathf.Min((r-l)*0.17f,(depth-back)*0.26f),0.14f):0f;
            Vector3 c=b+(depth-back-cut)*n,d=a+(depth-back-cut)*n;
            Vector3 x=d+cut*(n+e),y=c+cut*(n-e);
            Quad(x,y,y+h,x+h,n,tint,1f,light);
            Quad(a,d,d+h,a+h,-e,tint,0.46f,light*0.32f);
            Quad(b,c,c+h,b+h,e,tint,0.55f,light*0.36f);
            Quad(a,b,c,d,-up,tint,0.31f,0f);
            Quad(a+h,b+h,c+h,d+h,up,tint,0.9f,light*0.2f);
            if (back > 0f || back < -0.15f || top > w.top)
                Quad(a,b,b+h,a+h,-n,tint,0.58f,light*0.2f);
            if (cut <= 0f) return;
            Quad(d,x,x+h,d+h,n-e,tint,0.86f,light);
            Quad(c,y,y+h,c+h,n+e,tint,1.13f,light);
            Quad(d,c,y,x,-up,tint,0.42f,0f);
            Quad(d+h,c+h,y+h,x+h,up,tint,0.95f,light*0.3f);
        }
        // A boxed member laid along the inclined glazing. Ridge and sill are
        // retained at distance. Cross members meet their neighbours at the nodes.
        void Beam(Vector3 a, Vector3 b, Vector3 n, float half, Color32 metal, float wash)
        {
            Vector3 along=(b-a).normalized;
            Vector3 e=Vector3.Cross(n,along).normalized*half;
            Vector3 x=a-e, y=a+e, z=b+e, w=b-e, h=n*(half*1.50f);
            Quad(x+h,y+h,z+h,w+h,n,metal,1f,wash);
            Quad(x,w,w+h,x+h,-e,metal,0.45f,wash*0.27f);
            Quad(y,z,z+h,y+h,e,metal,0.62f,wash*0.33f);
            Quad(x,y,y+h,x+h,-along,metal,0.54f,0f);
            Quad(w,z,z+h,w+h,along,metal,0.77f,0f);
        }

        // Triangular panes share the actual grid of the cross-braces. Keep their
        // plane just inside the frame and use a falloff from the lights at its foot.
        void Pane(Vector3 a, Vector3 b, Vector3 c, Vector3 normal, int seed, float floorY)
        {
            int v=vertices.Count;
            vertices.Add(a); vertices.Add(b); vertices.Add(c);
            uv.Add(Vector2.zero); uv.Add(new Vector2(1f,0f)); uv.Add(new Vector2(0.5f,0.3333f));
            // Subtle shifts in glazing, shared by the near and far finishes.
            float t=0.19f+((seed*31+5)%17)*0.018f;
            var tint=new Color32((byte)(44+2*(int)(t*15)),(byte)(73f+35f*t),(byte)(94f+49f*t),224);
            for(int i=0;i<3;i++)
            {
                float h=Mathf.Clamp01((vertices[v+i].y-floorY)/30f);
                float foot=1f-h;
                float wash=0.012f+0.32f*foot*foot*foot*foot;
                data.Add(new Vector4(0f,0.62f+0.48f*t+0.17f*h,-9100f,wash));
                colours.Add(tint);
            }
            bool flip=Vector3.Dot(Vector3.Cross(b-a,c-a),normal)<0f;
            triangles.Add(v); triangles.Add(v+(flip?2:1)); triangles.Add(v+(flip?1:2));
        }

        void Pyramid(Vector3 a, Vector3 tip, Vector3 c)
        {
            Vector3 n=Vector3.Cross(tip-a,c-a).normalized;
            Beam(a,tip,n,0.245f,Champagne,0.28f);
            Beam(a,c,n,0.31f,Bronze,0.15f);
            // Retain the same glazing and transoms at distance. Only the fine
            // diagonal members drop out when switching to the skyline mesh.
            const int count=6;
            Vector3 origin=a+0.062f*n, rise=(tip-a)/count, side=(c-a)/count;
            for(int row=0;row<count;row++)
            {
                for(int i=0;i<count-row;i++)
                {
                    Vector3 p=origin+rise*row+side*i;
                    int seed=2*(i+row*7);
                    Pane(p,p+rise,p+side,n,seed,a.y);
                    if(i+row+1<count)
                        Pane(p+rise,p+rise+side,p+side,n,seed+1,a.y);
                }
            }
            for(int j=1;j<count;j++)
            {
                float t=(float)j/count;
                Vector3 p=Vector3.Lerp(a,tip,t),q=Vector3.Lerp(c,tip,t);
                Beam(p,q,n,0.139f,Steel,0.064f);
                if (distance) continue;
                Beam(p,Vector3.Lerp(a,c,t),n,0.074f,Aluminium,0.10f);
                Beam(q,Vector3.Lerp(c,a,t),n,0.069f,Aluminium,0.08f);
            }
        }


        // Separate equipment penthouses by the district row and the actual
        // storey of the main roof. A podium or a lower setback of the same
        // building must never get a second top. The towers with modelled
        // landmark crowns retain their authored roof.
        static bool Deck(Run w)
        {
            int floors;
            switch(w.id)
            {
                case 12: case 86: case 614: floors=36; break;
                case 222: floors=33; break;
                case 183: floors=35; break;
                case 216: case 89: floors=31; break;
                case 633: floors=37; break;
                case 320: floors=45; break;
                case 634: floors=34; break;
                case 827: floors=43; break;
                case 54: floors=32; break;
                case 257: floors=29; break;
                case 11: floors=26; break;
                case 590: floors=39; break;
                case 610: floors=32; break;
                default: return false;
            }
            return Mathf.Abs(w.height-floors)<0.42f && Mathf.Abs((w.top-w.datum)/w.floorH-w.height)<0.18f;
        }

        // The roof plan is reconstructed from the extremities of its own
        // wall runs. This works in tile-local and absolute skyline coordinates.
        // Only a few large buildings get this pass. Use the longest edge as
        // the survey axis, with a consistent sign on opposite sides.
        readonly Dictionary<int, Run> plans=new Dictionary<int, Run>();
        readonly Vector3[] lower=new Vector3[8], upper=new Vector3[8];
        Vector3 origin, across, back;
        float longSpan, shortSpan;
        void Roof(Run anchor)
        {
            int id=anchor.id;
            Vector3 u=anchor.along;
            if (u.x < -0.001f || (Mathf.Abs(u.x)<0.001f && u.z<0f)) u=-u;
            Vector3 v=Vector3.Cross(up,u);
            float a=0,b=0,c=0,d=0;int sides=0;
            foreach(var w in runs.Values)
            {
                if(w.id!=id || Mathf.Abs(w.top-anchor.top)>0.11f || !Deck(w))continue;
                sides++;
                for(int k=0;k<2;k++)
                {
                    Vector3 p=w.start-anchor.start+w.along*(w.width*k);
                    float x=Vector3.Dot(p,u),z=Vector3.Dot(p,v);
                    a=Mathf.Min(a,x); b=Mathf.Max(b,x);
                    c=Mathf.Min(c,z); d=Mathf.Max(d,z);
                }
            }
            if(sides<3 || b-a<9f || d-c<8.5f || b-a>95f || d-c>78f)return;
            origin=anchor.start+anchor.top*up+(a+b)*0.5f*u+(c+d)*0.5f*v;
            across=u; back=v;
            longSpan=(b-a)*0.5f;shortSpan=(d-c)*0.5f;
            float x0=longSpan,z0=shortSpan;
            if (id==222)
            {
                // Splayed corners and a vented, tapering bronze lantern.
                float x=0.76f*x0,z=0.76f*z0;
                Tier(0,0,x,z,-0.12f,3.2f,0.95f,0.46f,Steel,0.016f);
                Tier(0,0,x,z,3.08f,3.80f,1.01f,0.46f,Champagne,0.20f);
                Tier(0,0,x*.88f,z*.88f,3.60f,10.10f,.84f,.46f,Bronze,.09f);
                Tier(0,0,x*.755f,z*.755f,10.00f,10.75f,.98f,.46f,Champagne,.26f);
                Tier(0,0,x*.59f,z*.59f,10.56f,14.05f,.87f,.44f,Steel,.04f);
                Tier(0,0,x*.54f,z*.54f,13.90f,14.45f,.95f,.44f,Champagne,.15f);
                for(int i=0;i<8;i++)
                {
                    float ang=(i+.5f)*Mathf.PI*.25f;
                    float ax=x*.753f*Mathf.Cos(ang),az=z*.753f*Mathf.Sin(ang);
                    Tier(ax,az,.47f,.47f,3.45f,11.6f,.54f,.35f,Champagne,.23f);
                }
            }
            else if(id==12)
            {
                // Three asymmetric steps. The taller lift bank on the inside
                // is flanked by a shorter bank of screened mechanical rooms.
                Tier(0,0,x0*.82f,z0*.80f,-.10f,4.25f,.99f,.20f,Steel,.012f);
                Tier(0,0,x0*.83f,z0*.81f,4.12f,4.72f,.99f,.20f,Aluminium,.098f);
                Tier(-.15f*x0,0,x0*.595f,z0*.63f,4.53f,9.7f,1f,.24f,Steel,.015f);
                Tier(-.15f*x0,0,x0*.61f,z0*.65f,9.55f,10.15f,1f,.24f,Limestone,.13f);
                Tier(-.35f*x0,0,x0*.30f,z0*.48f,10f,15f,.96f,.27f,Steel,.031f);
                Tier(-.35f*x0,0,x0*.31f,z0*.49f,14.85f,15.48f,.97f,.27f,Aluminium,.17f);
                Grille(-.15f*x0,x0*.47f,z0*.63f,4.5f,10.65f,8,Aluminium,.12f);
                Grille(-.35f*x0,x0*.22f,z0*.48f,10f,15.68f,4,Aluminium,.17f);
            }
            else if (id==614 || id==183 || id==634)
            {
                // Recessed upper gallery and a hipped copper roof.
                float x=x0*.64f,z=z0*.65f,h=id==183?9.2f:6.3f;
                Tier(0,0,x,z,-.12f,3.1f,1f,.32f,Shadow,.025f);
                Tier(0,0,x*1.03f,z*1.03f,2.9f,3.6f,1f,.32f,Rose,.17f);
                Tier(0,0,x,z,3.54f,h+3.5f,.50f,.32f,Copper,.065f);
                Tier(0,0,x*.52f,z*.52f,h+3.32f,h+4.15f,.93f,.31f,Champagne,.11f);
                Grille(0,x*.66f,z,-.06f,3.48f,6,Limestone,.14f);
            }
            else
            {
                // Different banks, roofs and setbacks on neighbouring blocks.
                float x=x0*(.52f+.045f*(id%5)),z=z0*.56f;
                float h=3.4f+(id%6)*.87f;
                float off=(id%2==1?.14f:-.14f)*x0;
                var rim=id%3==0?Bronze:id%3==1?Aluminium:Limestone;
                Tier(off,0,x,z,-.10f,h,.98f,.18f,Steel,.012f);
                Tier(off,0,x+.22f,z+.22f,h-.20f,h+.36f,1f,.18f,rim,.085f);
                float towerX=off+x*(id%3==1?-.4f:.33f);
                if(id%3!=2)
                {
                    Tier(towerX,0,x*.40f,z*.73f,h+.25f,h+4.2f,.99f,.22f,Shadow,.029f);
                    Tier(towerX,0,x*.415f,z*.755f,h+4f,h+4.6f,1f,.22f,rim,.095f);
                }
                if (!distance || x>12f)
                    Grille(off,x*.80f,z,-.04f,h+.04f,Mathf.Clamp((int)(x/2.3f),3,10),rim,.062f);
            }
        }

        void Ring(Vector3[] points,Vector3 centre,float x,float z,float cut)
        {
            float d=Mathf.Min(x,z)*cut;
            Vector3 X=x*across,Z=z*back,A=(x-d)*across,B=(z-d)*back;
            points[0]=centre-A-Z; points[1]=centre+A-Z;
            points[2]=centre+X-B; points[3]=centre+X+B;
            points[4]=centre+A+Z; points[5]=centre-A+Z;
            points[6]=centre-X+B; points[7]=centre-X-B;
        }

        void Tier(float x,float z,float rx,float rz,float bottom,float top,float scale,float chamfer,Color32 tint,float light)
        {
            Vector3 centre=origin+across*x+back*z;
            Ring(lower,centre+up*bottom,rx,rz,chamfer);
            Ring(upper,centre+up*top,rx*scale,rz*scale,chamfer);
            for(int j=0;j<8;j++)
            {
                int k=(j+1)&7;
                Vector3 outwards=(lower[j]+lower[k])*.5f-centre;
                outwards.y=0f;
                Quad(lower[j],lower[k],upper[k],upper[j],outwards,tint,(j&1)==0?.92f:.74f,light);
            }
            Quad(upper[0],upper[1],upper[2],upper[3],up,tint,.62f,.016f*light);
            Quad(upper[0],upper[3],upper[4],upper[7],up,tint,.62f,.016f*light);
            Quad(upper[7],upper[4],upper[5],upper[6],up,tint,.62f,.016f*light);
        }

        void Grille(float x,float half,float z,float lo,float hi,int bars,Color32 tint,float light)
        {
            for(int side=-1;side<=1;side+=2)
            {
                Run w=new Run{start=origin-up*origin.y+back*(side*z),along=across,normal=back*side,top=origin.y+hi};
                for(int k=0;k<=bars;k++){
                    float m=x+half*(2f*k/bars-1f);
                    Extrude(w,m-.17f,m+.17f,origin.y+lo,origin.y+hi,-.29f,.31f,tint,light);
                }
                if(!distance)
                    for(int i=1;i<=4;i++)
                    {
                        float y=origin.y+Mathf.Lerp(lo,hi,i*.19f);
                        Extrude(w,x-half,x+half,y,y+.11f,-.21f,.16f,Steel,light*.35f);
                    }
            }
        }

        void Profile(Run w)
        {
            float width=w.width, y=w.top, f=w.floorH;
            float bottom=Mathf.Max(w.bottom+0.22f,w.datum+f*2.3f);
            if (y-bottom < 4f) return;
            int id=w.id;
            bool named=id<=9, ribbon=id==2||id==7||id==8||id==9;
            bool pearl=id==1||id==3, rose=id==6;
            bool glass=w.column<3;
            bool edgeCap = Mathf.Abs((y-w.datum)/f - w.height)<0.18f;
            // Identify the two prominent neighbours by wall type and floor count as
            // well as district row. A changed map must not put their caps on a house.
            bool inset=id==12 && w.column==1 && Mathf.Abs(w.height-36f)<0.25f;
            bool lantern=id==222 && w.column==0 && Mathf.Abs(w.height-33f)<0.25f;
            bool main=named||inset||lantern;
            var face=pearl||id==4?Limestone:rose?Rose:id==5?Copper:glass?Aluminium:Bronze;
            var spine=rose?Champagne:id==1?Limestone:id==7?Copper:glass?Steel:face;
            float dep=pearl?0.93f:ribbon?0.84f:0.70f;

            if (width>8f && y-bottom>10f)
            {
                // Tapered outer piers, with a rubbed edge and a shadow reveal.
                // Leave short chamfers and the corners of curved elevations alone.
                float corner=main?Mathf.Min(width*0.066f,pearl?1.50f:1.02f):0.51f;
                for (int end=0;end<2;end++)
                {
                    float at=end==0?0.055f:width-corner-0.055f;
                    float stop=y-(edgeCap?0.48f:0.085f);
                    Extrude(w,at,at+corner,bottom,stop,-0.038f,dep,spine,0f,true);
                    if (main && !distance)
                    {
                        float lip=at+(end==0?0.16f:0.66f)*corner;
                        Extrude(w,lip,lip+corner*0.16f,bottom+0.14f,stop-0.16f,dep-0.023f,dep+0.115f,face);
                    }
                }
                if (!ribbon && (main || width>21f && w.height>20f))
                {
                    float bay=(id==1||id==3||rose)?15.2f:id==5?22.8f:19.2f;
                    int bays=Mathf.Max(2,Mathf.RoundToInt(width/bay>2.5f?Mathf.Round(width/bay)*8f:width*8f/bay));
                    int every=pearl?4:id==4||id==5?6:rose?4:inset?5:8;
                    float half=pearl?0.47f:rose?0.42f:main?0.34f:0.245f;
                    for (int k=every;k<=bays-every/2;k+=every)
                    {
                        float x=width*k/bays;
                        if (x<corner+half+0.35f || x>width-corner-half-0.35f) continue;
                        float depth=dep-0.06f;
                        Extrude(w,x-half,x+half,bottom+0.10f,y-0.64f,-0.04f,depth,spine,0f,true);
                        if (!distance && main)
                            Extrude(w,x-half*0.38f,x+half*0.38f,bottom+0.23f,y-0.80f,depth-0.005f,depth+0.093f,face);
                        if (edgeCap && main && y-bottom>23f)
                            Extrude(w,x-half*1.29f,x+half*1.29f,y-5.75f,y-0.36f,depth-0.11f,depth+0.17f,
                                    face,pearl?0.072f:0.028f,true);
                    }
                }
                // Mechanical storeys physically recess behind a projecting upper lip.
                int cadence=ribbon?6:pearl?14:main?11:13+id%4;
                for (int j=cadence;j<w.height-2;j+=cadence)
                {
                    float at=w.datum+j*f;
                    if(at<bottom+2f || at>y-4f) continue;
                    float dw=ribbon?1.08f:0.48f;
                    Extrude(w,0.12f,width-0.12f,at-0.34f,at+0.18f,-0.025f,dw,glass?Steel:Bronze);
                    if (!distance && main)
                        Extrude(w,0.16f,width-0.16f,at+0.09f,at+0.28f,dw-0.04f,dw+0.13f,face);
                }
            }
            // The stepped shafts carry the corner fins up to three different
            // heights. Each is seated on the wall, clear of the pavement.
            if (width>17f && edgeCap && y-bottom>47f && (pearl || rose || inset || lantern || id==614))
            {
                float start=bottom+(y-bottom)*.46f;
                for(int k=0;k<2;k++)
                {
                    float cx=k==0?0:width,sgn=k==0?1:-1;
                    int levels=pearl||rose?3:2;
                    for(int j=0;j<levels;j++)
                    {
                        float m=cx+sgn*(.58f+j*.72f);
                        float top=y-.08f-(j==0?0:j==1?f*2.08f:f*4.32f);
                        float foot=start+f*j;
                        if(top-foot<4f)continue;
                        float thick=dep+.88f-.28f*j;
                        Extrude(w,m-.36f,m+.36f,foot,top,-.05f,thick,spine,0f,true);
                        Extrude(w,m-.38f,m+.38f,top-.52f,top+.05f,thick-.22f,thick+.14f,face,.10f);
                        if(!distance)
                            Extrude(w,m-.1f,m+.1f,top-5.6f,top-.5f,thick-.05f,thick+.12f,face,.04f);
                    }
                }
            }
            if (!edgeCap) return;
            // Coping, recessed service vents, changes of depth at the roofline.
            float light=id==1?0.12f:id==3?0.082f:rose?0.063f:main?0.036f:0.009f;
            Extrude(w,0.02f,width-0.02f,y-1.68f,y-0.47f,-0.06f,0.32f,Shadow);
            Extrude(w,0.01f,width-0.01f,y-0.50f,y+0.18f,-0.37f,dep+0.16f,face,light);
            if (!distance && main)
            {
                for (int j=0;j<3;j++)
                {
                    float a=y-1.52f+0.337f*j;
                    Extrude(w,0.18f,width-0.18f,a,a+0.079f,0.30f,0.47f,Steel);
                }
            }
            if (width<10f) return;
            // Selected roofs are built once per plan after the wall pass.
            if (!Deck(w) && !named && width>16f && w.height>19f)
            {
                // Break up large, blank roof planes with screened plant. Omit
                // narrow returns and use different setbacks on neighbouring blocks.
                float h=1.65f+0.42f*(id%5);
                float l=width*(0.13f+0.07f*(id%4));
                float r=width*(0.84f-0.065f*(id%3));
                Extrude(w,l,r,y-0.09f,y+h,-3.65f,-1.3f,Steel);
                Extrude(w,l-0.09f,r+0.09f,y+h-0.24f,y+h+0.08f,-3.76f,-1.18f,face);
            }
        }
    }
}
