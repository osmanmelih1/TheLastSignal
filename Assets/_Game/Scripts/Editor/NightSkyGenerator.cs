using System.IO;
using UnityEditor;
using UnityEngine;

namespace TheLastSignal.EditorTools
{
    /// <summary>
    /// Generates the procedural night sky panoramas used by the outdoor chapters (QUALITY-02).
    /// Everything is computed from code: gradient, horizon glow, cloud layer, stars, moon and a distant
    /// city skyline. No external texture is used. The output is a lat-long PNG for the built-in
    /// Skybox/Panoramic shader plus its material. Re-running overwrites the textures in place, so GUIDs
    /// and scene references are kept.
    /// </summary>
    public static class NightSkyGenerator
    {
        private const string OutputFolder = "Assets/_Game/Art/Rendering/Sky";
        private const int Width = 4096;
        private const int Height = 2048;

        private sealed class Preset
        {
            public string Name;
            public int Seed;
            public Color Zenith, Mid, Horizon, GroundHaze;
            public Color Glow; public float GlowStrength, GlowWidthDeg, GlowFocus;
            public Vector3 GlowDirection;
            public Color BackGlow; public float BackGlowStrength;
            public Color CloudDark, CloudLit; public float CloudCover, CloudOpacity, CloudScale;
            public float StarDensity, StarBrightness;
            public Vector3 MoonDirection; public Color MoonColor; public float MoonDisc, MoonHalo, MoonVisible;
            public Color SkylineNear, SkylineFar; public float SkylineMaxDeg, WindowChance;
            public Color WindowColor; public float FireCount; public bool Beacons;
            public float Exposure;
        }

        [MenuItem("The Last Signal/Visual/Regenerate Night Skies")]
        public static void GenerateAll()
        {
            Directory.CreateDirectory(OutputFolder);
            foreach (Preset preset in Presets())
                Generate(preset);
            AssetDatabase.SaveAssets();
        }

        private static Preset[] Presets()
        {
            // Moon directions follow the existing scene moonlights (the sky only shows where the light comes from).
            Vector3 cityMoon = -(Quaternion.Euler(32f, 325f, 0f) * Vector3.forward);
            Vector3 roofMoon = -(Quaternion.Euler(40f, 150f, 0f) * Vector3.forward);
            return new[]
            {
                new Preset
                {
                    // Abandoned city: low smog ceiling, distant fires ahead (towards the hospital) guide the player.
                    Name = "ForgottenCity", Seed = 1931,
                    Zenith = Hex("0B0F14"), Mid = Hex("161C22"), Horizon = Hex("2B3236"), GroundHaze = Hex("0B0D0F"),
                    Glow = Hex("A8602C"), GlowStrength = 0.55f, GlowWidthDeg = 7f, GlowFocus = 3f, GlowDirection = Vector3.forward,
                    BackGlow = Hex("2E3C44"), BackGlowStrength = 0.25f,
                    CloudDark = Hex("12161A"), CloudLit = Hex("5C4636"), CloudCover = 0.50f, CloudOpacity = 0.92f, CloudScale = 1.3f,
                    StarDensity = 0.00025f, StarBrightness = 0.45f,
                    MoonDirection = cityMoon, MoonColor = Hex("B8C4D6"), MoonDisc = 0.0f, MoonHalo = 0.22f, MoonVisible = 0f,
                    SkylineNear = Hex("08090B"), SkylineFar = Hex("1C2226"), SkylineMaxDeg = 5.5f, WindowChance = 0.008f,
                    WindowColor = Hex("E8A050"), FireCount = 5, Beacons = false,
                    Exposure = 1.0f
                },
                new Preset
                {
                    // Final rooftop: clear pre-dawn sky, warm band ahead (radio and landing zone), moon behind the player.
                    Name = "LastSignal", Seed = 7741,
                    Zenith = Hex("050A1A"), Mid = Hex("0F203A"), Horizon = Hex("2C4660"), GroundHaze = Hex("080C12"),
                    Glow = Hex("E3874A"), GlowStrength = 1.0f, GlowWidthDeg = 8f, GlowFocus = 2.2f, GlowDirection = new Vector3(0.25f, 0f, 1f),
                    BackGlow = Hex("5A3A5C"), BackGlowStrength = 0.35f,
                    CloudDark = Hex("0D1424"), CloudLit = Hex("C27048"), CloudCover = 0.40f, CloudOpacity = 0.85f, CloudScale = 1.0f,
                    StarDensity = 0.0011f, StarBrightness = 0.9f,
                    MoonDirection = roofMoon, MoonColor = Hex("E2EAFF"), MoonDisc = 1.15f, MoonHalo = 0.45f, MoonVisible = 1f,
                    SkylineNear = Hex("05080D"), SkylineFar = Hex("1E3044"), SkylineMaxDeg = 6.5f, WindowChance = 0.018f,
                    WindowColor = Hex("F0B060"), FireCount = 2, Beacons = true,
                    Exposure = 1.0f
                }
            };
        }

        private static void Generate(Preset p)
        {
            var rng = new System.Random(p.Seed);
            Vector3 glowDir = new Vector3(p.GlowDirection.x, 0f, p.GlowDirection.z).normalized;
            Vector3 moonDir = p.MoonDirection.normalized;
            Vector2 cloudOffset = new Vector2((float)rng.NextDouble() * 100f, (float)rng.NextDouble() * 100f);

            // Skyline depends only on azimuth, so it is precomputed per texture column.
            var nearHeight = new float[Width]; var farHeight = new float[Width];
            var nearId = new int[Width]; var nearLocal = new float[Width]; var nearCols = new int[Width];
            BuildSkyline(rng, nearHeight, nearId, nearLocal, nearCols, p.SkylineMaxDeg, 1.2f, 4.5f, 0.12f);
            var farId = new int[Width]; var farLocal = new float[Width]; var farCols = new int[Width];
            BuildSkyline(rng, farHeight, farId, farLocal, farCols, p.SkylineMaxDeg * 0.55f, 0.5f, 2.2f, 0.05f);

            var fires = new Vector2[(int)p.FireCount];
            for (int i = 0; i < fires.Length; i++)
            {
                // Fires sit mostly in the glow half of the horizon.
                float spread = (float)(rng.NextDouble() - 0.5) * 2.4f;
                float az = Mathf.Atan2(glowDir.x, glowDir.z) + spread;
                fires[i] = new Vector2(az, 0.6f + (float)rng.NextDouble() * 0.8f);
            }

            var pixels = new Color32[Width * Height];
            Color horizonSum = Color.black; int horizonSamples = 0;
            for (int py = 0; py < Height; py++)
            {
                float v = (py + 0.5f) / Height;
                float lat = (1f - v) * Mathf.PI;
                float y = Mathf.Cos(lat);
                float sinLat = Mathf.Sin(lat);
                float elevDeg = 90f - lat * Mathf.Rad2Deg;
                for (int px = 0; px < Width; px++)
                {
                    float u = (px + 0.5f) / Width;
                    float lon = (0.5f - u) * 2f * Mathf.PI; // Skybox/Panoramic lat-long convention.
                    var dir = new Vector3(sinLat * Mathf.Cos(lon), y, sinLat * Mathf.Sin(lon));
                    var flat = new Vector3(dir.x, 0f, dir.z);
                    float flatLen = flat.magnitude;
                    if (flatLen > 1e-5f) flat /= flatLen;
                    float az = Mathf.Atan2(flat.x, flat.z);

                    float facing = Mathf.Pow(Mathf.Clamp01(Vector3.Dot(flat, glowDir) * 0.5f + 0.5f), p.GlowFocus);
                    Color col;
                    if (y >= 0f)
                    {
                        float t = Mathf.Pow(y, 0.45f);
                        col = t < 0.5f ? Color.Lerp(p.Horizon, p.Mid, t * 2f) : Color.Lerp(p.Mid, p.Zenith, (t - 0.5f) * 2f);
                    }
                    else
                    {
                        col = Color.Lerp(p.Horizon * 0.45f, p.GroundHaze, Mathf.Clamp01(-y * 14f));
                    }

                    // Glow and halo fade out quickly below the horizon so the lower dome stays a dark haze.
                    float belowFade = y < 0f ? Mathf.Clamp01(1f + y * 15f) : 1f;
                    float glowBand = Mathf.Exp(-Mathf.Max(0f, elevDeg) / p.GlowWidthDeg) * belowFade;
                    col += p.Glow * (glowBand * facing * p.GlowStrength);
                    col += p.BackGlow * (Mathf.Exp(-Mathf.Max(0f, elevDeg) / (p.GlowWidthDeg * 2.2f)) * (1f - facing) * p.BackGlowStrength * belowFade);

                    float moonAngle = Mathf.Acos(Mathf.Clamp(Vector3.Dot(dir, moonDir), -1f, 1f)) * Mathf.Rad2Deg;
                    float moonHalo = (Mathf.Exp(-moonAngle / 7f) * p.MoonHalo + Mathf.Exp(-moonAngle / 1.8f) * p.MoonHalo * 0.6f) * belowFade;

                    // Stars (above the haze, hidden by cloud).
                    float star = 0f;
                    if (elevDeg > 6f && Hash(px, py, p.Seed) < p.StarDensity * (0.35f + sinLat))
                        star = p.StarBrightness * (0.3f + 0.7f * Hash(px + 7, py + 3, p.Seed)) * Mathf.Clamp01((elevDeg - 6f) / 18f);

                    // Planar cloud layer projected onto the dome.
                    float cloud = 0f;
                    if (y > -0.02f)
                    {
                        float k = p.CloudScale / (y + 0.09f);
                        float cx = dir.x * k + cloudOffset.x, cz = dir.z * k * 1.6f + cloudOffset.y;
                        float n = Fbm(cx * 0.55f, cz * 0.55f);
                        cloud = SmoothStep(p.CloudCover - 0.12f, p.CloudCover + 0.16f, n);
                        cloud *= Mathf.Clamp01((y + 0.02f) / 0.10f) * p.CloudOpacity;
                        float lit = Mathf.Clamp01(glowBand * facing * 1.6f + moonHalo * 1.2f);
                        Color cloudCol = Color.Lerp(p.CloudDark, p.CloudLit, lit);
                        cloudCol += p.MoonColor * (moonHalo * 0.35f);
                        col = Color.Lerp(col, cloudCol, cloud);
                    }

                    col += p.MoonColor * (moonHalo * (1f - cloud * 0.7f));
                    if (p.MoonVisible > 0f && moonAngle < p.MoonDisc)
                    {
                        float edge = SmoothStep(p.MoonDisc, p.MoonDisc * 0.85f, moonAngle);
                        float mare = 0.82f + 0.18f * Mathf.PerlinNoise(dir.x * 260f + 11f, dir.z * 260f + 5f);
                        col = Color.Lerp(col, p.MoonColor * (1.25f * mare), edge * (1f - cloud * 0.85f));
                    }
                    col += Color.white * (star * (1f - cloud));

                    // Distant skyline: far hazy layer, then dark near layer with sparse windows.
                    if (elevDeg < p.SkylineMaxDeg + 1f && elevDeg > -3f)
                    {
                        Color haze = Color.Lerp(p.Horizon, p.Glow, glowBand * facing * p.GlowStrength * 0.5f);
                        if (elevDeg < farHeight[px])
                            col = Color.Lerp(p.SkylineFar, haze, 0.35f);
                        if (elevDeg < nearHeight[px])
                        {
                            col = Color.Lerp(p.SkylineNear, haze, 0.12f);
                            float rowF = elevDeg / 0.32f;
                            int row = Mathf.FloorToInt(rowF);
                            int colIdx = Mathf.FloorToInt(nearLocal[px] * nearCols[px]);
                            float inCellX = nearLocal[px] * nearCols[px] - colIdx;
                            float inCellY = rowF - row;
                            if (row > 0 && inCellX > 0.3f && inCellX < 0.75f && inCellY > 0.3f && inCellY < 0.75f
                                && elevDeg < nearHeight[px] - 0.25f
                                && Hash(nearId[px] * 131 + colIdx, row, p.Seed + 17) < p.WindowChance)
                                col = Color.Lerp(col, p.WindowColor, 0.55f + 0.45f * Hash(colIdx, row + nearId[px], p.Seed));
                        }
                        if (p.Beacons && nearHeight[px] > p.SkylineMaxDeg * 0.8f && Mathf.Abs(elevDeg - nearHeight[px] - 0.15f) < 0.12f
                            && Mathf.Abs(nearLocal[px] - 0.5f) < 0.03f)
                            col = new Color(1f, 0.15f, 0.1f);
                    }

                    // Fire glows behind the skyline near the horizon.
                    foreach (Vector2 fire in fires)
                    {
                        float dAz = Mathf.DeltaAngle(az * Mathf.Rad2Deg, fire.x * Mathf.Rad2Deg);
                        float fx = dAz / (4f * fire.y), fy = (elevDeg + 0.5f) / (3.5f * fire.y);
                        float f = Mathf.Exp(-(fx * fx + fy * fy));
                        if (f > 0.002f && elevDeg > -1.5f)
                            col += new Color(0.85f, 0.38f, 0.12f) * (f * 0.45f * (elevDeg < nearHeight[px] ? 0.25f : 1f));
                    }

                    // Dither to hide 8-bit banding in the dark gradients.
                    float d = (Hash(px * 3 + 1, py * 5 + 2, p.Seed + 99) - 0.5f) * (1.6f / 255f);
                    col.r = Mathf.Clamp01(col.r + d); col.g = Mathf.Clamp01(col.g + d); col.b = Mathf.Clamp01(col.b + d); col.a = 1f;
                    pixels[py * Width + px] = col;

                    if (elevDeg > 0f && elevDeg < 3f)
                    {
                        horizonSum += col; horizonSamples++;
                    }
                }
            }

            var tex = new Texture2D(Width, Height, TextureFormat.RGB24, false);
            tex.SetPixels32(pixels);
            tex.Apply();
            string texPath = $"{OutputFolder}/T_Sky_{p.Name}.png";
            File.WriteAllBytes(texPath, tex.EncodeToPNG());
            Object.DestroyImmediate(tex);
            AssetDatabase.ImportAsset(texPath, ImportAssetOptions.ForceUpdate);
            var importer = (TextureImporter)AssetImporter.GetAtPath(texPath);
            importer.textureType = TextureImporterType.Default;
            importer.textureShape = TextureImporterShape.Texture2D;
            importer.sRGBTexture = true;
            importer.mipmapEnabled = false; // Mips cause a visible seam where the lat-long wraps.
            importer.wrapModeU = TextureWrapMode.Repeat;
            importer.wrapModeV = TextureWrapMode.Clamp;
            importer.filterMode = FilterMode.Bilinear;
            importer.maxTextureSize = Width;
            importer.textureCompression = TextureImporterCompression.CompressedHQ;
            importer.SaveAndReimport();

            string matPath = $"{OutputFolder}/M_Sky_{p.Name}.mat";
            var mat = AssetDatabase.LoadAssetAtPath<Material>(matPath);
            if (!mat)
            {
                mat = new Material(Shader.Find("Skybox/Panoramic"));
                AssetDatabase.CreateAsset(mat, matPath);
            }
            mat.SetTexture("_MainTex", AssetDatabase.LoadAssetAtPath<Texture2D>(texPath));
            mat.SetFloat("_Mapping", 1f); // Latitude-longitude layout.
            mat.SetFloat("_ImageType", 0f);
            mat.SetFloat("_Exposure", p.Exposure);
            mat.SetFloat("_Rotation", 0f);
            mat.SetColor("_Tint", new Color(0.5f, 0.5f, 0.5f, 1f));
            EditorUtility.SetDirty(mat);

            Color avg = horizonSamples > 0 ? horizonSum / horizonSamples : Color.black;
            Debug.Log($"[NightSkyGenerator] {p.Name}: {texPath}, horizon average #{ColorUtility.ToHtmlStringRGB(avg)}");
        }

        private static void BuildSkyline(System.Random rng, float[] height, int[] ids, float[] local, int[] cols,
            float maxDeg, float minWidthDeg, float maxWidthDeg, float gapChance)
        {
            float pxPerDeg = Width / 360f;
            int x = 0, id = 0;
            while (x < Width)
            {
                int w = Mathf.Max(2, Mathf.RoundToInt(Mathf.Lerp(minWidthDeg, maxWidthDeg, (float)rng.NextDouble()) * pxPerDeg));
                w = Mathf.Min(w, Width - x);
                bool gap = rng.NextDouble() < gapChance;
                bool tower = rng.NextDouble() < 0.12;
                float h = gap ? 0f
                    : tower ? maxDeg * (0.75f + 0.25f * (float)rng.NextDouble())
                    : maxDeg * (0.18f + 0.5f * Mathf.Pow((float)rng.NextDouble(), 1.3f));
                // Optional stepped upper section and antenna break up the box silhouettes.
                bool setback = !gap && rng.NextDouble() < 0.4;
                float s0 = 0.2f + 0.3f * (float)rng.NextDouble(), s1 = s0 + 0.25f + 0.25f * (float)rng.NextDouble();
                float setbackH = h * (0.12f + 0.25f * (float)rng.NextDouble());
                bool antenna = !gap && rng.NextDouble() < (tower ? 0.6 : 0.12);
                int antennaX = Mathf.RoundToInt(w * (0.3f + 0.4f * (float)rng.NextDouble()));
                float antennaH = maxDeg * (0.15f + 0.2f * (float)rng.NextDouble());
                int windowCols = Mathf.Max(2, Mathf.RoundToInt(w / (pxPerDeg * 0.32f)));
                for (int i = 0; i < w; i++)
                {
                    float l = (i + 0.5f) / w;
                    float colH = h;
                    if (setback && l > s0 && l < s1) colH += setbackH;
                    if (antenna && (i == antennaX || i == antennaX + 1)) colH += (setback ? setbackH : 0f) + antennaH;
                    height[x + i] = colH;
                    ids[x + i] = id;
                    local[x + i] = (i + 0.5f) / w;
                    cols[x + i] = windowCols;
                }
                x += w; id++;
            }
        }

        private static float Fbm(float x, float y)
        {
            float sum = 0f, amp = 0.5f, freq = 1f, norm = 0f;
            for (int o = 0; o < 5; o++)
            {
                sum += Mathf.PerlinNoise(x * freq, y * freq) * amp;
                norm += amp; amp *= 0.5f; freq *= 2.03f;
            }
            return sum / norm;
        }

        private static float Hash(int x, int y, int seed)
        {
            unchecked
            {
                uint h = (uint)(x * 374761393 + y * 668265263 + seed * 144269504);
                h = (h ^ (h >> 13)) * 1274126177u;
                h ^= h >> 16;
                return (h & 0xFFFFFF) / 16777216f;
            }
        }

        private static float SmoothStep(float a, float b, float x)
        {
            float t = Mathf.Clamp01((x - a) / (b - a));
            return t * t * (3f - 2f * t);
        }

        private static Color Hex(string hex)
        {
            ColorUtility.TryParseHtmlString("#" + hex, out Color c);
            return c;
        }
    }
}
