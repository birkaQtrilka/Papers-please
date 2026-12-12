#ifndef PAPER_CRUMPLE_INCLUDED
#define PAPER_CRUMPLE_INCLUDED

float Hash31(float3 p)
{
    p = frac(p * 0.1031);
    p += dot(p, p.zyx + 31.32);
    return frac((p.x + p.y) * p.z);
}

float Noise3(float3 x)
{
    float3 i = floor(x), f = frac(x);
    f = f * f * (3.0 - 2.0 * f);
    return lerp(
        lerp(lerp(Hash31(i),                 Hash31(i + float3(1,0,0)), f.x),
             lerp(Hash31(i + float3(0,1,0)), Hash31(i + float3(1,1,0)), f.x), f.y),
        lerp(lerp(Hash31(i + float3(0,0,1)), Hash31(i + float3(1,0,1)), f.x),
             lerp(Hash31(i + float3(0,1,1)), Hash31(i + float3(1,1,1)), f.x), f.y),
        f.z);
}

// Ridged fBm: sharp creases
float Ridged(float3 p)
{
    float a = 0, amp = 0.5;
    for (int i = 0; i < 3; i++)
    {
        a += amp * (1.0 - abs(Noise3(p) * 2.0 - 1.0));
        p *= 2.03; amp *= 0.5;
    }
    return a; // ~0..0.9
}

void Crumple_float(float3 pos, float2 uv, float t, float radius,
                   float wrinkle, float seed,
                   out float3 outPos, out float crease)
{
    float2 d = (uv - 0.5) * 2.0;                  // -1..1
    float r = saturate(length(d) * 0.7071);       // 0 at center, 1 at corners
    float theta = r * 3.14159265;                 // pole-to-pole
    float phi = (d.x == 0.0 && d.y == 0.0) ? 0.0 : atan2(d.y, d.x);

    float3 dir = float3(sin(theta) * cos(phi), sin(theta) * sin(phi), -cos(theta));
    crease = Ridged(dir * 1.6 + seed);

    // Phase 1: wrinkle + shrink the flat sheet
    float t1 = smoothstep(0.0, 0.6, t);
    float3 flatP = pos;
    flatP.xy *= lerp(1.0, 0.55, t1);
    flatP.z  += (crease - 0.4) * wrinkle * t1;

    // Phase 2: wrap into a lumpy ball
    float t2 = smoothstep(0.4, 1.0, t);
    float3 ball = dir * radius * (0.65 + 0.7 * crease);

    outPos = lerp(flatP, ball, t2);
}

#endif