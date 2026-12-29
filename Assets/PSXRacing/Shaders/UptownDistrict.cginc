// THE UPTOWN WALLS' GLASS (uptown-1224, by Codex): included by PSX/Lit's facade variants on a PC only. A pane mirrors up to eight
// neighbours, each a box (_UptownMass, City/UptownFacades.cs Massing: heights in metres from the building's foot), traced: no
// second camera and no read of the picture.
Texture2D<float4> _UptownMass;
// how far off a wall still mirrors its neighbours (faded over the last third): past it a pane is a few pixels
#define CLT_MIRROR_M 330.0
// an incandescent or warm white tube room seen through glass (linear); the cold one is the game's own FAC_WIN_TUBE
#define CLT_WARM float3(1.0,0.60,0.30)
// (column 3, the tan brick apartment block, keeps its own wall: seen beside it on 12-25 the new one was flat and blurred)
static const float CLT_COL[16] = {10,2,5,0,12,13,14,0,15,16,17,18,19,20,21,22};   // (13: the wide loft window; its first new art hung bulging drapes across 8 m of glass and nobody wears that: CLT_NEW)
// WHO WEARS THE NEW ART (1): looked at beside today's wall in the game, 30 m, noon, 12-25; the rest keep today's art under the new
// glass and light. Glass 0 to 2 yes (a checkerboard before), 10 pink brick, 12 red; the tan 9 and 14 no (at 10 m mustard, and 14's bricks like
// scales along the wall); granite 5 and precast 6
// lose their frames in the new art, 4, 8, 11 and 15 are no better.
static const float CLT_BASE_K = 0.50;     // how much of the street lamps' light a modelled stone ground floor keeps at night (with all of it the pale stone was the brightest thing on a dark block)
static const float CLT_STONE_K = 0.40;   // how much of a pale stone base's tint above 0.80 is kept
static const float CLT_NEW[16] = {1,1,1,0,0,0,0,0,0,0,1,0,1,0,0,0};
// (uptown4 12-29) ...and the four columns Codex drew again for R4: tan brick 9, brick flats 11, lofts 13, the brown block 14. They lie in the
// wall arrays' slices nobody wore (tools/uptown_kit_r4.py; _UptownR4 0: an older kit, today's walls), HD tier only.
static const float CLT_R4[16] = {0,0,0,0,0,0,0,0,0,1,0,1,0,1,1,0};
// the nine towers by number: the glass ones 2, 4, 5 and 7; the stone ones keep today's (6 and 8: not seen yet)
static const float UPTOWN_NEW[10] = {0,0,1,0,1,1,0,1,0,0};
// the upright ribs of towers 1, 3, 4, 5 and 6 as CityMeshes.UptownTrim.cs builds them: every how many bays, half width and depth (metres), the art's repeat (metres)
static const float RIB_STEP[7] = {0,2,0,1,3,3,2}, RIB_HALF[7] = {0,0.31,0,0.11,0.40,0.11,0.22}, RIB_DEEP[7] = {0,0.64,0,0.53,0.40,0.53,0.40};
static const float RIB_REP_M[7] = {1,15.2,1,15.2,19.2,22.8,15.2};
float CltHash(float2 p)
{
    float3 q = frac(float3(p.xyx)*float3(0.1031,0.11369,0.13787));
    q += dot(q,q.yzx+19.19);
    return frac((q.x+q.y)*q.z);
}
float3 CltMirror(float3 src, float host, float2 pos, float y, float3 ray,
                 float eye, float day, float active, float share)   // (share: 1 = a coated curtain wall; a plain window mirrors its street far less)
{
    float hit = 325.0, u = 0.0, v = 0.0, sun = 0.0, key = 0.0;
    // Box k stands in direction k of eight, seen from the building's middle (UptownFacades.Massing): a ray meets the one in its own direction or
    // a neighbor of it, so three of the eight are enough (8: all of them, as it was).
    int many = (int)_UptownBoxes, first = (int)round(atan2(ray.z,ray.x)*(8.0/6.2831853))+15;
    [loop] for(int k=0;k<many;k++)
    {
        int at = ((first+k)&7)*2;
        float4 box = _UptownMass.Load(int3(at,(int)host,0));
        if (box.z < 1.0) continue;
        float4 axis = _UptownMass.Load(int3(at+1,(int)host,0));
        float2 a = axis.xy, b = float2(-a.y,a.x), delta = box.xy-pos;
        float2 o = float2(dot(a,delta),dot(b,delta));
        float2 r = float2(dot(a,ray.xz),dot(b,ray.xz));
        float2 ir = (step(0.0,r)*2.0-1.0)/max(abs(r),0.0001);
        float2 f = o*ir, e = abs(ir)*axis.zw;
        float2 nearT = f-e, farT = f+e;
        float t = max(nearT.x,nearT.y);
        float z = y+t*ray.y;
        if (t<1.5 || t>=hit || t>min(farT.x,farT.y) || z<0.0 || z>box.z) continue;
        hit=t;
        bool along = nearT.x>nearT.y;
        u = (along ? r.y*t-o.y : r.x*t-o.x)/2.7;
        v = z/3.75;
        float2 normal = along ? -sign(r.x)*a : -sign(r.y)*b;
        sun = saturate(0.48+dot(normal,float2(-0.43,0.34)));
        key = CltHash(floor(box.xy));
    }
    if (hit>=325.0) return src;
    float fade = 1.0-smoothstep(100.0,400.0,eye+hit);
    float2 grid = abs(frac(float2(u,v))-0.5);
    float pier = smoothstep(0.32,0.47,max(grid.x,grid.y));
    float room = CltHash(float2(floor(u*0.45),floor(v))+key*31.0);
    float3 stone = lerp(float3(0.40,0.52,0.60),float3(0.81,0.67,0.50),key);
    float3 blue = lerp(float3(0.12,0.20,0.29),float3(0.24,0.37,0.42),key);   // (its own glass has the sky in it: mirrored in the 05:58 sheets it was near black)
    float3 face = lerp(blue,stone,lerp(0.28,pier,fade))*(0.07+0.29*sun);
    face *= 0.72+0.48*room*fade;
    float3 reflection = face*day+float3(0.0026,0.0029,0.0036)*(1.0-day);
    reflection += (1.0-day)*active*step(0.80,room)*(1.0-pier)*fade*
        lerp(float3(0.038,0.042,0.030),float3(0.066,0.040,0.021),frac(key*7.0));
    return lerp(src,reflection,share*(0.64-0.16*smoothstep(120.0,300.0,eye))*(1.0-smoothstep(CLT_MIRROR_M*0.66,CLT_MIRROR_M,eye)));
}
float3 CltPane(float3 col,float host,float2 bay,float2 fp,float h,float day,float face)
{
    float2 cell=frac(bay);
    float nearK=1.0-smoothstep(0.08,0.42,max(fp.x,fp.y));
    float suite=CltHash(floor(bay/float2(2.0,1.0))+float2(host*7.0,face));
    float tilt=CltHash(floor(bay)+host);
    float finish=CltHash(float2(host,18.7));
    float3 tint=lerp(float3(0.76,0.97,1.09),float3(1.11,0.98,0.86),finish);
    if(host==5) tint=float3(0.52,1.08,1.22);
    if(host==2) tint=float3(0.74,0.96,1.23);
    if(host==6) tint=float3(1.19,0.88,0.76);
    if(host==7) tint=float3(0.66,1.12,1.05);
    float slat=smoothstep(0.27,0.29,suite)*(1.0-smoothstep(0.34,0.36,suite));   // (uptown-1224: a fifth of all panes had a tan blind down, confetti on a glass wall; now one in twelve, and gray)
    float shade=slat*smoothstep(0.18+0.47*tilt,0.22+0.47*tilt,cell.y);
    float seal=1.0-smoothstep(0.012,0.045+fp.x,min(cell.x,1.0-cell.x));
    float head=1.0-smoothstep(0.01,0.045+fp.y,abs(cell.y-0.79));
    float stain=CltHash(float2(floor(bay.x*11.0),floor(h*0.11)));
    float run=pow(1.0-cell.y,3.0)*stain;
    col*=tint*(1.09+nearK*(0.35*(tilt-0.5)+0.29*(suite-0.5)-0.26*run));
    col=lerp(col,float3(0.150,0.150,0.142)*day+0.004,shade*nearK*0.50);
    col*=1.0-nearK*(0.54*seal+0.27*head);
    col+=day*nearK*(0.012*run+0.023*head+0.006*seal);
    return col;
}

// Uptown tower finishes. All periods are locked to the mesh's window bays,
// storeys or joint layout. Convolve each repeated edge with the pixel footprint.
float CltJoint(float p, float w, float fp)
{
    float d=abs(frac(p+0.5)-0.5);
    float kernelWidth=max(0.001,fp*0.52);
    float coverage=saturate((w+kernelWidth-d)/(2*kernelWidth))-saturate((kernelWidth-w-d)/(2*kernelWidth));
    return lerp(coverage,2.0*w,smoothstep(0.45,0.95,fp));
}

float3 CltEnvelope(float3 src, float3 normal, float3 eye, float host, float tower, float col,
                   float2 grid, float2 fp, float2 ends, float wallPx, float top, float pane, float day)
{
    float x=grid.x,y=grid.y;
    float detail=1.0-smoothstep(0.22,0.74,max(fp.x,fp.y));
    float id=CltHash(float2(host,19.67));
    float group=CltHash(float2(floor(y*0.125),host*11.3));
    float floorSeed=CltHash(float2(floor(y),host*3.7));
    float tile=CltHash(floor(grid)+host*2.4);
    float face=0.5+0.5*dot(normal.xz,float2(-0.80,0.60));
    float glancing=1.0-saturate(dot(eye,normal));
    float rim=glancing*glancing;
    float stone=step(3.5,col);
    float ribbon=(tower==2 || tower==7 || tower==8 || tower==9) ? 1.0 : 0.0;
    float rose=(tower==6) ? 1.0 : 0.0;
    float pearl=(tower==1 || tower==3) ? 1.0 : 0.0;
    float vFrame=CltJoint(x,lerp(0.036,0.088,stone),fp.x);
    float seal=CltJoint(x,0.012,fp.x);
    float edge=CltJoint(y,lerp(0.078,0.123,ribbon),fp.y);
    float sill=CltJoint(y-0.087,0.017,fp.y);
    float topShadow=CltJoint(y+0.127,0.045,fp.y);
    float mull=CltJoint(x*2.0,0.014,fp.x*2.0);
    float margin=min(ends.x,ends.y);
    float corner=1.0-smoothstep(0.37-wallPx,0.81+wallPx,margin);
    float corners=1.0-smoothstep(0.08-wallPx,0.18+wallPx,margin);
    float pitch=lerp(3.0,2.0,pearl);
    float pilaster=CltJoint(x/pitch,(0.061+0.065*pearl)/pitch,fp.x/pitch)*(1.0-0.80*ribbon);
    float ribShadow=CltJoint((x-0.145)/pitch,0.068/pitch,fp.x/pitch)*(1.0-0.75*ribbon);
    float spandrel=CltJoint(y+0.034,0.165,fp.y);
    float glass=saturate(lerp(max(pane,1.0-spandrel),pane,stone));
    float3 metal=lerp(float3(0.52,0.60,0.69),float3(0.92,0.82,0.65),id);
    metal=lerp(metal,float3(1.0,0.65,0.51),rose);
    metal=lerp(metal,float3(0.93,0.89,0.79),pearl);
    float3 daylight=metal*(0.129+0.32*face);
    float3 moon=metal*(0.011+0.027*face+0.007*rim);
    float3 material=lerp(moon,daylight,day);
    // Vertical runs of slightly tilted low-e glass. Reflections travel with the
    // camera while differences between replacement panes stay put.
    float3 r=reflect(-eye,normal);
    float slope=r.y+0.012*(tile-0.5)*detail;
    float horizon=smoothstep(-0.095,0.18,slope+0.055*r.x);
    float stripe=exp2(-abs(slope-0.094+0.078*r.z)*11.0);
    float sky=0.26+0.39*horizon+0.32*stripe+0.15*rim;
    float3 azure=lerp(float3(0.34,0.55,0.78),float3(0.28,0.53,0.57),id);
    azure=lerp(azure,float3(0.5,0.53,0.63),stone*0.75);
    float opposite=CltHash(float2(floor((r.x+1.83*r.z)*15.0),floor(host)));
    float neighbour=1.0-smoothstep(-0.18+0.23*opposite,-0.15+0.23*opposite,slope);
    sky*=1.0-0.41*neighbour*detail;
    float3 reflection=azure*(sky*(0.58+0.42*face)*lerp(0.043,0.36,day));
    float sheet=1.0+((tile-0.5)*0.41+(floorSeed-0.5)*0.23)*detail;
    float3 cladding=lerp(src*0.90+material*0.18,src*0.40+reflection*sheet,glass);
    cladding*=1.0-0.36*spandrel-0.37*topShadow;
    cladding=lerp(cladding,material*0.59,max(vFrame,edge)*0.67);
    cladding=lerp(cladding,material*0.92,max(corner,pilaster)*0.84);
    cladding*=1.0-0.39*ribShadow-0.36*seal-0.14*mull;
    cladding+=material*(sill*(0.28+0.33*ribbon)+corners*0.37);
    // Expansion joints, a recessed mechanical floor and varying screens at
    // the head of the wall. Never paint over the lit rooms.
    float soffit=1.0-smoothstep(0.58-fp.y,0.87+fp.y,abs(top-y-0.77));
    float vent=CltJoint(y*6.0,0.22,fp.y*6.0);
    float joint=CltJoint(y*2.0,0.014,fp.y*2.0);
    cladding*=1.0-0.31*joint*stone-0.32*soffit*vent;
    cladding+=material*(0.13+0.24*group)*soffit;
    return lerp(src,cladding,smoothstep(2.1,3.9,y)*lerp(0.89,0.64,day));
}

// The projected returns use the existing solid column for material response.
// UV1 carries finish, a per-face occlusion weight, and local floodlight exposure.
float3 CltReveal(float3 lit,float3 n,float3 v,float4 descriptor,float3 tint,float day)
{
    float3 base=0.67*tint;
    float incidence=saturate(dot(n,float3(-0.41,0.65,0.62))*0.52+0.49);
    float grazing=1.0-saturate(dot(n,v));
    float shine=0.17*grazing*grazing;
    float3 noon=base*(0.12+0.38*incidence+shine);
    float3 dark=base*(0.011+0.031*incidence+0.009*shine);
    float3 face=lerp(dark,noon,day)+lit*0.26;
    float3 wash=float3(1.0,0.65,0.29)*base*descriptor.w;
    return (face+wash*(1.0-day))*descriptor.y;
}
