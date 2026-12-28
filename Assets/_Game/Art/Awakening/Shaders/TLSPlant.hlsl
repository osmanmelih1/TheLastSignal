// THE LAST SIGNAL - Awakening technical basement: real lamps only (no baked light), so both power states use the same surfaces.
// _PlanMap = plan of the basement: R distance to a wall, G distance to a solid machine, B height of that machine. Lamps are stopped by walls and machines without shadow maps, and give a soft bounce.
#ifndef TLS_PLANT_INCLUDED
#define TLS_PLANT_INCLUDED
TEXTURE2D(_PlanMap); SAMPLER(sampler_PlanMap);
static const float2 PLAN_MIN = float2(-50.0, 0.0), PLAN_SIZE = float2(76.0, 60.0);   // Unity X, Z
half3 Plan(float2 p) { half3 v = SAMPLE_TEXTURE2D_LOD(_PlanMap, sampler_PlanMap, (p - PLAN_MIN) / PLAN_SIZE, 0).rgb; return half3(v.r * 2.5 - 0.5, v.g * 2.5 - 0.5, v.b * 4.0); }
half PlanShadow(float3 p, float3 l)
{
    if (p.y > 3.95 || l.y > 3.95) return (p.y > 3.95 && l.y > 3.95) || (p.x > 9.9 && p.x < 22.2 && p.z > 45.6) ? 1.0 : 0.0;
    float2 d = l.xz - p.xz; float L = max(length(d), 1e-3); d /= L; float t = 0.05; half sh = 1, sm = 1; half3 s0 = Plan(p.xz); bool own = s0.y < 0.02;
    [loop] for (int i = 0; i < 18; i++)
    {
        if (t > L - 0.10 || sh < 0.01) break;
        half3 s = Plan(p.xz + d * t); float pw = 0.05 + 0.16 * t * (L - t) / L, h = p.y + (l.y - p.y) * t / L;
        sh = min(sh, saturate(0.5 + s.x / pw)); float st = abs(s.x);
        if (!own) { if (h < s.z + 0.05) sm = min(sm, lerp(1.0, saturate(0.5 + s.y / pw), saturate((s.z + 0.05 - h) * 6.0))); st = min(st, abs(s.y)); }
        t += max(st * 0.9, 0.09);
    }
    sm = 0.16 + 0.84 * sm * sm * (3.0 - 2.0 * sm);                                  // machines never cast a dead black shadow: light finds its way around them
    return sh * sh * (3.0 - 2.0 * sh) * sm;
}
half4 PlantLighting(InputData inputData, SurfaceData s, half3 ng)
{
    BRDFData brdf; InitializeBRDFData(s, brdf); BRDFData clear = (BRDFData)0;
    // foot of walls and machines: soft contact shade on floors
    half3 pl = Plan(inputData.positionWS.xz); half up = saturate(ng.y); if (inputData.positionWS.y < 1.0) s.occlusion *= lerp(1.0, lerp(0.42, 1.0, saturate(min(pl.x, pl.y < 0.0 ? 1.0 : pl.y) * 1.7 + 0.12)), up);
    AmbientOcclusionFactor ao = CreateAmbientOcclusionFactor(inputData.normalizedScreenSpaceUV, s.occlusion);
    half3 n = inputData.normalWS, v = inputData.viewDirectionWS, direct = 0, bounce = 0; float3 ps = inputData.positionWS + ng * 0.16; half4 mask = half4(1, 1, 1, 1);
#if defined(_ADDITIONAL_LIGHTS)
    uint pixelLightCount = GetAdditionalLightsCount();
    LIGHT_LOOP_BEGIN(pixelLightCount)
        Light li = GetAdditionalLight(lightIndex, inputData, mask, ao);
    #if USE_CLUSTER_LIGHT_LOOP
        uint k = lightIndex;
    #else
        uint k = GetPerObjectLightIndex(lightIndex);
    #endif
    #if USE_STRUCTURED_BUFFER_FOR_LIGHT_DATA
        float4 lp = _AdditionalLightsBuffer[k].position; half4 la = _AdditionalLightsBuffer[k].attenuation; half3 lc = _AdditionalLightsBuffer[k].color.rgb;
    #else
        float4 lp = _AdditionalLightsPosition[k]; half4 la = _AdditionalLightsAttenuation[k]; half3 lc = _AdditionalLightsColor[k].rgb;
    #endif
        float3 dl = lp.xyz - inputData.positionWS; float d2 = max(dot(dl, dl), 1e-3); half ra = DistanceAttenuation(d2, la.xy);
        [branch] if (ra > 0.0005)
        {
            half w = PlanShadow(ps, lp.xyz); li.shadowAttenuation *= w;
            direct += LightingPhysicallyBased(brdf, li, n, v);
            half r2 = min(ra * (1.0 + 0.25 * d2), 1.1);                                   // bounced light spreads: weaker near the lamp, reaches further
            bounce += lc * min(r2, 0.55) * w * _Bounce * (0.75 + 0.25 * dot(n, normalize(half3(dl.x, -abs(dl.y) * 0.5 - 0.6, dl.z))));
        }
    LIGHT_LOOP_END
#endif
    half3 e = SampleSH(n) * _AmbientScale + bounce; half kr = clamp(dot(e, half3(0.3, 0.6, 0.1)) * 1.6, 0.02, 1.0);
    half3 gi = GlobalIllumination(brdf, clear, 0, e / kr, ao.indirectAmbientOcclusion * kr, inputData.positionWS, n, v, inputData.normalizedScreenSpaceUV);
    return half4(gi + direct, 1);
}
#endif
