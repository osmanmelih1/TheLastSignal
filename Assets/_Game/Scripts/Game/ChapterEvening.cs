using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace TheLastSignal.Game
{
    /// <summary>
    /// The day goes on while the story does. The first chapter starts in the late afternoon exactly as authored, dusk
    /// falls on the way to the hospital, and whoever walks back out later finds evening and then night. The hour only
    /// follows progress and only changes slowly in view, so the light never jumps.
    /// </summary>
    internal sealed class ChapterEvening
    {
        private const float AtTheDoor = 0.38f, SlowestSeconds = 240f, NightExposure = 1.2f;
        // How late it is out here once the player has reached the 1st, 2nd or 3rd chapter after this one. 0.5 is sunset,
        // so the street is still warm from the hospital, falls into twilight during Awakening and is dark from the roof.
        private static readonly float[] Later = { 0.54f, 0.82f, 1f };

        private static readonly int Tint = Shader.PropertyToID("_Tint"), Exposure = Shader.PropertyToID("_Exposure");

        private readonly ChapterGradeFade.Look day, now;
        private readonly ChapterLight light;
        private readonly Volume grade;
        private readonly VolumeProfile profile;
        private readonly Color sunColor;
        private readonly Color skyTint;
        private readonly float skyExposure;
        private Vector3? start;
        private float walked;

        public float Hour { get; private set; }
        public ChapterGradeFade.Look Now => now;
        public float ExtraExposure => NightExposure * Hour;

        public ChapterEvening(Transform host, ChapterGradeFade.Look day, ChapterLight light)
        {
            this.day = day;
            this.light = light;
            now = day.Copy();
            sunColor = light.SunColor;
            if (day.Skybox && day.Skybox.HasProperty(Tint) && day.Skybox.HasProperty(Exposure))
            {
                skyTint = day.Skybox.GetColor(Tint);
                skyExposure = day.Skybox.GetFloat(Exposure);
            }
            var holder = new GameObject("Evening grade");
            holder.transform.SetParent(host, false);
            grade = holder.AddComponent<Volume>();
            grade.isGlobal = true;
            grade.weight = 0f;
            grade.priority = light.TopPriority + 1f;
            profile = ScriptableObject.CreateInstance<VolumeProfile>();
            ColorAdjustments colour = profile.Add<ColorAdjustments>();
            colour.postExposure.Override(light.Exposure + NightExposure);
            colour.colorFilter.Override(new Color(0.88f, 0.94f, 1f));
            colour.saturation.Override(-18f);
            grade.sharedProfile = profile;
        }

        /// <summary>Follows the player's way to the exit. Going back does not turn the clock back.</summary>
        public bool Walk(Vector3 player, Vector3 exit, float seconds)
        {
            start ??= player;
            float whole = Vector3.Distance(start.Value, exit);
            if (whole > 20f)
                walked = Mathf.Max(walked, 1f - Vector3.Distance(player, exit) / whole);
            float target = AtTheDoor * Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.12f, 0.95f, walked));
            if (target <= Hour)
                return false;
            Set(Mathf.MoveTowards(Hour, target, seconds / SlowestSeconds));
            return true;
        }

        /// <summary>The hour once the player has got <paramref name="chapters"/> further. Call it while nobody looks.</summary>
        public void Pass(int chapters)
        {
            if (chapters > 0)
                Set(Mathf.Max(Hour, Later[Mathf.Min(chapters, Later.Length) - 1]));
        }

        public void SetGrade(float dimmer) => grade.weight = Hour * dimmer;

        private void Set(float hour)
        {
            Hour = hour;
            now.Sky = Ramp(day.Sky, new Color(0.62f, 0.56f, 0.62f), new Color(0.36f, 0.45f, 0.64f));
            now.Equator = Ramp(day.Equator, new Color(0.56f, 0.45f, 0.42f), new Color(0.30f, 0.35f, 0.46f));
            now.Ground = Ramp(day.Ground, new Color(0.25f, 0.21f, 0.21f), new Color(0.14f, 0.16f, 0.20f));
            now.Fog = Ramp(day.Fog, new Color(0.44f, 0.34f, 0.33f), new Color(0.085f, 0.105f, 0.150f));
            now.FogDensity = Mathf.Lerp(day.FogDensity, 0.0072f, hour);
            now.Reflections = day.Reflections * Mathf.Lerp(1f, 0.3f, hour);
            light.SetSun(Ramp(1f, 0.46f, 0.16f), Ramp(sunColor, new Color(1f, 0.62f, 0.42f), new Color(0.58f, 0.70f, 1f)));
            if (now.Skybox && day.Skybox && skyExposure > 0f)
            {
                if (now.Skybox == day.Skybox)
                    now.Skybox = new Material(day.Skybox) { name = day.Skybox.name + " (evening)" };
                now.Skybox.SetColor(Tint, Ramp(skyTint, new Color(0.52f, 0.40f, 0.42f), new Color(0.34f, 0.42f, 0.60f)));
                now.Skybox.SetFloat(Exposure, Ramp(skyExposure, skyExposure * 0.5f, skyExposure * 0.13f));
            }
        }

        private float Ramp(float a, float dusk, float night) =>
            Hour < 0.5f ? Mathf.Lerp(a, dusk, Hour * 2f) : Mathf.Lerp(dusk, night, Hour * 2f - 1f);

        private Color Ramp(Color a, Color dusk, Color night) =>
            Hour < 0.5f ? Color.Lerp(a, dusk, Hour * 2f) : Color.Lerp(dusk, night, Hour * 2f - 1f);

        public void Release()
        {
            if (profile) Object.Destroy(profile);
            if (now.Skybox && now.Skybox != day.Skybox) Object.Destroy(now.Skybox);
        }
    }
}
