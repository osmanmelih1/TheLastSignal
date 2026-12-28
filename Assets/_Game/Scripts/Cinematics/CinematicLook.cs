using System.Collections.Generic;
using TheLastSignal.UI;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.UI;

namespace TheLastSignal.Cinematics
{
    /// <summary>
    /// Light, grade, focus, black and title of one cinematic. Everything stands in objects of its own that exist only while
    /// it runs: the lights and the Volume of the chapter are never touched.
    /// </summary>
    internal sealed class CinematicLook
    {
        private struct Lamp
        {
            public float From, To, Start, End, Range;
            public bool Sky;
            public Vector3 At;
            public Color Color;
        }

        private struct Focus
        {
            public bool On;
            public string Bone; // null: a fixed distance
            public float Distance, Aperture, Length;
        }

        private const float AboveEveryChapter = 9000f;
        private readonly GameObject root;
        private readonly Volume volume;
        private readonly VolumeProfile profile;
        private readonly ShadowsMidtonesHighlights tones;
        private readonly ColorAdjustments grade;
        private readonly DepthOfField depth;
        private readonly Light sky, face;
        private readonly List<Lamp> lamps = new();
        private readonly Dictionary<string, Focus> focus = new();
        private readonly List<(float at, float black)> curtain = new();
        private readonly Image black;
        private readonly CanvasGroup title;
        private readonly CanvasGroup hint;
        private readonly float titleFrom, titleIn;
        private readonly float stops;

        internal float Black => black.color.a;
        internal float TitleAlpha => title ? title.alpha : 0f;
        internal float Weight => volume.weight;
        internal float Sky => sky.enabled ? sky.intensity : 0f;
        internal bool Sharpens => depth.active && depth.mode.value != DepthOfFieldMode.Off;

        /// <param name="stops">Exposure of the chapter's own grade. The table gives a difference to it.</param>
        internal CinematicLook(CinematicReel reel, Transform aircraft, float stops)
        {
            this.stops = stops;
            root = new GameObject("Cinematic look");
            volume = root.AddComponent<Volume>();
            volume.isGlobal = true;
            volume.priority = AboveEveryChapter;
            volume.weight = 0f;
            volume.sharedProfile = reel.Look;
            profile = volume.profile; // a copy, so the asset keeps its values
            profile.TryGet(out tones);
            profile.TryGet(out grade);
            profile.TryGet(out depth);
            sky = Make("Sky fill", LightType.Directional, null);
            face = Make("Face fill", LightType.Point, aircraft);

            var table = new CinematicTable(reel.Lights);
            for (int i = 0; i < table.Count; i++)
                lamps.Add(new Lamp
                {
                    From = table.Number(i, "bas"), To = table.Number(i, "son"), Sky = table.Text(i, "tur").StartsWith("Directional"),
                    At = table.Vector(i, "x", "y", "z"), Color = new Color(table.Number(i, "r"), table.Number(i, "g"), table.Number(i, "b")),
                    Range = table.Number(i, "menzil"), Start = table.Number(i, "siddet_bas"), End = table.Number(i, "siddet_son")
                });
            table = new CinematicTable(reel.Focus);
            for (int i = 0; i < table.Count; i++)
            {
                string target = table.Text(i, "odak_hedefi");
                focus[table.Text(i, "cekim")] = new Focus
                {
                    On = target.Length > 0, Bone = target.StartsWith("Morgan") ? "Morgan" : target.StartsWith("Tony") ? "Tony" : null,
                    Distance = table.Number(i, "sabit_mesafe_m"), Aperture = table.Number(i, "diyafram_f"), Length = table.Number(i, "odak_uzunlugu_mm")
                };
            }
            table = new CinematicTable(reel.Black);
            for (int i = 0; i < table.Count; i++) curtain.Add((table.Number(i, "t"), table.Number(i, "siyahlik")));

            // Under the interface of the session, so subtitles, pause and the end screens stay on top of the black.
            var screen = new GameObject("Screen");
            screen.transform.SetParent(root.transform, false);
            UiTheme.SetupCanvas(screen, 190);
            Object.Destroy(screen.GetComponent<GraphicRaycaster>());
            table = new CinematicTable(reel.Title);
            if (table.Count > 0)
            {
                titleFrom = table.Number(0, "bas");
                titleIn = Mathf.Max(0.05f, table.Number(0, "belirme"));
                title = Title(screen.transform, table);
            }
            black = UiTheme.Fill("Black", screen.transform, Color.black);
            hint = UiTheme.Rect("Skip", screen.transform).gameObject.AddComponent<CanvasGroup>();
            UiTheme.Place((RectTransform)hint.transform, new Vector2(1f, 0f), new Vector2(1f, 0f), new Vector2(-48f, 36f), new Vector2(240f, 28f));
            Text key = UiTheme.Label("Text", hint.transform, "X  skip", 18, TextAnchor.LowerRight, UiTheme.Muted);
            UiTheme.Stretch(key.rectTransform);
            key.gameObject.AddComponent<Shadow>().effectDistance = new Vector2(1f, -1f);
            hint.alpha = 0f;
        }

        private Light Make(string name, LightType kind, Transform parent)
        {
            Light light = new GameObject(name).AddComponent<Light>();
            light.transform.SetParent(parent ? parent : root.transform, false);
            light.type = kind;
            light.shadows = LightShadows.None;
            light.renderMode = LightRenderMode.ForcePixel;
            light.enabled = false;
            return light;
        }

        private static CanvasGroup Title(Transform screen, CinematicTable table)
        {
            int size = Mathf.RoundToInt(UiTheme.Reference.y * table.Number(0, "boy_oran", 0.06f));
            var color = new Color(table.Number(0, "r", 1f), table.Number(0, "g", 1f), table.Number(0, "b", 1f), table.Number(0, "a", 1f));
            RectTransform row = UiTheme.Spaced("Title", screen, table.Text(0, "metin"), size, table.Number(0, "harf_araligi", 0.3f), TextAnchor.MiddleCenter,
                color, FontStyle.Normal, table.Number(0, "golge") > 0f);
            row.anchorMin = row.anchorMax = new Vector2(table.Number(0, "x_oran", 0.5f), table.Number(0, "y_oran_alttan", 0.8f));
            row.pivot = new Vector2(0.5f, 0.5f);
            row.sizeDelta = new Vector2(UiTheme.Reference.x, size * 1.4f);
            var group = row.gameObject.AddComponent<CanvasGroup>();
            group.alpha = 0f;
            group.blocksRaycasts = group.interactable = false;
            return group;
        }

        internal void Hold(float alpha) => black.color = new Color(0f, 0f, 0f, alpha);

        private float Curtain(float second)
        {
            if (curtain.Count == 0) return 0f;
            for (int i = curtain.Count - 1; i >= 0; i--)
                if (second >= curtain[i].at)
                    return i + 1 == curtain.Count ? curtain[i].black
                        : Mathf.Lerp(curtain[i].black, curtain[i + 1].black, Mathf.InverseLerp(curtain[i].at, curtain[i + 1].at, second));
            return curtain[0].black;
        }

        /// <param name="strength">1 while the cinematic runs. Below that everything goes out together after a skip.</param>
        internal void Show(float second, in CameraFrame frame, bool directed, float strength = 1f)
        {
            bool skyNow = false, faceNow = false;
            float glow = 1f; // how much of the sky fill is left; the grade leaves the picture together with it
            foreach (Lamp lamp in lamps)
            {
                if (second < lamp.From || second >= lamp.To) continue;
                float t = Mathf.InverseLerp(lamp.From, lamp.To, second);
                Light light = lamp.Sky ? sky : face;
                light.intensity = strength * Mathf.Lerp(lamp.Start, lamp.End, lamp.Sky ? Mathf.SmoothStep(0f, 1f, t) : t);
                light.color = lamp.Color;
                if (lamp.Sky)
                {
                    light.transform.rotation = Quaternion.Euler(lamp.At);
                    glow = lamp.Start > 0f ? Mathf.Lerp(lamp.Start, lamp.End, Mathf.SmoothStep(0f, 1f, t)) / lamp.Start : 1f;
                }
                else
                {
                    light.transform.localPosition = lamp.At;
                    light.range = lamp.Range;
                }
                skyNow |= lamp.Sky;
                faceNow |= !lamp.Sky;
            }
            bool graded = lamps.Exists(l => l.Sky);
            sky.enabled = skyNow;
            face.enabled = faceNow;
            if (directed)
            {
                // The table holds the grade already on its way out; the weight does that here, also after the hand-over.
                volume.weight = graded ? (skyNow ? glow : 0f) * strength : strength;
                float back = graded && glow > 0.01f ? 1f / glow : 1f;
                if (tones)
                {
                    tones.active = graded;
                    tones.shadows.Override(new Vector4(1f, 0.97f, 0.92f, frame.ShadowLift * back));
                }
                if (grade)
                {
                    grade.active = graded;
                    grade.postExposure.Override(stops + frame.Exposure * back);
                }
                Hold(Curtain(second));
                if (title) title.alpha = Mathf.Clamp01((second - titleFrom) / titleIn);
                hint.alpha = Mathf.Clamp01(second - 0.8f) * Mathf.Clamp01((5.5f - second) / 0.6f) * 0.8f;
            }
            else
            {
                volume.weight = skyNow ? glow * strength : 0f;
                hint.alpha = 0f;
                if (title) title.alpha = 0f;
                Blur(false);
            }
        }

        private void Blur(bool on)
        {
            if (!depth) return;
            depth.active = on;
            depth.mode.Override(on ? DepthOfFieldMode.Bokeh : DepthOfFieldMode.Off);
        }

        /// <summary>The lens of this shot. The distance is measured along the view, as the shader does.</summary>
        internal void Sharpen(string shot, Transform view, System.Func<string, Transform> head)
        {
            bool on = focus.TryGetValue(shot, out Focus lens) && lens.On && depth;
            Transform bone = on && lens.Bone != null ? head(lens.Bone) : null;
            if (on && lens.Bone != null && !bone) on = false;
            Blur(on);
            if (!on) return;
            depth.focusDistance.Override(Mathf.Max(0.1f, bone ? Vector3.Dot(bone.position - view.position, view.forward) : lens.Distance));
            depth.aperture.Override(lens.Aperture);
            depth.focalLength.Override(lens.Length);
        }

        internal void Dispose()
        {
            if (face) Object.Destroy(face.gameObject);
            if (profile) Object.Destroy(profile);
            if (root) Object.Destroy(root);
        }

        /// <summary>Only the black stays, behind the screen that follows.</summary>
        internal void KeepBlack()
        {
            Hold(1f);
            Blur(false);
            volume.weight = 0f;
            sky.enabled = false;
            if (face) Object.Destroy(face.gameObject);
            if (title) title.alpha = 0f;
            hint.alpha = 0f;
        }
    }
}
