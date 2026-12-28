using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace TheLastSignal.EditorTools.AssetImportToolkit
{
    internal sealed partial class AssetAudit
    {
        private readonly HashSet<Material> materials = new();
        private readonly HashSet<Texture> textures = new();
        private readonly HashSet<Mesh> meshes = new();

        private void InspectRenderers(Renderer[] renderers)
        {
            int slots = 0;
            long total = 0;
            Bounds? bounds = null;
            foreach (Renderer renderer in renderers)
            {
                var shared = renderer.sharedMaterials;
                slots += shared.Length;
                if (shared.Length == 0 || shared.Any(m => !m)) Fail($"{At(renderer)} • Eksik material.");
                foreach (var material in shared)
                    if (material && materials.Add(material)) InspectMaterial(material);
                if (renderer is not (MeshRenderer or SkinnedMeshRenderer)) continue;

                Mesh mesh = renderer is SkinnedMeshRenderer skin
                    ? skin.sharedMesh : renderer.GetComponent<MeshFilter>()?.sharedMesh;
                if (!mesh) { Fail($"{At(renderer)} • Mesh eksik."); continue; }
                if (mesh.subMeshCount != shared.Length)
                    Warn($"{At(renderer)} • {mesh.subMeshCount} submesh, {shared.Length} material slotu.");
                if (meshes.Add(mesh)) InspectMesh(mesh);
                total += Triangles(mesh);
                if (renderer is SkinnedMeshRenderer skinned && skinned.bones.Any(b => !b))
                    Fail($"{At(renderer)} • Skin kemik dizisinde boş bağlantı.");

                // Transform the eight local corners without instantiating the prefab or sampling a pose.
                var local = renderer.localBounds;
                for (int i = 0; i < 8; i++)
                {
                    var corner = new Vector3((i & 1) == 0 ? local.min.x : local.max.x,
                        (i & 2) == 0 ? local.min.y : local.max.y, (i & 4) == 0 ? local.min.z : local.max.z);
                    Vector3 point = renderer.transform.TransformPoint(corner);
                    var box = bounds ?? new Bounds(point, Vector3.zero);
                    box.Encapsulate(point);
                    bounds = box;
                }
            }
            if (bounds is Bounds b)
            {
                string detail = $"Bounds {b.size:F3} m, merkez {b.center:F3} • tüm seviyeler ve pasif çocuklar, " +
                                $"{total} üçgen, {materials.Count} farklı material, {slots} slot";
                if (b.size.magnitude < 0.05f || b.size.magnitude > 50f || materials.Count > 8 || slots > 16)
                    Warn(detail + " • Ölçek ve çizim maliyetini inceleyin.");
                else Pass(detail);
            }
            else Unknown("Mesh renderer yok. Bounds ve görünür üçgen sayısı belirlenemedi.");
        }

        private static long Triangles(Mesh mesh)
        {
            long count = 0;
            for (int i = 0; i < mesh.subMeshCount; i++)
            {
                long indices = mesh.GetIndexCount(i);
                if (mesh.GetTopology(i) == MeshTopology.Triangles) count += indices / 3;
                if (mesh.GetTopology(i) == MeshTopology.Quads) count += indices / 4 * 2;
            }
            return count;
        }

        private void InspectMesh(Mesh mesh)
        {
            long triangles = Triangles(mesh);
            string detail = $"{mesh.name} • {mesh.vertexCount} vertex, {triangles} üçgen eşdeğeri";
            if (mesh.vertexCount == 0) Fail(detail);
            else if (triangles == 0 || triangles > 65000) Warn(detail + " • Topoloji ve bütçeyi kontrol edin.");
            else Pass(detail);
        }

        private void InspectMaterial(Material material)
        {
            BrokenReferences(material, material.name);
            Shader shader = material.shader;
            if (!shader || shader.name.Contains("InternalErrorShader") || ShaderUtil.ShaderHasError(shader))
            {
                Fail($"{material.name} • Shader eksik veya hatalı.");
                return;
            }
            string tag = material.GetTag("RenderPipeline", false, "");
            string detail = $"{material.name} • {shader.name}, RenderPipeline='{tag}'";
            if (!shader.isSupported) Fail(detail + " • Etkin platformda desteklenmiyor.");
            else if (tag is "UniversalPipeline" or "UniversalRenderPipeline") Pass(detail);
            else if (tag == "HDRenderPipeline" || shader.name is "Standard" or "Standard (Specular setup)")
                Fail(detail + " • URP ile uyumsuz.");
            else Unknown(detail + " • URP etiketi doğrulanamadı. Görüntüyü inceleyin.");

            foreach (string slot in material.GetTexturePropertyNames())
            {
                var texture = material.GetTexture(slot);
                if (texture)
                {
                    if (textures.Add(texture)) InspectTexture(texture);
                }
                else if ((slot == "_BumpMap" && material.IsKeywordEnabled("_NORMALMAP")) ||
                         (slot == "_MetallicGlossMap" && material.IsKeywordEnabled("_METALLICSPECGLOSSMAP")) ||
                         (slot == "_EmissionMap" && material.IsKeywordEnabled("_EMISSION")))
                    Warn($"{material.name}.{slot} • Özellik açık, texture boş. Sabit renk kullanımını kontrol edin.");
            }
        }

        private void InspectTexture(Texture texture)
        {
            string detail = $"{texture.name} • {texture.width} × {texture.height}, {texture.dimension}, {texture.graphicsFormat}";
            if (texture.width > 2048 || texture.height > 2048) Warn(detail + " • Bellek bütçesini inceleyin.");
            else Pass(detail);
        }
    }
}
