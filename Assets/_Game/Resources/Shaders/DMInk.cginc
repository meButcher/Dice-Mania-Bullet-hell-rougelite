// Shared helpers for the hand-drawn ("ink on paper") look. Original code for Dice Mania.
#ifndef DM_INK_INCLUDED
#define DM_INK_INCLUDED

#include "UnityCG.cginc"

// Set every frame by CampusView: xyz = hero position (y = chest height), w = 1 when the see-through cut-out is on.
float4 _PlayerPos;

static const float3 DM_INK = float3(0.17, 0.13, 0.11);
static const float3 DM_LIGHT = float3(-0.42, 0.85, -0.32);   // from the upper left, slightly toward the camera

float dmHash(float2 p)
{
    p = frac(p * float2(123.34, 456.21));
    p += dot(p, p + 45.32);
    return frac(p.x * p.y);
}

float dmNoise(float2 p)
{
    float2 i = floor(p), f = frac(p);
    float2 u = f * f * (3.0 - 2.0 * f);
    float a = dmHash(i), b = dmHash(i + float2(1, 0)), c = dmHash(i + float2(0, 1)), d = dmHash(i + float2(1, 1));
    return lerp(lerp(a, b, u.x), lerp(c, d, u.x), u.y);
}

// Dither threshold in 0..1 for a pixel position (interleaved gradient noise: even, no arrays needed on WebGL).
float dmBayer(float2 px)
{
    return frac(52.9829189 * frac(dot(floor(px), float2(0.06711056, 0.00583715))));
}

// Static scenery between the camera and the hero dissolves (ordered dither), so the hero is never hidden behind a
// building or a tree canopy.
void dmCutout(float3 wpos, float2 px)
{
    if (_PlayerPos.w < 0.5 || wpos.y < 0.3) return;
    float3 a = _WorldSpaceCameraPos, b = _PlayerPos.xyz;
    float3 ab = b - a;
    float t = saturate(dot(wpos - a, ab) / dot(ab, ab));
    if (t > 0.985) return;
    float d = length(wpos - (a + ab * t));
    float fade = 1.0 - smoothstep(1.3, 2.4, d);
    if (fade * 0.92 > dmBayer(px)) discard;
}

// Two-band cel shade with a cool shadow, plus pencil hatching in the shadow band. n = world normal, px = pixel coords.
float3 dmCel(float3 baseCol, float3 n, float2 px)
{
    float ndl = dot(n, normalize(DM_LIGHT));
    float aa = fwidth(ndl) * 1.5 + 0.02;
    float lit = smoothstep(0.05 - aa, 0.05 + aa, ndl);                // main terminator
    float deep = 1.0 - smoothstep(-0.45 - aa, -0.45 + aa, ndl);       // the darkest side
    float3 shadowCol = baseCol * float3(0.70, 0.72, 0.86);
    float3 c = lerp(shadowCol, baseCol * float3(1.03, 1.0, 0.95), lit);
    c = lerp(c, baseCol * float3(0.58, 0.58, 0.74), deep * 0.6);
    // Pencil hatching (screen-space diagonal strokes) only where it is in shadow.
    float h = abs(frac((px.x + px.y) / 6.0) - 0.5);
    float stroke = 1.0 - smoothstep(0.07, 0.15, h);
    c *= 1.0 - stroke * (1.0 - lit) * 0.16;
    // A soft top highlight sells the hand-painted volume.
    c += baseCol * smoothstep(0.75, 0.95, n.y) * 0.05;
    return c;
}

// Per-instance walk cycle (InstancedRenderSystem): x = phase (radians), y = stride amount 0..1.
// limb (mesh UV2): x = 0 body, 1 / 2 left / right leg, 3 / 4 left / right arm; y = pivot height (hip / shoulder).
// Legs swing forward and back about the hip, arms swing against the legs, and the whole body bobs and leans into
// the step. Models face +x in object space, so the swing is a rotation in the x-y plane.
float3 dmWalk(float3 v, float2 limb, float4 walk)
{
    float amt = walk.y;
    if (amt <= 0.001) return v;
    float ph = walk.x;
    int id = (int)(limb.x + 0.5);
    float ang = 0.0;
    if (id == 1) ang = sin(ph) * 0.62;
    else if (id == 2) ang = -sin(ph) * 0.62;
    else if (id == 3) ang = -sin(ph) * 0.55;
    else if (id == 4) ang = sin(ph) * 0.55;
    ang *= amt;
    if (id > 0)
    {
        float2 d = v.xy - float2(0.0, limb.y);
        float s = sin(ang), c = cos(ang);
        // Rotating the foot forward lifts it: positive angle swings the lower end toward +x.
        v.xy = float2(0.0, limb.y) + float2(d.x * c - d.y * s, d.x * s + d.y * c);
    }
    // Bob (twice per stride) and a slight forward lean that grows with height.
    float bob = abs(cos(ph)) * 0.045 * amt;
    float lean = 0.08 * amt * saturate(v.y + 0.5);
    v.y += bob;
    v.x += lean * 0.5;
    return v;
}

#endif
