// THE LAST SIGNAL - Silent Hospital: what stands behind a window. A panorama of our own Forgotten City, looked up by the view ray on a far cylinder, so it moves like a real distance.
// No shadow pass on purpose: the evening sun passes through the pane and the window frame draws its shadow on the floor.
Shader "TLS/WindowView"
{
    Properties
    {
        [NoScaleOffset] _Pano("Panorama (lat-long, HDR)", 2D) = "grey" {}
        [NoScaleOffset] _Noise("Noise", 2D) = "grey" {}
        _Tint("Brightness", Color) = (1,1,1,1)
        _Centre("Centre of the panorama (world), radius", Vector) = (5,9,35,70)
        _DirtTint("Dirt on the glass, lit from outside", Color) = (0.30,0.30,0.27,1)
        _DirtAmount("Dirt", Range(0,1)) = 0.5
        _Sat("Colour strength", Range(0,1.5)) = 1
    }
    SubShader
    {
        Tags { "RenderType" = "Opaque" "Queue" = "Geometry+20" "RenderPipeline" = "UniversalPipeline" }
        HLSLINCLUDE
        #pragma target 4.5
        #pragma multi_compile_instancing
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        CBUFFER_START(UnityPerMaterial)
        float4 _Centre; half4 _Tint, _DirtTint; half _DirtAmount, _Sat;
        CBUFFER_END
        TEXTURE2D(_Pano); SAMPLER(sampler_Pano); TEXTURE2D(_Noise); SAMPLER(sampler_Noise);
        struct A { float4 p : POSITION; float3 n : NORMAL; UNITY_VERTEX_INPUT_INSTANCE_ID };
        struct V { float4 cs : SV_POSITION; float3 ws : TEXCOORD0; half3 n : TEXCOORD1; };
        V Vert(A v) { V o; UNITY_SETUP_INSTANCE_ID(v); o.ws = TransformObjectToWorld(v.p.xyz); o.cs = TransformWorldToHClip(o.ws); o.n = TransformObjectToWorldNormal(v.n); return o; }
        ENDHLSL
        Pass
        {
            Name "Forward"
            Tags { "LightMode" = "UniversalForwardOnly" }
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            half4 Frag(V i) : SV_Target
            {
                float3 o = GetCameraPositionWS() - _Centre.xyz, d = normalize(i.ws - GetCameraPositionWS()); float r = _Centre.w;
                float a = max(dot(d.xz, d.xz), 1e-4), b = dot(o.xz, d.xz), t = (-b + sqrt(max(b * b - a * (dot(o.xz, o.xz) - r * r), 0))) / a;
                float3 h = o + d * t; float el = atan2(h.y, r); float2 uv = float2(atan2(h.x, h.z) * 0.15915494 + 0.5, el * 0.31830989 + 0.5);
                half3 c = SAMPLE_TEXTURE2D_LOD(_Pano, sampler_Pano, uv, 0).rgb * _Tint.rgb; c = max(0, lerp(dot(c, half3(0.3, 0.59, 0.11)).xxx, c, _Sat)); if (el < -0.012) c *= min(1, 0.11 / max(dot(c, half3(0.3, 0.59, 0.11)), 1e-3)); // nothing on the ground outshines the sky (seam of the panorama)
                float2 w = abs(i.n.x) > 0.5 ? i.ws.zy : i.ws.xy; half n1 = SAMPLE_TEXTURE2D(_Noise, sampler_Noise, w * 0.55 + 0.2).r, n2 = SAMPLE_TEXTURE2D(_Noise, sampler_Noise, float2(w.x * 1.9, w.y * 0.22)).g, n3 = SAMPLE_TEXTURE2D(_Noise, sampler_Noise, w * 2.7).b;
                half k = saturate((n1 * 0.55 + n2 * 0.45 + n3 * 0.25 - 0.42) * 2.2) * _DirtAmount;
                return half4(lerp(c, _DirtTint.rgb * (0.7 + 0.6 * n3), k), 1);
            }
            ENDHLSL
        }
        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode" = "DepthOnly" }
            ColorMask R
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            half Frag(V i) : SV_Target { return i.cs.z; }
            ENDHLSL
        }
        Pass
        {
            Name "DepthNormals"
            Tags { "LightMode" = "DepthNormals" }
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            half4 Frag(V i) : SV_Target { return half4(normalize(i.n), 0); }
            ENDHLSL
        }
    }
    FallBack Off
}
