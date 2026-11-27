// GOLIATH brief 53, the art essentials: the cinematic grade and the motivated light, as globals every GOLIATH
// shader reads (Cinematic.cs sets them). The grade runs at the end of each fragment, so it costs no extra pass,
// no intermediate texture and no blit (URP post-processing on Quest 3 would cost a full-screen copy per eye).
#ifndef GOLIATH_GRADE_INCLUDED
#define GOLIATH_GRADE_INCLUDED

float4 _GoliathGrade;       // x strength (0 = off: the real room), y desaturation, z black crush, w split-tone strength
half4 _GoliathShadowTint;   // the cold shadows (multiplier, averages ~1)
half4 _GoliathHighTint;     // the warm highlights
half4 _GoliathFill;         // rgb the cool fill that replaces the flat ambient floor; a > 0.5 = on
float4 _GoliathPoolP[4];    // the nearest candle/lantern pools: xyz world position, w range (0 = unused)
float4 _GoliathPoolC[4];    // their colour x intensity (the flicker rides in it)

half3 GoliathGrade(half3 c)
{
    if (_GoliathGrade.x <= 0.0) return c;
    half3 s = saturate(c);
    half l = dot(s, half3(0.2126h, 0.7152h, 0.0722h));
    half3 g = lerp(s, l.xxx, (half)_GoliathGrade.y);              // slight desaturation
    g = saturate((g - (half)_GoliathGrade.z) / (1.0h - (half)_GoliathGrade.z)); // crushed blacks
    g = lerp(g, g * g * (3.0h - 2.0h * g), 0.35h);                 // a gentle S: contrast in the mids
    half lg = dot(g, half3(0.2126h, 0.7152h, 0.0722h));
    half3 tint = lerp(_GoliathShadowTint.rgb, _GoliathHighTint.rgb, smoothstep(0.08h, 0.55h, lg));
    g *= lerp(half3(1.0h, 1.0h, 1.0h), tint, (half)_GoliathGrade.w); // cold shadows, warm highlights
    return lerp(c, g, (half)_GoliathGrade.x);
}

// The candle pools on a lit surface: a wrapped lambert with a deep (cubic) falloff, so flesh outside a pool falls
// into the dark and a ghost walking between candles comes and goes.
half3 GoliathPools(float3 wp, half3 n)
{
    half3 acc = half3(0.0h, 0.0h, 0.0h);
    [unroll] for (int k = 0; k < 4; k++)
    {
        float r = _GoliathPoolP[k].w;
        float3 d = _GoliathPoolP[k].xyz - wp;
        float dist = length(d) + 1e-4;
        half t = (half)saturate(1.0 - dist / max(r, 1e-3));
        half lam = saturate(dot(n, (half3)(d / dist)) * 0.7h + 0.3h);
        acc += (half3)_GoliathPoolC[k].rgb * (t * t * t * lam) * (r > 0.0 ? 1.0h : 0.0h);
    }
    return acc;
}
#endif
