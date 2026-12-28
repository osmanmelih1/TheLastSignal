// THE LAST SIGNAL - Awakening technical basement (same surface functions as the Silent Hospital, own copy): own copy of the TLS/Surface functions (delivery D3 stays untouched) + years of neglect: paint that flakes in layers, tide lines, runs, scuffs, worn edges.
// Vertex colour G on furniture = edge of a part (worn laminate, bare metal); on walls and floors = moss / wet.
// walls, roofs, containers, kerbs: a tiling or unique base texture + paint colour + rising damp, streaks, moss, dust, peeled paint. URP 17.3.
// Vertex colour: R = extra dirt / streak mask (under sills, joints), G = extra moss, B = occlusion (1 = open), A = random value per part (tone, tile offset)
#ifndef TLS_PLANT_SURFACE_INCLUDED
#define TLS_PLANT_SURFACE_INCLUDED
#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

TEXTURE2D(_BaseH); SAMPLER(sampler_BaseH); TEXTURE2D(_BaseN);
TEXTURE2D(_UnderH); TEXTURE2D(_UnderN);
TEXTURE2D(_MossH); TEXTURE2D(_MossN);
TEXTURE2D(_Noise); SAMPLER(sampler_Noise);

TEXTURE2D(_AgeMap);

CBUFFER_START(UnityPerMaterial)
half4 _BaseTint, _TintB, _UnderTint, _MossTint, _DirtColor, _DustColor, _RustColor;
float _BaseTile, _UnderTile, _MossTile;
half _BaseNormal, _BaseSmooth, _Metallic, _TintVar, _TintMask;
half _Peel, _PeelScale, _PeelSharp, _UnderMetal;
half _Dirt, _DirtHeight, _Streak, _Moss, _MossTop, _Dust, _Rust, _Macro, _MossSharp;
float _GroundY, _AmbientScale;
float4 _PeelAxis;      // x, y: noise stretch along the wall / upwards (or along the part), z: board height in m (0 = no boards), w: 1 = use the part's own uv
half _MossVar, _ChipArea;
half _RandomOffset, _TriPlanar;
float4 _BaseMap_ST;
half4 _BaseColor;
half _Cutoff;
float _Sway;
half4 _OldTint, _EdgeTint, _StainColor; float _AgeTile; half _Age, _AgeDamage, _Old, _Stain, _Run, _Scuff, _Edge, _Hand;
half _Wet, _Oil, _Bounce, _Haze; float _WallUV;         // 1 = wall pieces share one continuous mapping along the wall (no repeat and no seam from piece to piece)
CBUFFER_END

struct Attributes
{
    float4 positionOS : POSITION;
    float3 normalOS : NORMAL;
    float4 tangentOS : TANGENT;
    float2 uv : TEXCOORD0;
    half4 color : COLOR;
    UNITY_VERTEX_INPUT_INSTANCE_ID
};
struct Varyings
{
    float4 positionCS : SV_POSITION;
    float3 positionWS : TEXCOORD0;
    half3 normalWS : TEXCOORD1;
    half4 tangentWS : TEXCOORD2;
    half4 color : TEXCOORD3;
    float3 uv : TEXCOORD4;      // z = height above the object's own origin
    half fogFactor : TEXCOORD5;
    UNITY_VERTEX_INPUT_INSTANCE_ID
    UNITY_VERTEX_OUTPUT_STEREO
};

Varyings SurfVertex(Attributes v)
{
    Varyings o = (Varyings)0;
    UNITY_SETUP_INSTANCE_ID(v);
    UNITY_TRANSFER_INSTANCE_ID(v, o);
    UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
    o.positionWS = TransformObjectToWorld(v.positionOS.xyz);
    o.positionCS = TransformWorldToHClip(o.positionWS);
    o.normalWS = TransformObjectToWorldNormal(v.normalOS);
    o.tangentWS = half4(TransformObjectToWorldDir(v.tangentOS.xyz), v.tangentOS.w * GetOddNegativeScale());
    o.color = v.color;
    float3 org = TransformObjectToWorld(float3(0, 0, 0));
    o.uv = float3(v.uv + floor(v.color.a * 7.0) * float2(0.37, 0.61) * _RandomOffset, (o.positionWS.y < 3.96 ? max(o.positionWS.y, 0.0) : frac(o.positionWS.y * 0.25 + 0.0025) * 4.0) - _GroundY);
    if (_WallUV > 0.5 && abs(o.normalWS.y) < 0.5) { float2 n = normalize(o.normalWS.xz), q = round(n * 4.0) * 0.25; o.uv.xy = float2(n.x * o.positionWS.z - n.y * o.positionWS.x + dot(q, float2(1.73, 2.91)), o.uv.z + dot(q, float2(0.83, 0.47))); }
    o.fogFactor = ComputeFogFactor(o.positionCS.z);
    return o;
}

void SurfSurface(Varyings i, out half3 albedo, out half3 normalWS, out half smooth, out half occ, out half metal)
{
    half3 N = normalize(i.normalWS), T = normalize(i.tangentWS.xyz), B = cross(N, T) * i.tangentWS.w;
    float2 uv = i.uv.xy / _BaseTile;
    half4 bh = SAMPLE_TEXTURE2D(_BaseH, sampler_BaseH, uv), bn = SAMPLE_TEXTURE2D(_BaseN, sampler_BaseH, uv);
    // wall-space coordinates for large noise: along the wall, up
    float3 an = abs(N); float3 p = i.positionWS;
    float2 w = an.y > 0.75 ? p.xz : (an.x > an.z ? p.zy : p.xy);
    half4 n1 = SAMPLE_TEXTURE2D(_Noise, sampler_Noise, w / 7.3 + i.color.a), n2 = SAMPLE_TEXTURE2D(_Noise, sampler_Noise, w / 1.9 + 0.37);
    half4 ns = SAMPLE_TEXTURE2D(_Noise, sampler_Noise, float2(w.x / 1.1, w.y / 13.0) + i.color.a * 3.1);
    half3 tint = lerp(_BaseTint.rgb, _TintB.rgb, saturate(i.color.a * _TintVar));
    half3 nt = half3((bn.rg * 2 - 1) * _BaseNormal, 1); half sm = bn.b * _BaseSmooth; half mt = _Metallic; half h = bh.a; half3 col = bh.rgb * tint;
    if (_TintMask > 0.5)
    {
        // painted steel: chips and scratches gather low down, at edges (vertex dirt) and in a few patches; elsewhere the paint is closed
        half pm = bn.a, hid = 1.0 - saturate((n1.g * 0.60 + n2.r * 0.45 + i.color.r * 0.95 + saturate(0.55 - i.uv.z) * 0.55 - (1.30 - _ChipArea)) * 4.0);
        half3 base = lerp(bh.rgb, half3(0.78, 0.78, 0.77), hid * (1.0 - pm * 0.55)); pm = lerp(pm, 1.0, hid); h = lerp(h, 0.55, hid); nt.xy *= 1.0 - hid * 0.75; sm = lerp(sm, 0.45 * _BaseSmooth, hid * (1.0 - bn.a));
        col = base * lerp(half3(0.64, 0.58, 0.54), tint, pm);
    }
    half ao = _TintMask > 0.5 ? 1.0 : bn.a;
    // ---- age map: R order of flaking, G damp field, B runs, A hand dirt
    float2 aw = lerp(w, i.uv.xy, _RandomOffset) / _AgeTile; aw.x += _RandomOffset * floor(i.color.a * 7.0) * 0.173; half4 ag = SAMPLE_TEXTURE2D(_AgeMap, sampler_BaseH, aw);
    float2 awb = float2(aw.y, -aw.x) * 0.41 + 0.23; half bsz = saturate((n1.a - 0.47) * 9.0);      // v1.3: large slow scales in some fields of the wall, small flakes in others
    half dmg = saturate(i.color.r), sideA = saturate(1.0 - an.y * 1.4), aged = saturate(_Age * 8.0);
    half amtA = 0, bared = 0;
    if (aged > 0.01)
    {
        half foot = saturate(1.0 - i.uv.z / 0.45);
        amtA = _Age * (0.35 + 1.3 * n1.g * n1.g) + _AgeDamage * dmg * dmg * (0.55 + 0.6 * n2.g) + foot * foot * _AgeDamage * 0.10 * sideA;
    }
#if defined(_UNDERLAYER)
    if (aged > 0.01)
    {
        // two coats: the newest one lets go first, the older colour below it holds longer, then the plaster
        float2 uu = i.uv.xy / _UnderTile; half4 uh = SAMPLE_TEXTURE2D(_UnderH, sampler_BaseH, uu), un = SAMPLE_TEXTURE2D(_UnderN, sampler_BaseH, uu);
        float2 px = float2(0.0022, 0) / _AgeTile; half r0 = ag.r, rb = SAMPLE_TEXTURE2D(_AgeMap, sampler_BaseH, awb).r; ag.r = lerp(r0, rb, bsz); half rx = lerp(SAMPLE_TEXTURE2D(_AgeMap, sampler_BaseH, aw + px.xy).r, SAMPLE_TEXTURE2D(_AgeMap, sampler_BaseH, awb + float2(0, -px.x)).r, bsz) - ag.r, ry = lerp(SAMPLE_TEXTURE2D(_AgeMap, sampler_BaseH, aw + px.yx).r, SAMPLE_TEXTURE2D(_AgeMap, sampler_BaseH, awb + float2(px.x, 0)).r, bsz) - ag.r;
        half ea = (amtA - ag.r) * 46.0, eb = (amtA - 0.075 - 0.10 * n1.b - ag.r) * 46.0, k1 = saturate(ea), k2 = saturate(eb); k1 = lerp(k2, k1, _Old * saturate(n1.b * 3.2 - 0.75));
        half3 oldc = _OldTint.rgb * bh.rgb * (0.86 + 0.22 * n2.r) * lerp(half3(1, 1, 1), half3(1.12, 1.0, 0.84), saturate(n1.r * 2.4 - 0.7));
        half lip1 = saturate(1.0 - abs(ea + 0.9) * 0.42) * step(0.004, amtA), sh1 = saturate(1.0 - abs(ea - 1.5) * 0.45), lip2 = saturate(1.0 - abs(eb + 0.7) * 0.5) * k1, sh2 = saturate(1.0 - abs(eb - 1.4) * 0.45);
        col = lerp(col, oldc, k1); half3 pl = lerp(uh.rgb, half3(0.50, 0.46, 0.40), 0.45) * _UnderTint.rgb; col = lerp(col, pl * (0.86 + 0.28 * n2.b), k2);
        col *= 1.0 - 0.42 * sh1 * k1; col *= 1.0 - 0.34 * sh2 * k2; col *= 1.0 + 0.10 * lip1 * (1.0 - k1);
        half2 gr = half2(rx, ry) * 22.0; gr = gr / max(1.0, length(gr)); nt.xy += gr * (lip1 * (1.0 - k1) * 0.85 + sh1 * k1 * 0.6 + lip2 * 0.35 + sh2 * k2 * 0.3);
        nt.xy = lerp(nt.xy, (un.rg * 2 - 1) * _BaseNormal + gr * sh2 * 0.4, k2 * 0.85); sm = lerp(sm, un.b * _BaseSmooth * 0.8, k2); sm = lerp(sm, sm * 0.7, k1); mt = lerp(mt, _UnderMetal, k2); ao = lerp(ao, un.a, k2) * (1.0 - 0.3 * sh1 * k1); bared = k2;
    }
    else
    {
    // peeled paint / broken plaster showing the layer below
    float2 uu = i.uv.xy / _UnderTile;
    half4 uh = SAMPLE_TEXTURE2D(_UnderH, sampler_BaseH, uu), un = SAMPLE_TEXTURE2D(_UnderN, sampler_BaseH, uu);
    float2 pw = lerp(w, i.uv.xy, _PeelAxis.w); float bi = _PeelAxis.z > 0.001 ? floor(i.uv.y / _PeelAxis.z) : 0.0; pw.x += frac(sin(bi * 12.9898 + i.color.a * 5.0) * 43758.5453) * 0.55 * step(0.001, _PeelAxis.z);
    float2 ps = pw / max(_PeelAxis.xy, 0.05);
    half4 np = SAMPLE_TEXTURE2D(_Noise, sampler_Noise, ps / _PeelScale + i.color.a * 1.7), nf = SAMPLE_TEXTURE2D(_Noise, sampler_Noise, ps / (_PeelScale * 0.21) + 0.61);
    half edge = (np.r * 0.46 + n2.g * 0.16 + nf.b * 0.26 + (1.0 - h) * 0.24) + i.color.r * 0.16 + saturate(0.25 - i.uv.z * 0.25) * 0.26 - (1.0 - _Peel);
    half pk = saturate(edge * _PeelSharp), rim = saturate(1.0 - abs(edge * _PeelSharp - 0.2) * 1.6);
    col = lerp(col, uh.rgb * _UnderTint.rgb, pk); col *= 1.0 - rim * 0.28 * step(0.01, edge + 0.03);
    nt = lerp(nt, half3((un.rg * 2 - 1) * _BaseNormal, 1), pk); sm = lerp(sm, un.b * _BaseSmooth, pk); mt = lerp(mt, _UnderMetal, pk); ao = lerp(ao, un.a, pk);
    }
#endif
    // worn edges of furniture, trims and frames
    half ek = saturate((i.color.g * (0.55 + 0.9 * n2.b) + dmg * 0.25 - ag.r * 0.55 - 0.12) * 5.0) * _Edge * step(0.02, i.color.g); col = lerp(col, _EdgeTint.rgb * (0.75 + 0.5 * h), ek); sm = lerp(sm, sm * 0.7, ek);
    // large tone changes: sun-bleached and darker areas
    col *= lerp(1.0, 0.70 + 0.62 * (n1.r * 0.55 + n2.b * 0.45), _Macro);
    if (aged > 0.01)
    {
        // damp: the wall is darker where water stood, with a brown line at each old water mark
        half wet = saturate(dmg * 1.15 + (n1.r - 0.62) * 1.1), sf = ag.g * 0.62 + wet * 0.72; half body = saturate((sf - 0.62) * 9.0);
        half t1 = saturate(1.0 - abs(sf - 0.625) * 70.0), t2 = saturate(1.0 - abs(sf - 0.76) * 80.0), t3 = saturate(1.0 - abs(sf - 0.90) * 60.0);
        half clean = 1.0 - 0.65 * bared; half line_ = clean * saturate(t1 * 0.75 + t2 * 0.5 + t3 * 0.55); half3 stc = _StainColor.rgb;
        col *= lerp(1.0, lerp(1.0, stc, 0.42), body * _Stain * clean); col *= lerp(1.0, stc * 0.92, line_ * _Stain * (0.45 + 0.55 * n2.g)); sm = lerp(sm, sm * 0.75, body * _Stain);
        // runs below sills, vents, ceilings; scuffs of trolleys on the lower wall; hand dirt between hip and shoulder
        half rn = saturate(ag.b * (0.20 + 1.55 * dmg + 0.35 * n1.b)) * _Run * sideA * clean; col *= lerp(1.0, half3(0.50, 0.42, 0.32), rn * 0.85); sm = lerp(sm, sm * 0.6, rn);
        half sc = SAMPLE_TEXTURE2D(_AgeMap, sampler_BaseH, float2(aw.y * 1.6, aw.x * 0.55) + 0.31).b * saturate(1.0 - abs(i.uv.z - 0.42) * 2.4) * _Scuff * sideA; col *= lerp(1.0, half3(0.34, 0.31, 0.28), saturate(sc * 1.5) * 0.75);
        half dg = SAMPLE_TEXTURE2D(_AgeMap, sampler_BaseH, float2(aw.y * 1.1 + aw.x * 0.12, aw.x * 0.42) + 0.17).b * saturate(N.y * 2.0 - 1.0) * _Scuff * saturate(n1.a * 1.6 - 0.2); col *= lerp(1.0, half3(0.40, 0.37, 0.33), saturate(dg * 1.4) * 0.6); sm = lerp(sm, sm * 0.6, dg);
        half hd = ag.a * saturate(0.45 + dmg + 0.7 * saturate(1.0 - abs(i.uv.z - 1.15) * 1.6) * sideA) * _Hand; col *= lerp(1.0, half3(0.60, 0.53, 0.43), hd * 0.7); sm = lerp(sm, sm * 0.65, hd);
    }
    // rust runs (metal) and dirt runs (all): start at vertex mask, fade downwards by vertical noise
    half run = saturate((ns.r * 0.7 + ns.g * 0.5 - 0.52) * 2.6), side = saturate(1.0 - an.y * 1.4);
    half rst = saturate((i.color.r * 1.25 + n1.g * 0.55 - 0.72) * 2.2 + (run * n1.b - 0.30) * 1.1) * _Rust;
    rst *= saturate(0.35 + (1.0 - h) * 0.9 + n2.r * 0.4);
    col = lerp(col, _RustColor.rgb * (0.45 + 1.1 * n2.g) , rst * 0.88); sm = lerp(sm, 0.12, rst); mt *= 1.0 - rst;
    half str = saturate(run * (0.30 + i.color.r * 1.5)) * _Streak * side * lerp(1.0, 0.3, aged);
    col = lerp(col, col * _DirtColor.rgb * 1.5, str * 0.85); sm = lerp(sm, sm * 0.6, str);
    // rising dirt from the ground: ragged border, darker and rougher
    half g = saturate(1.0 - i.uv.z / max(_DirtHeight * (0.45 + 1.1 * n1.a), 0.02)); g = g * g * (3 - 2 * g);
    half d = saturate(g * (0.65 + 0.7 * n2.r) + (1.0 - i.color.b) * 0.45 + i.color.r * 0.25 * n2.a) * _Dirt * (1.0 - 0.5 * bared);
    col = lerp(col, _DirtColor.rgb * (0.55 + 0.75 * h) * (0.75 + 0.5 * n2.b), d * 0.82); sm = lerp(sm, 0.10, d * 0.8); mt *= 1.0 - d;
    // dust / bird dirt / pollen on upward faces
    half up = saturate(N.y); half du = up * _Dust * saturate(0.35 + n2.g); col = lerp(col, _DustColor.rgb, du * 0.7); sm = lerp(sm, 0.08, du); mt *= 1.0 - du;
    N = normalize(nt.x * T + nt.y * B + nt.z * N);
#if defined(_MOSSLAYER)
    float2 mu = (an.y > 0.55 ? p.xz : w) / _MossTile;
    half4 mh = SAMPLE_TEXTURE2D(_MossH, sampler_BaseH, mu), mn = SAMPLE_TEXTURE2D(_MossN, sampler_BaseH, mu);
    half amt = _Moss * (saturate(up * 1.4 - 0.2) * _MossTop + i.color.g * 1.2 * (1.0 - _Edge) + g * 0.55 + run * 0.15 * side);
    amt *= lerp(0.18, 1.0, smoothstep(1.8, 3.9, p.y));   // v1.5: no daylight below the ground floor, so hardly any moss
    half4 nm = SAMPLE_TEXTURE2D(_Noise, sampler_Noise, (an.y > 0.55 ? p.xz : w) / 0.62 + 0.13);
    half mk = saturate((amt * (0.30 + 1.25 * n1.g) + (mh.a - 0.5) * 0.55 - (h - 0.5) * 0.75 + (n2.a - 0.5) * 0.75 + (nm.r - 0.5) * 0.55 - 0.46) * _MossSharp) * saturate(amt * 6.0) * lerp(1.0, 0.45, aged);
    half3 mc = mh.rgb * _MossTint.rgb * (0.70 + 0.55 * n2.b); mc = lerp(mc, mc * half3(1.45, 1.08, 0.62), saturate(n1.b * 1.5 - 0.35) * _MossVar);
    col = lerp(col, mc, mk); sm = lerp(sm, 0.12, mk); mt *= 1.0 - mk; ao = lerp(ao, mn.a, mk);
    N = normalize(N + (mn.r * 2 - 1) * T * mk * 0.8 + (mn.g * 2 - 1) * B * mk * 0.8);
#endif
    albedo = col; normalWS = N; smooth = min(saturate(sm), 0.82); occ = ao * lerp(0.45, 1.0, i.color.b); metal = saturate(mt);
}

// standing water and oil on floors: world noise plus the vertex mask G (drains, leaks, under machines)
void PlantWet(float3 p, half4 vc, half flat_, inout half3 col, inout half3 n, inout half sm, inout half occ, inout half metal)
{
    half4 a = SAMPLE_TEXTURE2D(_Noise, sampler_Noise, p.xz / 9.7 + 0.19), b = SAMPLE_TEXTURE2D(_Noise, sampler_Noise, p.xz / 2.3), c = SAMPLE_TEXTURE2D(_Noise, sampler_Noise, p.xz / 0.71);
    half f = a.r * 0.62 + b.g * 0.28 + c.b * 0.10 + vc.g * 0.42;
    half damp = saturate((f - (0.80 - _Wet * 0.42)) * 5.0) * flat_ * step(0.001, _Wet), pud = saturate((f - (0.90 - _Wet * 0.40)) * 16.0) * flat_ * step(0.001, _Wet);
    col *= lerp(1.0, 0.56, damp); sm = lerp(sm, max(sm, 0.50), damp); sm = lerp(sm, 0.93, pud); n = normalize(lerp(n, half3(0, 1, 0), pud * 0.93)); metal *= 1.0 - pud; occ = lerp(occ, 1.0, pud * 0.3);
    half o = saturate((a.g * 0.55 + b.r * 0.30 + c.g * 0.15 + vc.r * 0.55 - (0.98 - _Oil * 0.36)) * 7.0) * flat_ * step(0.001, _Oil);
    col = lerp(col, half3(0.017, 0.015, 0.013), o * 0.86); sm = lerp(sm, max(sm, 0.62), o);
}
#endif
