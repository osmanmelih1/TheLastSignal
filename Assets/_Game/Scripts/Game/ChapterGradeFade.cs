using TheLastSignal.Config;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

namespace TheLastSignal.Game
{
    /// <summary>
    /// Changes the light of one chapter into the light of its neighbour while the player walks through the shared door,
    /// in either direction: ambient, fog, colour grade, sky, key light and lamps. It follows the player's position, so
    /// stepping back restores the look, and it never moves faster than an eye adapts. Three rules keep the picture free
    /// of flashes. The grade gets brighter toward dark rooms, so whatever still shines from the brighter side is taken
    /// down by the same amount. Only one sun or moon is lit at a time, because only one of them has shadows. The sky is
    /// exchanged while the door is closed.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class ChapterGradeFade : MonoBehaviour
    {
        /// <summary>The scene-wide look of a chapter, read from its render settings and camera.</summary>
        public sealed class Look
        {
            internal AmbientMode AmbientMode;
            internal Color Sky, Equator, Ground, Fog;
            internal float FogDensity, Reflections;
            internal bool FogOn;
            internal FogMode FogMode;
            internal Material Skybox;
            internal Texture Reflection;
            internal CameraClearFlags Clear;
            internal Color Background;
            internal Light Sun;

            internal Look Copy() => (Look)MemberwiseClone();

            /// <summary>Takes ambient light, fog, reflections and, if it has one, the sky from the chapter's file. Maps stay the scene's.</summary>
            internal void Use(ChapterAtmosphere from)
            {
                AmbientMode = AmbientMode.Trilight;
                Sky = from.Sky;
                Equator = from.Equator;
                Ground = from.Ground;
                Reflections = from.Reflections;
                Fog = from.Fog;
                FogDensity = from.FogDensity;
                FogOn = from.FogDensity > 0f;
                if (from.Skybox) Skybox = from.Skybox;
                if (!Skybox) Background = from.Fog; // indoors the distance ends in the fog
            }

            /// <summary>Reads a scene that is not the active one. RenderSettings only ever shows the active scene.</summary>
            internal static Look Of(Scene scene, CameraClearFlags clear, Color background)
            {
                Scene active = SceneManager.GetActiveScene();
                bool other = active != scene;
                if (other) SceneManager.SetActiveScene(scene);
                Look look = Current(null);
                look.Clear = clear;
                look.Background = background;
                if (other) SceneManager.SetActiveScene(active);
                return look;
            }

            internal static Look Current(Camera view)
            {
                bool flat = RenderSettings.ambientMode == AmbientMode.Flat;
                return new Look
                {
                    AmbientMode = RenderSettings.ambientMode,
                    Sky = RenderSettings.ambientSkyColor,
                    Equator = flat ? RenderSettings.ambientSkyColor : RenderSettings.ambientEquatorColor,
                    Ground = flat ? RenderSettings.ambientSkyColor : RenderSettings.ambientGroundColor,
                    Fog = RenderSettings.fogColor,
                    FogOn = RenderSettings.fog,
                    FogMode = RenderSettings.fogMode,
                    FogDensity = RenderSettings.fog ? RenderSettings.fogDensity : 0f,
                    Reflections = RenderSettings.reflectionIntensity,
                    Reflection = RenderSettings.customReflectionTexture,
                    Skybox = RenderSettings.skybox,
                    Sun = RenderSettings.sun,
                    Clear = view ? view.clearFlags : CameraClearFlags.SolidColor,
                    Background = view ? view.backgroundColor : Color.black
                };
            }

            /// <summary>Writes the look as it is. Used while no doorway is open.</summary>
            internal void Apply(Camera view)
            {
                RenderSettings.ambientMode = AmbientMode;
                RenderSettings.ambientSkyColor = Sky;
                RenderSettings.ambientEquatorColor = Equator;
                RenderSettings.ambientGroundColor = Ground;
                RenderSettings.fog = FogOn;
                RenderSettings.fogMode = FogMode;
                RenderSettings.fogColor = Fog;
                RenderSettings.fogDensity = FogDensity;
                RenderSettings.customReflectionTexture = Reflection;
                RenderSettings.reflectionIntensity = Reflections;
                RenderSettings.skybox = Skybox;
                RenderSettings.sun = Sun;
                if (!view)
                    return;
                view.clearFlags = Clear;
                view.backgroundColor = Background;
            }
        }

        // The blend covers this stretch of the walk, measured from the door the player walks to.
        private const float BlendFrom = -0.5f, BlendTo = 7f;
        // On the way out into the open the eye opens before the doorstep, or the evening street would look black at first.
        private const float OutwardFrom = -3f, OutwardTo = 3.5f;
        // Where the two suns change over. Between a street and rooms the street keeps its sun until the look is nearly the
        // rooms' own, where lamps give the light: otherwise the door would open on a street without any.
        private const float SunSetsFrom = 0.72f, SunSetsTo = 0.94f;
        // Between two rooms the light changes quickly. Between the open air and rooms the eye needs longer, also for a player who runs.
        private const float FastestSeconds = 1.6f, OutdoorSeconds = 2.6f, SettleSeconds = 0.8f, LampSeconds = 1.3f;
        private static readonly int SkyExposure = Shader.PropertyToID("_Exposure");

        private static ChapterGradeFade current;

        private ChapterScene earlier, later;
        private Camera view;
        private Material sky;
        private float skyExposure, skyStops;
        private bool skyIsLater;
        /// <summary>0 = the earlier chapter's look, 1 = the later one's.</summary>
        private float blend, target;
        private float earlierGrade, earlierLamps, laterLamps;
        private bool towardLater, doorClosed;

        /// <summary>How far the light has changed into that of the chapter the player is in. 1 = nothing is changing.</summary>
        public static float Progress => !current ? 1f : current.towardLater ? current.blend : 1f - current.blend;
        internal static bool IsRunning => current;
        /// <summary>Exposure in stops that the picture is graded with now. For checks of the light.</summary>
        public static float Stops { get; private set; }

        /// <param name="inLater">True when the player walks back out of the later chapter.</param>
        internal static ChapterGradeFade Begin(ChapterScene earlier, ChapterScene later, bool inLater, Camera view)
        {
            Cancel();
            var host = new GameObject("ChapterGradeFade");
            DontDestroyOnLoad(host);
            var fade = current = host.AddComponent<ChapterGradeFade>();
            fade.earlier = earlier;
            fade.later = later;
            fade.view = view;
            fade.towardLater = inLater;
            fade.blend = fade.target = inLater ? 1f : 0f;
            // Lamps and grades start where they are: a chapter that slept is dark, the player's own is lit.
            fade.earlierGrade = Mathf.Max(0f, earlier.Lights.Grade);
            fade.earlierLamps = Mathf.Max(0f, earlier.Lights.Lamps);
            fade.laterLamps = Mathf.Max(0f, later.Lights.Lamps);
            fade.ShowSky();
            fade.Apply();
            return fade;
        }

        /// <summary>Drops a running blend, because a full scene load brings its own settings.</summary>
        internal static void Cancel()
        {
            if (current)
                Destroy(current.gameObject);
            current = null;
        }

        /// <summary>
        /// Follows the player. <paramref name="into"/> is in metres past the neighbour's door; negative before it.
        /// </summary>
        internal void Follow(bool inLater, float into)
        {
            towardLater = inLater;
            bool outward = (inLater ? earlier : later).LookNow.Skybox;
            float across = outward ? Mathf.InverseLerp(OutwardFrom, OutwardTo, into) : Mathf.InverseLerp(BlendFrom, BlendTo, into);
            target = inLater ? 1f - across : across;
        }

        /// <summary>The door behind the player is closed; the rest of the change no longer depends on where they walk.</summary>
        internal void DoorClosed(bool inLater)
        {
            towardLater = inLater;
            target = inLater ? 1f : 0f;
            doorClosed = true;
        }

        // A chapter with a sky lies outside. Its sky is there before the door opens and stays until the door has closed.
        private void ShowSky()
        {
            ChapterGradeFade.Look outside = later.LookNow.Skybox ? later.LookNow : earlier.LookNow;
            skyIsLater = outside == later.LookNow;
            if (outside.Skybox)
            {
                sky = new Material(outside.Skybox);
                skyExposure = sky.HasProperty(SkyExposure) ? sky.GetFloat(SkyExposure) : 0f;
                skyStops = (skyIsLater ? later : earlier).Stops;
            }
            RenderSettings.skybox = sky;
            if (view)
                view.clearFlags = sky ? CameraClearFlags.Skybox : outside.Clear;
        }

        private void LateUpdate()
        {
            if (!earlier || !later)
                return;
            blend = Mathf.MoveTowards(blend, target, Time.deltaTime / (sky ? OutdoorSeconds : FastestSeconds));
            bool settled = blend >= 1f && towardLater;
            // The later grade lies over the earlier one, so the earlier one only leaves once it cannot be seen.
            earlierGrade = Mathf.MoveTowards(earlierGrade, settled && doorClosed ? 0f : 1f, Time.deltaTime / SettleSeconds);
            earlierLamps = Mathf.MoveTowards(earlierLamps, towardLater && doorClosed ? 0f : 1f, Time.deltaTime / LampSeconds);
            laterLamps = Mathf.MoveTowards(laterLamps, !towardLater && doorClosed ? 0f : 1f, Time.deltaTime / LampSeconds);
            Apply();
            if (!doorClosed || !Mathf.Approximately(blend, target) ||
                (towardLater ? earlierGrade > 0f || earlierLamps > 0f || laterLamps < 1f
                             : laterLamps > 0f || earlierLamps < 1f || earlierGrade < 1f))
                return;
            (towardLater ? later : earlier).LookNow.Apply(view);
            Stops = (towardLater ? later : earlier).Stops;
            current = null;
            Destroy(gameObject);
        }

        private void Apply()
        {
            Look from = earlier.LookNow, to = later.LookNow;
            float t = Mathf.SmoothStep(0f, 1f, blend);
            // Render settings belong to the active scene, and that changes halfway through the doorway.
            if (RenderSettings.skybox != sky) RenderSettings.skybox = sky;
            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = Color.Lerp(from.Sky, to.Sky, t);
            RenderSettings.ambientEquatorColor = Color.Lerp(from.Equator, to.Equator, t);
            RenderSettings.ambientGroundColor = Color.Lerp(from.Ground, to.Ground, t);
            RenderSettings.fog = from.FogOn || to.FogOn;
            RenderSettings.fogMode = to.FogMode;
            RenderSettings.fogColor = Color.Lerp(from.Fog, to.Fog, t);
            // By ratio, not by amount: indoor fog is ten times denser and would swallow the street at the first step.
            RenderSettings.fogDensity = from.FogDensity > 0f && to.FogDensity > 0f
                ? from.FogDensity * Mathf.Pow(to.FogDensity / from.FogDensity, t)
                : Mathf.Lerp(from.FogDensity, to.FogDensity, t);
            // The reflection map cannot be mixed, so it is swapped while reflections are dimmed.
            Look map = t < 0.5f ? from : to;
            RenderSettings.customReflectionTexture = map.Reflection;
            RenderSettings.reflectionIntensity = map.Reflections * Mathf.Lerp(0.1f, 1f, Mathf.Abs(2f * t - 1f));

            float stopsBefore = earlier.Stops, stopsAfter = later.Stops;
            Stops = Mathf.Lerp(stopsBefore, stopsAfter, t);
            float earlierDim = Mathf.Min(1f, Mathf.Pow(2f, stopsBefore - Stops));
            float laterDim = Mathf.Min(1f, Mathf.Pow(2f, stopsAfter - Stops));
            earlier.SetGrade(earlierGrade);
            later.SetGrade(t);
            bool street = sky && !skyIsLater;
            float setFrom = street ? SunSetsFrom : 0f, setTo = street ? SunSetsTo : 0.5f;
            float setting = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(setFrom, setTo, blend));
            float rising = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(setTo, 1f, blend));
            earlier.Lights.SetKey(setting * earlierDim);
            later.Lights.SetKey(rising * laterDim);
            RenderSettings.sun = blend < setTo ? from.Sun : to.Sun;
            earlier.Lights.SetLamps(earlierLamps, earlierDim);
            later.Lights.SetLamps(laterLamps, laterDim);
            if (sky && skyExposure > 0f)
                sky.SetFloat(SkyExposure, skyExposure * Mathf.Pow(2f, skyStops - Stops));
            if (view)
                view.backgroundColor = Color.Lerp(from.Background, to.Background, t);
        }

        private void OnDestroy()
        {
            if (current == this) current = null;
            if (sky) Destroy(sky);
        }
    }
}
