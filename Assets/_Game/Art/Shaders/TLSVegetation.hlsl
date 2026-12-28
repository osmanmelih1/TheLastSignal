// THE LAST SIGNAL - vegetation shading for URP 17.3 (Forward and Forward+). Own code, only URP library includes.
// Vertex colour: R = bend weight (0 root .. 1 tip), G = random phase, B = baked occlusion (0 dark root .. 1 open), A = random per blade / leaf
#ifndef TLS_VEGETATION_INCLUDED
#define TLS_VEGETATION_INCLUDED

#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
#if defined(LOD_FADE_CROSSFADE)
#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/LODCrossFade.hlsl"
#endif

#include "TLSSway.hlsl"

TEXTURE2D(_BaseMap); SAMPLER(sampler_BaseMap);
TEXTURE2D(_BumpMap); SAMPLER(sampler_BumpMap);

CBUFFER_START(UnityPerMaterial)
float4 _BaseMap_ST;
float4 _BaseMap_TexelSize;
half4 _BaseColor;
half4 _TintB;
half4 _DryColor;
half _DryAmount;
float _PatchSize;
half _BumpScale;
half _Cutoff;
half _Smoothness;
half _Translucency;
half _NormalUp;
half _RootDark;
float _WindStrength;
float _WindSpeed;
float _WindScale;
float _Flutter;
float _ShrinkStart;
float _ShrinkEnd;
half _Cull;
half _EdgeFade;
float _CamFade;
half _AlphaSoft;
half _Grain;
float _Sway;
half _ObjVar;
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
    float2 uv : TEXCOORD0;
    float3 positionWS : TEXCOORD1;
    half3 normalWS : TEXCOORD2;
    half4 tangentWS : TEXCOORD3;
    half4 tint : TEXCOORD4;
    half fogFactor : TEXCOORD5;
    UNITY_VERTEX_INPUT_INSTANCE_ID
    UNITY_VERTEX_OUTPUT_STEREO
};

float TLSHash(float2 p) { p = frac(p * float2(123.34, 456.21)); p += dot(p, p + 45.32); return frac(p.x * p.y); }
float TLSNoise(float2 p)
{
    float2 i = floor(p), f = frac(p); f = f * f * (3.0 - 2.0 * f);
    return lerp(lerp(TLSHash(i), TLSHash(i + float2(1, 0)), f.x), lerp(TLSHash(i + float2(0, 1)), TLSHash(i + float2(1, 1)), f.x), f.y);
}

// plants sink a little into the ground at the far edge of their range instead of popping
float3 TLSShrink(float3 positionOS)
{
    if (_ShrinkEnd > _ShrinkStart)
    {
        float d = distance(GetObjectToWorldMatrix()._m03_m13_m23, _WorldSpaceCameraPos);
        positionOS.y *= saturate((_ShrinkEnd - d) / (_ShrinkEnd - _ShrinkStart));
    }
    return positionOS;
}

float3 TLSWind(float3 p, half4 c)
{
    float w = c.r * c.r, t = _Time.y * _WindSpeed;
    float2 dir = float2(0.83, 0.56);
    float wave = dot(p.xz, dir) * _WindScale;
    float gust = 0.55 + 0.45 * sin(t * 0.7 - wave * 0.6) * sin(t * 0.23 + dot(p.xz, float2(-0.05, 0.07)));
    float sway = sin(t * 1.7 - wave + c.g * 3.1) * 0.5 + 0.6;
    float bend = w * _WindStrength * gust * sway;
    float fl = c.r * _Flutter * gust;
    p.xz += dir * bend;
    p += fl * float3(sin(t * 5.3 + c.g * 37.0 + p.y * 3.0), 0.5 * sin(t * 6.1 + c.g * 61.0), cos(t * 4.7 + c.g * 53.0));
    p.y -= bend * bend * 0.8;
    return p;
}

half4 TLSTint(float3 p, half4 c)
{
    float a = TLSNoise(p.xz / max(_PatchSize, 0.01)) * 0.65 + TLSNoise(p.xz / max(_PatchSize, 0.01) * 3.1 + 17.3) * 0.35;
    float3 org = GetObjectToWorldMatrix()._m03_m13_m23; float h1 = TLSHash(org.xz * 0.37 + 3.1), h2 = TLSHash(org.zx * 0.53 + 9.7);   // every tree has its own shade of green
    a = lerp(a, h1, 0.6 * _ObjVar);
    half3 t = lerp(_BaseColor.rgb, _TintB.rgb, smoothstep(0.3, 0.7, a));
    t *= lerp((half3)1, lerp(half3(1.10, 1.02, 0.88), half3(0.88, 0.95, 1.02), h2) * lerp(0.88, 1.10, h1), _ObjVar);
    float dry = TLSNoise(p.zx / max(_PatchSize, 0.01) * 0.8 + 51.7);
    t = lerp(t, t * _DryColor.rgb, step(1.0 - _DryAmount * (0.3 + 1.4 * dry), c.a));
    t *= lerp(0.82, 1.18, frac(c.a * 7.31 + c.g * 3.7));
    return half4(t, lerp(1.0, c.b, _RootDark));
}

Varyings TLSVertexCommon(Attributes v)
{
    Varyings o = (Varyings)0;
    UNITY_SETUP_INSTANCE_ID(v);
    UNITY_TRANSFER_INSTANCE_ID(v, o);
    UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
    float3 p = TransformObjectToWorld(TLSShrink(v.positionOS.xyz));
#if !defined(TLS_POSITION_ONLY) && !defined(TLS_NO_TINT)      // colour is only needed in the lit pass
    o.tint = TLSTint(p, v.color);
#endif
    if (_Sway > 0.0001)
    {
        float t = _Time.y; o.positionWS = TLSTreeSway(p, GetObjectToWorldMatrix()._m03_m13_m23, _Sway, t);
        o.positionWS += v.color.r * _Flutter * float3(sin(t * 4.3 + v.color.g * 37.0), 0.5 * sin(t * 5.1 + v.color.g * 61.0), cos(t * 3.7 + v.color.g * 53.0));
    }
    else o.positionWS = TLSWind(p, v.color);
    o.positionCS = TransformWorldToHClip(o.positionWS);
#if !defined(TLS_POSITION_ONLY)
    o.normalWS = TransformObjectToWorldNormal(v.normalOS);
    o.tangentWS = half4(TransformObjectToWorldDir(v.tangentOS.xyz), v.tangentOS.w * GetOddNegativeScale());
#endif
    o.uv = TRANSFORM_TEX(v.uv, _BaseMap);
    o.fogFactor = ComputeFogFactor(o.positionCS.z);
    return o;
}

float TLSCell(float2 p, uint s) { uint2 q = (uint2)(int2)floor(p); uint n = (q.x * 1597334673U) ^ (q.y * 3812015801U) ^ (s * 2798796415U); n = n * (n ^ (n >> 15)); return ((n >> 8) & 0xffff) / 65535.0; }
// Needles and small leaves that are thinner than a pixel: instead of melting into one solid patch they thin out with a fine grain that sticks to the card
// (after "Hashed Alpha Testing", Wyman and McGuire 2017). x = alpha threshold, y = brightness grain
float2 TLSAlphaCut(float2 uv)
{
    float2 tx = uv * _BaseMap_TexelSize.zw, a = ddx(tx), b = ddy(tx); float mip = max(0.5 * log2(max(max(dot(a, a), dot(b, b)), 1e-6)), 0.0); float w = saturate(mip * 0.8);
    if (_AlphaSoft * w < 0.001) return float2(_Cutoff, 1);
    float s = exp2(floor(mip)), f = frac(mip), x = lerp(TLSCell(tx / s, 1), TLSCell(tx / (s * 2.0), 2), f), m = max(min(f, 1.0 - f), 1e-3);
    float h = x < m ? x * x / (2.0 * m * (1.0 - m)) : x > 1.0 - m ? 1.0 - (1.0 - x) * (1.0 - x) / (2.0 * m * (1.0 - m)) : (x - 0.5 * m) / (1.0 - m);
    return float2(lerp(_Cutoff, clamp(h, 0.06, 0.94), w * _AlphaSoft), 1.0 + (TLSCell(tx / s, 3) - 0.5) * 2.0 * _Grain * w);
}

half4 TLSSample(float2 uv)
{
    half4 t = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, uv);
    clip(t.a - TLSAlphaCut(uv).x);
    return t;
}

float TLSDither(float2 p) { return frac(52.9829189 * frac(dot(p, float2(0.06711056, 0.00583715)))); }
// camera passes: cards seen from the side melt away instead of showing as stripes, plants right in front of the camera dissolve so that the player stays visible
half4 TLSSampleView(Varyings i)
{
    half4 t = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, i.uv);
    float3 v = _WorldSpaceCameraPos - i.positionWS; float d = max(length(v), 0.0001);
    float3 g = cross(ddx(i.positionWS), ddy(i.positionWS)); float f = abs(dot(g, v)) / max(length(g) * d, 1e-12);
    float2 cut = TLSAlphaCut(i.uv); t.rgb *= cut.y;
    clip(t.a * lerp(1.0, saturate((f - 0.07) * 3.6), _EdgeFade) - cut.x);
    clip((d - _CamFade * 0.45) / max(_CamFade * 0.55, 0.0001) - TLSDither(i.positionCS.xy) * step(0.0001, _CamFade));
    return t;
}

half3 TLSNormal(Varyings i, half3 V)
{
    half3 n = normalize(i.normalWS);
#if defined(_NORMALMAP)
    half3 nt = UnpackNormalScale(SAMPLE_TEXTURE2D(_BumpMap, sampler_BumpMap, i.uv), _BumpScale);
    half3 b = cross(n, i.tangentWS.xyz) * i.tangentWS.w;
    n = normalize(nt.x * i.tangentWS.xyz + nt.y * b + nt.z * n);
#endif
    n *= dot(n, V) < 0 ? -1.0 : 1.0;                       // both sides of a leaf face the viewer
    return normalize(lerp(n, half3(0, 1, 0), _NormalUp));  // grass is lit as a soft volume, not as single cards
}
#endif
