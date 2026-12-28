// THE LAST SIGNAL - ground that is being reclaimed: base (asphalt / concrete), soil, moss and leaf litter blended by height, cracks, puddles. URP 17.3.
// Control: R soil, G moss / grass floor, B leaf litter, A wetness. Source: world-space control map (keyword off) or vertex colour (_CTRL_VERTEX).
#ifndef TLS_GROUND_INCLUDED
#define TLS_GROUND_INCLUDED
#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

TEXTURE2D(_BaseH); SAMPLER(sampler_BaseH); TEXTURE2D(_BaseN);
TEXTURE2D(_SoilH); TEXTURE2D(_SoilN);
TEXTURE2D(_MossH); TEXTURE2D(_MossN);
TEXTURE2D(_LeafH); TEXTURE2D(_LeafN);
TEXTURE2D(_Ctrl); SAMPLER(sampler_Ctrl);
TEXTURE2D(_Noise); SAMPLER(sampler_Noise);

CBUFFER_START(UnityPerMaterial)
float4 _CtrlRect;     // x0, z0, 1/sizeX, 1/sizeZ
half4 _BaseTint, _SoilTint, _MossTint, _LeafTint;
float _BaseTile, _SoilTile, _MossTile, _LeafTile;
half _BaseNormal, _LayerNormal, _BlendSharp, _Macro;
half _SoilBias, _MossBias, _LeafBias, _CrackFill;
half _Wet, _PuddleLevel, _BaseSmooth, _LayerSmooth;
float4 _BaseMap_ST;
half4 _BaseColor;
half _Cutoff;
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
    half4 ctrl : TEXCOORD2;
    half fogFactor : TEXCOORD3;
    float2 uv : TEXCOORD4;
    UNITY_VERTEX_INPUT_INSTANCE_ID
    UNITY_VERTEX_OUTPUT_STEREO
};

Varyings GroundVertex(Attributes v)
{
    Varyings o = (Varyings)0;
    UNITY_SETUP_INSTANCE_ID(v);
    UNITY_TRANSFER_INSTANCE_ID(v, o);
    UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
    o.positionWS = TransformObjectToWorld(v.positionOS.xyz);
    o.positionCS = TransformWorldToHClip(o.positionWS);
    o.normalWS = TransformObjectToWorldNormal(v.normalOS);
    o.ctrl = v.color;
    o.uv = v.uv;
    o.fogFactor = ComputeFogFactor(o.positionCS.z);
    return o;
}

struct Layer { half3 col; half h; half2 n; half s; half ao; };

// two scales of the same texture, mixed by low-frequency noise: no visible tile grid over long streets
Layer SampleLayer(TEXTURE2D_PARAM(tc, sc), TEXTURE2D(tn), float2 uv, half mixer, half3 tint)
{
    float2 uv2 = float2(uv.y * 0.71 + 0.37, -uv.x * 0.71 + 0.13);
    half4 a = SAMPLE_TEXTURE2D(tc, sc, uv), b = SAMPLE_TEXTURE2D(tc, sc, uv2);
    half4 na = SAMPLE_TEXTURE2D(tn, sc, uv), nb = SAMPLE_TEXTURE2D(tn, sc, uv2);
    half k = smoothstep(0.35, 0.65, mixer);
    half2 n1 = na.rg * 2 - 1, n2 = nb.rg * 2 - 1; n2 = half2(-n2.y, n2.x);
    Layer l; l.col = lerp(a.rgb, b.rgb, k) * tint; l.h = lerp(a.a, b.a, k); l.n = lerp(n1, n2, k); l.s = lerp(na.b, nb.b, k); l.ao = lerp(na.a, nb.a, k);
    return l;
}
Layer MixLayer(Layer a, Layer b, half w)
{
    Layer o; o.col = lerp(a.col, b.col, w); o.h = lerp(a.h, b.h, w); o.n = lerp(a.n, b.n, w); o.s = lerp(a.s, b.s, w); o.ao = lerp(a.ao, b.ao, w);
    return o;
}
half HeightWeight(half amount, half hTop, half hBelow, half sharp)
{
    // amount 0..1; the new layer first fills the low places of the layer below
    half t = amount * 2.0 - 1.0 + (hTop - 0.5) * 0.5 - (hBelow - 0.5) * 1.1;
    return saturate(t * sharp + 0.5) * saturate(amount * 12.0);
}

void GroundSurface(Varyings i, out half3 albedo, out half3 normalWS, out half smooth, out half occ)
{
    float2 p = i.positionWS.xz;
    half4 nz = SAMPLE_TEXTURE2D(_Noise, sampler_Noise, p / 23.0);
    half4 nz2 = SAMPLE_TEXTURE2D(_Noise, sampler_Noise, p / 6.1 + 0.37);
#if defined(_CTRL_VERTEX)
    half4 c = i.ctrl;
#else
    half4 c = SAMPLE_TEXTURE2D(_Ctrl, sampler_Ctrl, (p - _CtrlRect.xy) * _CtrlRect.zw);
#endif
    c.r = saturate(c.r + _SoilBias); c.g = saturate(c.g + _MossBias); c.b = saturate(c.b + _LeafBias);
    // ragged borders at two scales instead of soft painted gradients
    half j = (nz2.r - 0.5) * 0.55 + (nz.g - 0.5) * 0.35;
    half3 a = saturate(c.rgb + j * smoothstep(0.0, 0.25, c.rgb) * smoothstep(1.0, 0.8, c.rgb));
    Layer L = SampleLayer(TEXTURE2D_ARGS(_BaseH, sampler_BaseH), _BaseN, p / _BaseTile, nz.b, _BaseTint.rgb);
    L.n *= _BaseNormal; L.s *= _BaseSmooth;
    half crack = saturate((0.32 - L.h) * 5.0) * _CrackFill;        // deep cracks and joints always hold soil and moss
    Layer S = SampleLayer(TEXTURE2D_ARGS(_SoilH, sampler_BaseH), _SoilN, p / _SoilTile, nz.r, _SoilTint.rgb); S.n *= _LayerNormal; S.s *= _LayerSmooth;
    half ws = max(HeightWeight(a.r, S.h, L.h, _BlendSharp), crack * 0.85);
    // thin dust film around the real soil border
    L.col = lerp(L.col, S.col * 0.9 + 0.03, saturate(c.r * 1.6) * 0.45 * (0.5 + nz2.g)); 
    L = MixLayer(L, S, ws);
    Layer M = SampleLayer(TEXTURE2D_ARGS(_MossH, sampler_BaseH), _MossN, p / _MossTile, nz.g, _MossTint.rgb * lerp(0.8, 1.2, nz2.b)); M.n *= _LayerNormal * 1.35; M.s *= _LayerSmooth;
    M.col *= lerp(half3(1, 1, 1), half3(1.42, 1.08, 0.62), saturate(nz2.r * 1.9 - 0.45));      // sun-dried, yellowish patches
    half wm = max(HeightWeight(a.g, M.h, L.h, _BlendSharp * 0.8), crack * saturate(nz2.a * 2.2 - 0.6) * 0.9);
    L = MixLayer(L, M, wm);
    Layer F = SampleLayer(TEXTURE2D_ARGS(_LeafH, sampler_BaseH), _LeafN, p / _LeafTile, nz.a, _LeafTint.rgb); F.n *= _LayerNormal; F.s *= _LayerSmooth;
    L = MixLayer(L, F, HeightWeight(a.b, F.h, L.h, _BlendSharp * 1.3));
    // large light / dark areas, dampness and puddles
    L.col *= lerp(1.0, 0.72 + 0.56 * (nz.r * 0.6 + nz2.b * 0.4), _Macro);
    half damp = saturate(c.a * 1.4 + nz.b * 0.5 - 0.35) * _Wet;
    half pud = smoothstep(_PuddleLevel, _PuddleLevel + 0.08, c.a * 1.1 + nz.b * 0.35 - L.h * 0.35 - 0.1) * _Wet * saturate(1.0 - wm);
    L.col *= lerp(1.0, 0.60, max(damp, pud));
    L.s = lerp(L.s, max(L.s, 0.34), damp); L.s = lerp(L.s, 0.84, pud);
    L.n *= 1.0 - pud * 0.95;
    half3 N = normalize(i.normalWS);
    // world X / Z tangent frame (mesh lies roughly flat). A side face that looks along Z has no such X: without the guard
    // it became NaN and shone white.
    half3 T = cross(half3(0, 0, 1), N);
    T = dot(T, T) > 1e-4 ? normalize(T) : half3(1, 0, 0);
    half3 B = cross(N, T);
    half3 nt = half3(L.n, sqrt(saturate(1.0 - dot(L.n, L.n))));
    normalWS = normalize(nt.x * T + nt.y * -B * -1.0 + nt.z * N);
    albedo = L.col; smooth = L.s; occ = L.ao;
}
#endif
