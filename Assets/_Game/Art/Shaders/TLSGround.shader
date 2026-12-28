// THE LAST SIGNAL - road, pavement, soil and forest floor
Shader "TLS/Ground"
{
    Properties
    {
        [NoScaleOffset] _BaseH("Base colour + height (A)", 2D) = "grey" {}
        [NoScaleOffset] _BaseN("Base normal XY, smoothness, AO", 2D) = "grey" {}
        _BaseTint("Base tint", Color) = (1,1,1,1)
        _BaseTile("Base tile (m)", Float) = 4
        _BaseNormal("Base normal", Range(0,2)) = 1
        _BaseSmooth("Base smoothness", Range(0,1.5)) = 1
        [NoScaleOffset] _SoilH("Soil colour + height", 2D) = "grey" {}
        [NoScaleOffset] _SoilN("Soil normal, smoothness, AO", 2D) = "grey" {}
        _SoilTint("Soil tint", Color) = (1,1,1,1)
        _SoilTile("Soil tile (m)", Float) = 3
        [NoScaleOffset] _MossH("Moss / grass floor + height", 2D) = "grey" {}
        [NoScaleOffset] _MossN("Moss normal, smoothness, AO", 2D) = "grey" {}
        _MossTint("Moss tint", Color) = (1,1,1,1)
        _MossTile("Moss tile (m)", Float) = 2.6
        [NoScaleOffset] _LeafH("Leaf litter + height", 2D) = "grey" {}
        [NoScaleOffset] _LeafN("Leaf normal, smoothness, AO", 2D) = "grey" {}
        _LeafTint("Leaf tint", Color) = (1,1,1,1)
        _LeafTile("Leaf tile (m)", Float) = 2
        _LayerNormal("Layer normals", Range(0,2)) = 1
        _LayerSmooth("Layer smoothness", Range(0,1.5)) = 0.8
        _BlendSharp("Border sharpness", Range(1,12)) = 4
        _CrackFill("Growth in cracks", Range(0,1)) = 1
        _Macro("Large light / dark areas", Range(0,1)) = 0.6
        _Wet("Dampness", Range(0,1)) = 0.6
        _PuddleLevel("Puddle threshold", Range(0,1.5)) = 0.85
        [Toggle(_CTRL_VERTEX)] _CtrlVertex("Control from vertex colour", Float) = 0
        [NoScaleOffset] _Ctrl("Control map (R soil G moss B leaves A wet)", 2D) = "black" {}
        _CtrlRect("Control rect (x0, z0, 1/sx, 1/sz)", Vector) = (0,0,0.01,0.01)
        _SoilBias("Soil bias", Range(-1,1)) = 0
        _MossBias("Moss bias", Range(-1,1)) = 0
        _LeafBias("Leaf bias", Range(-1,1)) = 0
        [NoScaleOffset] _Noise("Noise (4 channels, tileable)", 2D) = "grey" {}
        [HideInInspector] _BaseMap("", 2D) = "white" {}
        [HideInInspector] _BaseColor("", Color) = (1,1,1,1)
        [HideInInspector] _Cutoff("", Float) = 0.5
    }
    SubShader
    {
        // drawn after grass, plants and buildings: covered ground costs nothing
        Tags { "RenderType" = "Opaque" "Queue" = "AlphaTest+10" "RenderPipeline" = "UniversalPipeline" "UniversalMaterialType" = "Lit" }
        LOD 300
        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }
            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex GroundVertex
            #pragma fragment Frag
            #pragma shader_feature_local _CTRL_VERTEX
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile _ _ADDITIONAL_LIGHTS_VERTEX _ADDITIONAL_LIGHTS
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHT_SHADOWS
            #pragma multi_compile_fragment _ _REFLECTION_PROBE_BLENDING
            #pragma multi_compile_fragment _ _REFLECTION_PROBE_BOX_PROJECTION
            #pragma multi_compile_fragment _ _REFLECTION_PROBE_ATLAS
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile_fragment _ _SCREEN_SPACE_OCCLUSION
            #pragma multi_compile_fragment _ _DBUFFER_MRT1 _DBUFFER_MRT2 _DBUFFER_MRT3
            #pragma multi_compile_fragment _ _LIGHT_COOKIES
            #pragma multi_compile _ _CLUSTER_LIGHT_LOOP
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Fog.hlsl"
            #pragma multi_compile_instancing
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DOTS.hlsl"
            #include "TLSGround.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DBuffer.hlsl"
            half4 Frag(Varyings i) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(i);
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                SurfaceData s = (SurfaceData)0; half3 n;
                GroundSurface(i, s.albedo, n, s.smoothness, s.occlusion);
                s.alpha = 1; s.normalTS = half3(0, 0, 1);
                InputData d = (InputData)0;
                d.positionWS = i.positionWS; d.normalWS = n;
                d.viewDirectionWS = GetWorldSpaceNormalizeViewDir(i.positionWS);
                d.shadowCoord = TransformWorldToShadowCoord(i.positionWS);
                d.fogCoord = InitializeInputDataFog(float4(i.positionWS, 1.0), i.fogFactor);
                d.normalizedScreenSpaceUV = GetNormalizedScreenSpaceUV(i.positionCS);
                d.shadowMask = half4(1, 1, 1, 1);
            #if defined(_DBUFFER)
                ApplyDecalToSurfaceData(i.positionCS, s, d);
            #endif
                d.bakedGI = SampleSH(d.normalWS);
                half4 col = UniversalFragmentPBR(d, s);
                col.rgb = min(col.rgb, 12.0);      // sun glints stay glints: no value that a bloom filter blows up
                col.rgb = MixFog(col.rgb, d.fogCoord);
                return half4(col.rgb, 1);
            }
            ENDHLSL
        }
        Pass
        {
            Name "ShadowCaster"
            Tags { "LightMode" = "ShadowCaster" }
            ZWrite On ZTest LEqual ColorMask 0
            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_instancing
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DOTS.hlsl"
            #include "TLSGround.hlsl"
            float3 _LightDirection;
            Varyings Vert(Attributes v)
            {
                Varyings o = GroundVertex(v);
                o.positionCS = ApplyShadowClamping(TransformWorldToHClip(ApplyShadowBias(o.positionWS, o.normalWS, _LightDirection)));
                return o;
            }
            half4 Frag(Varyings i) : SV_Target { return 0; }
            ENDHLSL
        }
        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode" = "DepthOnly" }
            ZWrite On ColorMask R
            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex GroundVertex
            #pragma fragment Frag
            #pragma multi_compile_instancing
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DOTS.hlsl"
            #include "TLSGround.hlsl"
            half Frag(Varyings i) : SV_Target { return i.positionCS.z; }
            ENDHLSL
        }
        Pass
        {
            Name "DepthNormals"
            Tags { "LightMode" = "DepthNormals" }
            ZWrite On
            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex GroundVertex
            #pragma fragment Frag
            #pragma multi_compile_instancing
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DOTS.hlsl"
            #include "TLSGround.hlsl"
            half4 Frag(Varyings i) : SV_Target { return half4(normalize(i.normalWS), 0); }
            ENDHLSL
        }
    }
    FallBack Off
}
