using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace TheLastSignal.EditorTools
{
    /// <summary>
    /// QUALITY-02 chapter atmosphere: applies per-chapter environment settings (ambient, fog, sky,
    /// environment reflection), the Main Camera post-processing flags, an "Atmosphere" root with global
    /// Volumes, box-projected reflection probes and optional fill lights. Idempotent: running it again
    /// updates the same assets and objects. It never edits Environment, Lighting, Markers, NavMesh or
    /// Gameplay objects, except the Awakening generator toggle, which gains the two power Volumes.
    /// </summary>
    public static class ChapterAtmosphereSetup
    {
        private const string ScenesFolder = "Assets/_Game/Scenes";
        private const string RenderingFolder = "Assets/_Game/Art/Rendering";
        private const string RootName = "Atmosphere";

        private sealed class ProbeSpec
        {
            public Vector3 Position; public Vector3 BoxCenterOffset; public Vector3 BoxSize; public bool BoxProjection;
        }

        private sealed class FillLight
        {
            public string Name; public Vector3 Euler; public Color Color; public float Intensity;
        }

        private sealed class Chapter
        {
            public string Scene;
            public string SkyMaterial; // null keeps a solid colour clear (interiors).
            public Color SkyColor, EquatorColor, GroundColor;
            public float AmbientScale = 1f; // Linear multiplier: the hex colours are authored in sRGB and read too dark in linear.
            public Color FogColor; public float FogDensity;
            public float ReflectionIntensity = 1f;
            public ProbeSpec[] Probes;
            public FillLight[] Lights = new FillLight[0];
            public bool PickupAccents; // Small warm lights above pickups for readability in dark interiors.
            public System.Action<VolumeProfile> Base;
            public System.Action<VolumeProfile> PowerOff; // Awakening only.
            public System.Action<VolumeProfile> PowerOn;
        }

        [MenuItem("The Last Signal/Visual/Apply Atmosphere To All Chapters")]
        public static void ApplyAll()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode)
            {
                Debug.LogError("[ChapterAtmosphere] Leave Play Mode first.");
                return;
            }
            if (EditorSceneManager.GetActiveScene().isDirty)
            {
                Debug.LogError("[ChapterAtmosphere] Save or discard the open scene first.");
                return;
            }
            string start = EditorSceneManager.GetActiveScene().path;
            ConfigurePipeline();
            foreach (Chapter chapter in Chapters())
                Apply(chapter);
            AssetDatabase.SaveAssets();
            if (!string.IsNullOrEmpty(start))
                EditorSceneManager.OpenScene(start);
        }

        [MenuItem("The Last Signal/Visual/Apply Atmosphere To Open Chapter")]
        public static void ApplyOpenChapter()
        {
            var active = EditorSceneManager.GetActiveScene();
            if (EditorApplication.isPlayingOrWillChangePlaymode || active.isDirty)
            {
                Debug.LogError("[ChapterAtmosphere] Leave Play Mode and save or discard the open scene first.");
                return;
            }
            foreach (Chapter chapter in Chapters())
            {
                if (chapter.Scene != active.name)
                    continue;
                ConfigurePipeline();
                Apply(chapter);
                AssetDatabase.SaveAssets();
                return;
            }
            Debug.LogError($"[ChapterAtmosphere] {active.name} is not a chapter scene.");
        }

        private static void ConfigurePipeline()
        {
            // HDR grading keeps ACES and bloom in high precision. Changed only if needed.
            if (GraphicsSettings.currentRenderPipeline is UniversalRenderPipelineAsset urp && urp.colorGradingMode != ColorGradingMode.HighDynamicRange)
            {
                urp.colorGradingMode = ColorGradingMode.HighDynamicRange;
                EditorUtility.SetDirty(urp);
            }

            // Less plastic: lower smoothness on the NPC bodies and the hospital floor.
            SetSmoothness("Assets/_Game/Art/Materials/M_Runner.mat", 0.32f);
            SetSmoothness("Assets/_Game/Art/Materials/M_Listener.mat", 0.32f);
            SetBaseColor("Assets/_Game/Art/Materials/M_Listener.mat", Hex("72869C")); // Was 526173: lost against dark corridors.
            SetSmoothness("Assets/_Game/Art/Materials/Greybox/M_GB_HospitalFloor.mat", 0.42f);
        }

        private static void SetBaseColor(string path, Color value)
        {
            var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (!mat || !mat.HasProperty("_BaseColor"))
            {
                Debug.LogError($"[ChapterAtmosphere] Material missing: {path}");
                return;
            }
            if (mat.GetColor("_BaseColor") != value)
            {
                mat.SetColor("_BaseColor", value);
                if (mat.HasProperty("_Color"))
                    mat.SetColor("_Color", value);
                EditorUtility.SetDirty(mat);
            }
        }

        private static void ApplyPickupAccents(Chapter c, GameObject root)
        {
            Transform existing = root.transform.Find("PickupAccents");
            if (existing)
                Object.DestroyImmediate(existing.gameObject);
            if (!c.PickupAccents)
                return;
            var group = new GameObject("PickupAccents").transform;
            group.SetParent(root.transform, false);
            // Positions are read from the pickups; the pickups themselves are not modified.
            foreach (var pickup in Object.FindObjectsByType<Interaction.Pickup>(FindObjectsInactive.Include, FindObjectsSortMode.InstanceID))
            {
                var t = new GameObject("Accent_" + pickup.name).transform;
                t.SetParent(group, false);
                t.position = pickup.transform.position + Vector3.up * 1.1f;
                var light = t.gameObject.AddComponent<Light>();
                light.type = LightType.Point;
                light.color = Hex("FFD9A0");
                light.intensity = 0.6f;
                light.range = 2.4f;
                light.shadows = LightShadows.None;
                light.lightmapBakeType = LightmapBakeType.Realtime;
            }
        }

        private static void SetSmoothness(string path, float value)
        {
            var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (!mat || !mat.HasProperty("_Smoothness"))
            {
                Debug.LogError($"[ChapterAtmosphere] Material missing: {path}");
                return;
            }
            if (!Mathf.Approximately(mat.GetFloat("_Smoothness"), value))
            {
                mat.SetFloat("_Smoothness", value);
                EditorUtility.SetDirty(mat);
            }
        }

        private static IEnumerable<Chapter> Chapters()
        {
            yield return new Chapter
            {
                // Abandoned city: cold smoggy night, warm fire glow at the far end of the street leads to the hospital.
                Scene = "ForgottenCity",
                SkyMaterial = RenderingFolder + "/Sky/M_Sky_ForgottenCity.mat",
                SkyColor = Hex("2C3742"), EquatorColor = Hex("1F252A"), GroundColor = Hex("0E0F10"), AmbientScale = 3.2f,
                FogColor = Hex("111517"), FogDensity = 0.024f,
                Probes = new[]
                {
                    Probe(0f, 2.5f, 20f, 48f, 20f, 46f, 6f), Probe(0f, 2.5f, 61f, 48f, 20f, 38f, 6f), Probe(0f, 2.5f, 102f, 48f, 20f, 44f, 6f)
                },
                Lights = new[] { new FillLight { Name = "Light_DistantFireFill", Euler = new Vector3(10f, 180f, 0f), Color = Hex("FF9A5A"), Intensity = 0.16f } },
                Base = p =>
                {
                    Tonemap(p);
                    var ca = p.Add<ColorAdjustments>(); ca.postExposure.Override(2.5f); ca.contrast.Override(17f); ca.saturation.Override(-22f); ca.colorFilter.Override(new Color(0.96f, 1f, 1f));
                    var wb = p.Add<WhiteBalance>(); wb.temperature.Override(-6f); wb.tint.Override(2f);
                    var st = p.Add<SplitToning>(); st.shadows.Override(Tone(0.43f, 0.53f, 0.56f)); st.highlights.Override(Tone(0.60f, 0.53f, 0.45f)); st.balance.Override(-15f);
                    Bloom(p, 0.95f, 0.65f, 0.72f, new Color(1f, 0.9f, 0.8f));
                    Vignette(p, 0.32f, 0.45f, Color.black);
                    Grain(p, FilmGrainLookup.Medium1, 0.18f);
                }
            };
            yield return new Chapter
            {
                // Hospital: sickly green-grey, crushed but readable shadows, grain and a heavier vignette.
                Scene = "SilentHospital",
                SkyColor = Hex("202C2A"), EquatorColor = Hex("121918"), GroundColor = Hex("080A09"), AmbientScale = 3.2f,
                FogColor = Hex("0B100F"), FogDensity = 0.042f,
                PickupAccents = true,
                Probes = new[]
                {
                    Probe(0f, 1.6f, 11f, 32f, 8.6f, 22.5f, 2.6f), Probe(0f, 1.6f, 33f, 32f, 8.6f, 22f, 2.6f), Probe(0f, 1.6f, 55f, 32f, 8.6f, 22.5f, 2.6f)
                },
                Base = p =>
                {
                    Tonemap(p);
                    var ca = p.Add<ColorAdjustments>(); ca.postExposure.Override(1.95f); ca.contrast.Override(22f); ca.saturation.Override(-38f); ca.colorFilter.Override(Hex("E6F2EC"));
                    var wb = p.Add<WhiteBalance>(); wb.temperature.Override(-8f); wb.tint.Override(-3f);
                    var st = p.Add<SplitToning>(); st.shadows.Override(Tone(0.42f, 0.54f, 0.50f)); st.highlights.Override(Tone(0.52f, 0.56f, 0.53f)); st.balance.Override(-25f);
                    Bloom(p, 0.9f, 0.9f, 0.6f, Color.white);
                    Vignette(p, 0.42f, 0.5f, Hex("050807"));
                    Grain(p, FilmGrainLookup.Medium3, 0.32f);
                    var ch = p.Add<ChromaticAberration>(); ch.intensity.Override(0.12f);
                }
            };
            yield return new Chapter
            {
                // Generator building: red emergency tension before power, cleaner neutral light after.
                Scene = "Awakening",
                SkyColor = Hex("1C1A1E"), EquatorColor = Hex("141214"), GroundColor = Hex("080707"), AmbientScale = 3f,
                FogColor = Hex("0D0D0F"), FogDensity = 0.035f,
                Probes = new[]
                {
                    Probe(0f, 2f, 10f, 28.3f, 16.2f, 20.3f, 6f), Probe(0f, 2f, 25f, 28.3f, 16.2f, 10f, 6f), Probe(0f, 2f, 42f, 28.3f, 16.2f, 24f, 6f)
                },
                Base = p =>
                {
                    Tonemap(p);
                    Bloom(p, 0.9f, 0.85f, 0.68f, Color.white);
                    Grain(p, FilmGrainLookup.Medium2, 0.28f);
                },
                PowerOff = p =>
                {
                    var ca = p.Add<ColorAdjustments>(); ca.postExposure.Override(3.1f); ca.contrast.Override(24f); ca.saturation.Override(-20f); ca.colorFilter.Override(Hex("FFF0EC"));
                    var wb = p.Add<WhiteBalance>(); wb.temperature.Override(3f);
                    var st = p.Add<SplitToning>(); st.shadows.Override(Tone(0.53f, 0.46f, 0.45f)); st.highlights.Override(Tone(0.58f, 0.50f, 0.46f)); st.balance.Override(-10f);
                    Vignette(p, 0.42f, 0.5f, Hex("120404"));
                    var ch = p.Add<ChromaticAberration>(); ch.intensity.Override(0.18f);
                },
                PowerOn = p =>
                {
                    var ca = p.Add<ColorAdjustments>(); ca.postExposure.Override(2.8f); ca.contrast.Override(14f); ca.saturation.Override(-8f); ca.colorFilter.Override(Hex("F4F8FF"));
                    var wb = p.Add<WhiteBalance>(); wb.temperature.Override(-4f);
                    var st = p.Add<SplitToning>(); st.shadows.Override(Tone(0.46f, 0.50f, 0.54f)); st.highlights.Override(Tone(0.55f, 0.53f, 0.48f)); st.balance.Override(0f);
                    Vignette(p, 0.24f, 0.45f, Color.black);
                    var ch = p.Add<ChromaticAberration>(); ch.intensity.Override(0.04f);
                }
            };
            yield return new Chapter
            {
                // Final rooftop: teal and amber pre-dawn, strong horizon ahead, cool moonlight behind.
                Scene = "LastSignal",
                SkyMaterial = RenderingFolder + "/Sky/M_Sky_LastSignal.mat",
                SkyColor = Hex("2A3A55"), EquatorColor = Hex("2A2A33"), GroundColor = Hex("0E1014"), AmbientScale = 2f,
                FogColor = Hex("161C25"), FogDensity = 0.014f,
                Probes = new[] { Probe(0f, 13.5f, 16f, 32f, 10f, 32f, 0f, false) },
                Lights = new[] { new FillLight { Name = "Light_HorizonRim", Euler = new Vector3(6f, 194f, 0f), Color = Hex("FFA868"), Intensity = 0.35f } },
                Base = p =>
                {
                    Tonemap(p);
                    var ca = p.Add<ColorAdjustments>(); ca.postExposure.Override(2.4f); ca.contrast.Override(16f); ca.saturation.Override(-5f);
                    var wb = p.Add<WhiteBalance>(); wb.temperature.Override(-3f);
                    var st = p.Add<SplitToning>(); st.shadows.Override(Tone(0.40f, 0.50f, 0.60f)); st.highlights.Override(Tone(0.64f, 0.53f, 0.42f)); st.balance.Override(-10f);
                    Bloom(p, 0.9f, 0.9f, 0.75f, new Color(1f, 0.92f, 0.85f));
                    Vignette(p, 0.3f, 0.5f, Color.black);
                    Grain(p, FilmGrainLookup.Thin2, 0.15f);
                }
            };
        }

        private static void Apply(Chapter c)
        {
            string scenePath = $"{ScenesFolder}/{c.Scene}.unity";
            var scene = EditorSceneManager.OpenScene(scenePath, OpenSceneMode.Single);

            // Environment lighting. Ambient stays a live trilight gradient (no lighting bake needed).
            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = c.SkyColor * c.AmbientScale;
            RenderSettings.ambientEquatorColor = c.EquatorColor * c.AmbientScale;
            RenderSettings.ambientGroundColor = c.GroundColor * c.AmbientScale;
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.ExponentialSquared;
            RenderSettings.fogColor = c.FogColor;
            RenderSettings.fogDensity = c.FogDensity;
            RenderSettings.skybox = c.SkyMaterial != null ? AssetDatabase.LoadAssetAtPath<Material>(c.SkyMaterial) : null;

            Camera cam = Camera.main;
            if (cam)
            {
                cam.clearFlags = RenderSettings.skybox ? CameraClearFlags.Skybox : CameraClearFlags.SolidColor;
                cam.backgroundColor = c.FogColor;
                var data = cam.GetUniversalAdditionalCameraData();
                data.renderPostProcessing = true;
                data.antialiasing = AntialiasingMode.SubpixelMorphologicalAntiAliasing;
                data.antialiasingQuality = AntialiasingQuality.High;
                data.dithering = true;
                EditorUtility.SetDirty(cam);
                EditorUtility.SetDirty(data);
            }
            else
            {
                Debug.LogError($"[ChapterAtmosphere] {c.Scene}: no Main Camera.");
            }

            GameObject root = FindRoot(scene, RootName) ?? new GameObject(RootName);
            root.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);

            string profileFolder = $"{RenderingFolder}/Volumes";
            Directory.CreateDirectory(profileFolder);
            Volume baseVolume = EnsureVolume(root, "Volume_Global", 0f, $"{profileFolder}/VP_{c.Scene}.asset", c.Base);
            baseVolume.gameObject.SetActive(true);
            if (c.PowerOff != null)
            {
                Volume off = EnsureVolume(root, "Volume_PowerOff", 10f, $"{profileFolder}/VP_{c.Scene}_PowerOff.asset", c.PowerOff);
                Volume on = EnsureVolume(root, "Volume_PowerOn", 20f, $"{profileFolder}/VP_{c.Scene}_PowerOn.asset", c.PowerOn);
                off.gameObject.SetActive(true);
                on.gameObject.SetActive(false);
                WireGeneratorToggle(on.gameObject, off.gameObject);
            }

            foreach (FillLight spec in c.Lights)
            {
                Transform t = root.transform.Find(spec.Name) ?? new GameObject(spec.Name).transform;
                t.SetParent(root.transform, false);
                t.localRotation = Quaternion.Euler(spec.Euler);
                if (!t.TryGetComponent(out Light light))
                    light = t.gameObject.AddComponent<Light>();
                light.type = LightType.Directional;
                light.color = spec.Color;
                light.intensity = spec.Intensity;
                light.shadows = LightShadows.None;
                light.lightmapBakeType = LightmapBakeType.Realtime;
            }

            ApplyPickupAccents(c, root);
            BakeProbes(c, root);
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            Debug.Log($"[ChapterAtmosphere] {c.Scene} applied.");
        }

        private static void BakeProbes(Chapter c, GameObject root)
        {
            string folder = $"{RenderingFolder}/Reflections/{c.Scene}";
            Directory.CreateDirectory(folder);
            var probes = new List<ReflectionProbe>();
            for (int i = 0; i < c.Probes.Length; i++)
            {
                ProbeSpec spec = c.Probes[i];
                string name = $"ReflectionProbe_{i + 1:00}";
                Transform t = root.transform.Find(name) ?? new GameObject(name).transform;
                t.SetParent(root.transform, false);
                t.position = spec.Position;
                if (!t.TryGetComponent(out ReflectionProbe probe))
                    probe = t.gameObject.AddComponent<ReflectionProbe>();
                probe.mode = ReflectionProbeMode.Custom;
                probe.resolution = 128;
                probe.hdr = true;
                probe.boxProjection = spec.BoxProjection;
                probe.center = spec.BoxCenterOffset;
                probe.size = spec.BoxSize;
                probe.blendDistance = 1.5f;
                probe.nearClipPlane = 0.1f;
                probe.farClipPlane = 300f;
                probe.cullingMask = ~0;
                probes.Add(probe);
            }

            // The environment reflection defaults to Unity's built-in daylight sky, which made windows and
            // metal glow blue at night. Use the chapter's own capture instead.
            RenderSettings.defaultReflectionMode = DefaultReflectionMode.Custom;
            RenderSettings.reflectionIntensity = c.ReflectionIntensity;
            for (int pass = 0; pass < 2; pass++) // Second pass lets probes see each other's result.
            {
                for (int i = 0; i < probes.Count; i++)
                {
                    string path = $"{folder}/RP_{c.Scene}_{i + 1:00}.exr";
                    if (!Lightmapping.BakeReflectionProbe(probes[i], path))
                    {
                        Debug.LogError($"[ChapterAtmosphere] {c.Scene}: probe bake failed for {path}.");
                        continue;
                    }
                    AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);
                    probes[i].customBakedTexture = AssetDatabase.LoadAssetAtPath<Cubemap>(path);
                }
                Cubemap env = probes.Count > 0 ? probes[probes.Count / 2].customBakedTexture as Cubemap : null;
                RenderSettings.customReflectionTexture = env;
            }
        }

        private static Volume EnsureVolume(GameObject root, string name, float priority, string profilePath, System.Action<VolumeProfile> build)
        {
            Transform t = root.transform.Find(name) ?? new GameObject(name).transform;
            t.SetParent(root.transform, false);
            if (!t.TryGetComponent(out Volume volume))
                volume = t.gameObject.AddComponent<Volume>();
            volume.isGlobal = true;
            volume.priority = priority;
            volume.weight = 1f;
            volume.sharedProfile = BuildProfile(profilePath, build);
            EditorUtility.SetDirty(volume);
            return volume;
        }

        private static VolumeProfile BuildProfile(string path, System.Action<VolumeProfile> build)
        {
            var profile = AssetDatabase.LoadAssetAtPath<VolumeProfile>(path);
            if (!profile)
            {
                profile = ScriptableObject.CreateInstance<VolumeProfile>();
                AssetDatabase.CreateAsset(profile, path);
            }
            // Rebuild the component list in place so the profile GUID stays stable.
            foreach (VolumeComponent old in profile.components.ToArray())
                Object.DestroyImmediate(old, true);
            profile.components.Clear();
            build(profile);
            foreach (VolumeComponent component in profile.components)
            {
                component.hideFlags = HideFlags.HideInInspector | HideFlags.HideInHierarchy;
                AssetDatabase.AddObjectToAsset(component, profile);
            }
            EditorUtility.SetDirty(profile);
            AssetDatabase.SaveAssetIfDirty(profile);
            return profile;
        }

        private static void WireGeneratorToggle(GameObject powerOn, GameObject powerOff)
        {
            var toggles = Object.FindObjectsByType<Interaction.SwitchActivationToggle>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            if (toggles.Length != 1)
            {
                Debug.LogError($"[ChapterAtmosphere] Awakening: expected one SwitchActivationToggle, found {toggles.Length}.");
                return;
            }
            var so = new SerializedObject(toggles[0]);
            AddUnique(so.FindProperty("enableOnActivate"), powerOn);
            AddUnique(so.FindProperty("disableOnActivate"), powerOff);
            so.ApplyModifiedProperties();
        }

        private static void AddUnique(SerializedProperty array, Object value)
        {
            for (int i = 0; i < array.arraySize; i++)
                if (array.GetArrayElementAtIndex(i).objectReferenceValue == value)
                    return;
            array.InsertArrayElementAtIndex(array.arraySize);
            array.GetArrayElementAtIndex(array.arraySize - 1).objectReferenceValue = value;
        }

        private static GameObject FindRoot(UnityEngine.SceneManagement.Scene scene, string name)
        {
            foreach (GameObject go in scene.GetRootGameObjects())
                if (go.name == name)
                    return go;
            return null;
        }

        private static ProbeSpec Probe(float x, float y, float z, float sx, float sy, float sz, float boxCenterY, bool box = true)
        {
            return new ProbeSpec
            {
                Position = new Vector3(x, y, z), BoxCenterOffset = new Vector3(0f, boxCenterY, 0f),
                BoxSize = new Vector3(sx, sy, sz), BoxProjection = box
            };
        }

        private static void Tonemap(VolumeProfile p)
        {
            var t = p.Add<Tonemapping>(); t.mode.Override(TonemappingMode.ACES);
        }

        private static void Bloom(VolumeProfile p, float threshold, float intensity, float scatter, Color tint)
        {
            var b = p.Add<UnityEngine.Rendering.Universal.Bloom>();
            b.threshold.Override(threshold); b.intensity.Override(intensity); b.scatter.Override(scatter); b.tint.Override(tint);
            b.highQualityFiltering.Override(false);
        }

        private static void Vignette(VolumeProfile p, float intensity, float smoothness, Color color)
        {
            var v = p.Add<UnityEngine.Rendering.Universal.Vignette>();
            v.intensity.Override(intensity); v.smoothness.Override(smoothness); v.color.Override(color); v.rounded.Override(false);
        }

        private static void Grain(VolumeProfile p, FilmGrainLookup type, float intensity)
        {
            var g = p.Add<FilmGrain>(); g.type.Override(type); g.intensity.Override(intensity); g.response.Override(0.8f);
        }

        // Split toning uses a soft-light blend: 0.5 grey is neutral, darker tints darken the whole image.
        private static Color Tone(float r, float g, float b) => new Color(r, g, b, 1f);

        private static Color Hex(string hex)
        {
            ColorUtility.TryParseHtmlString("#" + hex, out Color c);
            return c;
        }
    }
}
