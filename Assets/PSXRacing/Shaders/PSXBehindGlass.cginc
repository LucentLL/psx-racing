#ifndef PSX_BEHIND_GLASS_INCLUDED
#define PSX_BEHIND_GLASS_INCLUDED

// HE IS DRAWN THROUGH A PANE THAT IS NOT OPEN (12-31; PSX/BehindGlass and PSX/BehindGlassDepth, which must agree to the last bit). The shell's
// panes are paint with a depth of their own. That depth was stepped back for him first, one more drawing of the whole shell a car.
// Now his own depth, as thin as a hand, is laid just before the nearest pane his car can show to this eye: on the marked pixels his nearest part wins as
// before, and everything standing before the car still hides him. Then the panes get their own depth back: smoke before the glass is drawn later.
// Linear in clip space, so that no triangle bends.
#define PANE_SIDE  1.20   // how far from his seat the car's panes reach: to the other side,
#define PANE_AHEAD 1.35   // forward,
#define PANE_REAR  2.00   // and to the rear glass (m)
#define PANE_UP    0.30
#define HE_BEHIND  1.70   // what is drawn of the cabin lies no farther behind his seat than this

float4 PSXBeforeThePane(float4 pos)
{
    float3 mid = mul((float3x3)unity_ObjectToWorld, float3(0.0, 0.9, 0.0)) + (unity_ObjectToWorld._m03_m13_m23 - _WorldSpaceCameraPos), ahead = -UNITY_MATRIX_V[2].xyz;
    float3 f = float3(dot(ahead, normalize(unity_ObjectToWorld._m00_m10_m20)), dot(ahead, normalize(unity_ObjectToWorld._m01_m11_m21)), dot(ahead, normalize(unity_ObjectToWorld._m02_m12_m22)));
    float at = max(dot(mid, ahead), 0.3), to = max(at - (abs(f.x) * PANE_SIDE + abs(f.y) * PANE_UP + (f.z > 0.0 ? f.z * PANE_REAR : -f.z * PANE_AHEAD)) - 0.25, 0.12);
    float squeeze = min(1.0, 0.9 * (1.0 / to - 1.0 / (to + 0.2)) / (1.0 / at - 1.0 / (at + HE_BEHIND)));
    // the depth of a thing w metres away is p23 / w - p22
    float p22 = UNITY_MATRIX_P[2][2], p23 = UNITY_MATRIX_P[2][3];
    pos.z = (p23 / to - p22 - squeeze * (p23 / at - p22)) * pos.w + squeeze * pos.z;
    return pos;
}
#endif
