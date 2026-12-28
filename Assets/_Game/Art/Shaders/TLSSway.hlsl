// THE LAST SIGNAL - light wind for trees. One movement for stem, limbs and leaves: the same place on the tree always gets the same offset, so leaves never leave their twig.
// Bark (TLS/Surface, _Sway) and leaves (TLS/Vegetation, _Sway) call the same function. o = origin of the tree in the world: every tree has its own rhythm.
#ifndef TLS_SWAY_INCLUDED
#define TLS_SWAY_INCLUDED
float3 TLSTreeSway(float3 p, float3 o, float s, float t)
{
    float3 d = p - o; float h = max(d.y, 0.0), r2 = dot(d.xz, d.xz), ph = dot(o.xz, float2(0.71, 1.37));
    float gust = 0.55 + 0.45 * sin(t * 0.37 - dot(o.xz, float2(0.043, 0.031))) * sin(t * 0.11 + ph);
    float stem = s * gust * pow(h * 0.1, 1.5) * 0.05; float2 w = float2(0.83, 0.56);
    float3 q = 0; q.xz = w * stem * (0.7 + sin(t * 1.1 + ph)) + float2(-w.y, w.x) * stem * 0.35 * sin(t * 0.83 + ph * 1.7);
    float limb = s * gust * min(r2 * 0.0045, 0.06);
    q += limb * float3(sin(t * 1.9 + ph + dot(d, float3(0.9, 0.4, 0.6))), sin(t * 2.3 + ph * 1.3 + dot(d, float3(0.5, 0.3, 1.1))), cos(t * 1.7 + ph + dot(d, float3(0.7, 0.5, -0.8))));
    return p + q;
}
#endif
