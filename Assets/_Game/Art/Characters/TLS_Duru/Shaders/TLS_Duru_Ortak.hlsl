#ifndef TLS_DURU_ORTAK
#define TLS_DURU_ORTAK
#include "Packages/com.unity.render-pipelines.universal/Shaders/LitInput.hlsl"
#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
#if defined(LOD_FADE_CROSSFADE)
#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/LODCrossFade.hlsl"
#endif
struct A2V { float4 p : POSITION; float3 n : NORMAL; float4 t : TANGENT; float2 uv : TEXCOORD0; half4 c : COLOR; UNITY_VERTEX_INPUT_INSTANCE_ID };
struct V2F { float4 pos : SV_POSITION; float2 uv : TEXCOORD0; float3 ws : TEXCOORD1; half3 n : TEXCOORD2; half4 t : TEXCOORD3; half4 c : TEXCOORD4; half fog : TEXCOORD5; half3 vl : TEXCOORD6; UNITY_VERTEX_INPUT_INSTANCE_ID UNITY_VERTEX_OUTPUT_STEREO };
V2F Vert(A2V v)
{
    V2F o = (V2F)0; UNITY_SETUP_INSTANCE_ID(v); UNITY_TRANSFER_INSTANCE_ID(v, o); UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
    VertexPositionInputs q = GetVertexPositionInputs(v.p.xyz); VertexNormalInputs k = GetVertexNormalInputs(v.n, v.t);
    o.pos = q.positionCS; o.ws = q.positionWS; o.uv = TRANSFORM_TEX(v.uv, _BaseMap); o.n = k.normalWS; o.t = half4(k.tangentWS, v.t.w * GetOddNegativeScale()); o.c = v.c; o.fog = ComputeFogFactor(q.positionCS.z); o.vl = VertexLighting(q.positionWS, k.normalWS); return o;
}
struct Yuzey { half3 alb; half3 N; half3 Ng; half3 T; half3 V; half sm; half occ; half ince; half4 c; half lum; };
half3 Isik(Light l, Yuzey s, BRDFData b);
half3 Topla(V2F i, Yuzey s, BRDFData b, half3 giN, half yansima)
{
    InputData inputData = (InputData)0; inputData.positionWS = i.ws; inputData.positionCS = i.pos; inputData.normalWS = s.N; inputData.viewDirectionWS = s.V; inputData.normalizedScreenSpaceUV = GetNormalizedScreenSpaceUV(i.pos); inputData.shadowMask = half4(1, 1, 1, 1);
    #if defined(_MAIN_LIGHT_SHADOWS_SCREEN)
    float4 sc = ComputeScreenPos(TransformWorldToHClip(i.ws));
    #else
    float4 sc = TransformWorldToShadowCoord(i.ws);
    #endif
    uint katman = GetMeshRenderingLayer(); half occ = s.occ; AmbientOcclusionFactor ao; ao.indirectAmbientOcclusion = 1; ao.directAmbientOcclusion = 1;
    #if defined(_SCREEN_SPACE_OCCLUSION)
    ao = GetScreenSpaceAmbientOcclusion(inputData.normalizedScreenSpaceUV);
    #endif
    occ = min(occ, ao.indirectAmbientOcclusion); BRDFData bos = (BRDFData)0;
    half3 renk = SampleSH(giN) * b.diffuse * occ;
    half3 R = reflect(-s.V, s.N); half fr = Pow4(1 - saturate(dot(s.N, s.V)));
    renk += EnvironmentBRDFSpecular(b, fr) * GlossyEnvironmentReflection(R, i.ws, b.perceptualRoughness, occ, inputData.normalizedScreenSpaceUV) * yansima;
    Light m = GetMainLight(sc, i.ws, inputData.shadowMask); m.color *= ao.directAmbientOcclusion;
    #ifdef _LIGHT_LAYERS
    if (IsMatchingLightLayer(m.layerMask, katman))
    #endif
    renk += Isik(m, s, b);
    #if defined(_ADDITIONAL_LIGHTS)
    uint n = GetAdditionalLightsCount();
    #if USE_CLUSTER_LIGHT_LOOP
    [loop] for (uint k = 0; k < min(URP_FP_DIRECTIONAL_LIGHTS_COUNT, MAX_VISIBLE_LIGHTS); k++)
    {
        Light l = GetAdditionalLight(k, i.ws, inputData.shadowMask);
        #ifdef _LIGHT_LAYERS
        if (IsMatchingLightLayer(l.layerMask, katman))
        #endif
        renk += Isik(l, s, b);
    }
    #endif
    LIGHT_LOOP_BEGIN(n)
        Light l = GetAdditionalLight(lightIndex, i.ws, inputData.shadowMask); l.color *= ao.directAmbientOcclusion;
        #ifdef _LIGHT_LAYERS
        if (IsMatchingLightLayer(l.layerMask, katman))
        #endif
        renk += Isik(l, s, b);
    LIGHT_LOOP_END
    #elif defined(_ADDITIONAL_LIGHTS_VERTEX)
    renk += i.vl * b.diffuse;
    #endif
    return renk;
}
#endif
