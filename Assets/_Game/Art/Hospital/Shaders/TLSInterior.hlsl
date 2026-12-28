// THE LAST SIGNAL - Silent Hospital: daylight that came in through the windows, stored in two small 3D textures for the whole building.
// _ShLight rgb = mean light, _ShDir rgb = where it comes from (-1..1, times two = first order). Box of the volume in world metres (HANDOFF-04 coordinates).
#ifndef TLS_INTERIOR_INCLUDED
#define TLS_INTERIOR_INCLUDED
TEXTURE3D(_ShLight); SAMPLER(sampler_ShLight); TEXTURE3D(_ShDir);
static const float3 TLS_SH_MIN = float3(-17.0, -0.5, 2.5), TLS_SH_SIZE = float3(44.0, 12.5, 65.0);
// The volume was recorded by day. Behind the glass front of the entrance that daylight outshone the evening street the player comes
// from, so there it is taken down to the level of the reception, fading out over the next three metres. Nothing else changes.
static const half TLS_SH_ENTRANCE = 0.36;
half TLSEveningAtEntrance(float3 s)
{
    float away = length(max(abs(s.xz - float2(4.0, 4.5)) - float2(3.0, 2.5), 0.0));
    return s.y > 8.5 ? 1.0 : lerp(TLS_SH_ENTRANCE, 1.0, smoothstep(0.0, 3.2, away));
}
void TLSRoomLight(float3 p, half3 n, half3 ng, inout half3 gi, inout half occ)
{
    float3 s = p + ng * 0.32, q = (s - TLS_SH_MIN) / TLS_SH_SIZE;
    half3 l = SAMPLE_TEXTURE3D_LOD(_ShLight, sampler_ShLight, q, 0).rgb * TLSEveningAtEntrance(s), v = SAMPLE_TEXTURE3D_LOD(_ShDir, sampler_ShLight, q, 0).rgb;
    half3 e = l * max(0.42, 1.0 + 0.85 * dot(v, n)) + SampleSH(n) * 0.045;       // a little of the scene ambient, so the blend at the chapter doors still reaches the room
    half k = clamp(dot(e, half3(0.3, 0.6, 0.1)) * 2.2, 0.06, 1.0);        // reflections of the bright room do not shine in dark corners
    gi = e / k; occ *= k;
}
#endif
