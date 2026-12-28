using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace TheLastSignal.Game
{
    /// <summary>
    /// Every light and colour grade that one chapter owns, with a dimmer for each kind. A chapter that stands behind a
    /// closed door is dark: its lamps have no shadows and would shine through the wall, and its global grade and moon
    /// would change the picture in the chapter the player is still in.
    /// </summary>
    internal sealed class ChapterLight
    {
        // Later chapters lie over earlier ones, so a grade can rise and fall over the other without a gap.
        private const float PriorityPerChapter = 1000f;

        private sealed class Lamp
        {
            public Light Light;
            public float Intensity;
            public Color Color;
            public bool Shared;
        }

        private readonly List<(Volume volume, float weight, float priority)> grades = new();
        private readonly List<Lamp> keys = new(), lamps = new();
        private float grade = -1f, key = -1f, lamp = -1f, shared = -1f;
        private float dim = 1f, sunScale = 1f;
        private Color sunColor = Color.white;
        private bool sunTinted;

        public float Grade => grade;
        public float Lamps => lamp;
        public float Shared => shared;

        /// <summary>Reads the authored values. Sleeping objects count too, so nothing shines on the frame it wakes.</summary>
        public ChapterLight(IEnumerable<GameObject> roots, ICollection<GameObject> without, ICollection<GameObject> sharedParts, int order)
        {
            foreach (GameObject root in roots)
            {
                if (!root)
                    continue;
                foreach (Volume volume in root.GetComponentsInChildren<Volume>(true))
                    if (volume.enabled && volume.isGlobal && volume.sharedProfile && !Within(volume.transform, without))
                    {
                        float priority = volume.priority + order * PriorityPerChapter;
                        grades.Add((volume, volume.weight, priority));
                        volume.priority = priority;
                    }
                foreach (Light light in root.GetComponentsInChildren<Light>(true))
                {
                    if (!light.enabled || Within(light.transform, without))
                        continue;
                    var entry = new Lamp
                    {
                        Light = light, Intensity = light.intensity, Color = light.color,
                        Shared = Within(light.transform, sharedParts)
                    };
                    (light.type == LightType.Directional ? keys : lamps).Add(entry);
                }
            }
        }

        private static bool Within(Transform part, ICollection<GameObject> groups)
        {
            for (Transform t = part; t; t = t.parent)
                if (groups.Contains(t.gameObject))
                    return true;
            return false;
        }

        public float TopPriority
        {
            get
            {
                float top = 0f;
                foreach ((Volume _, float _, float priority) in grades)
                    top = Mathf.Max(top, priority);
                return top;
            }
        }

        /// <summary>Exposure in stops that the chapter's own grade ends up with.</summary>
        public float Exposure
        {
            get
            {
                float value = 0f, best = float.NegativeInfinity;
                foreach ((Volume volume, float _, float priority) in grades)
                    if (volume && volume.isActiveAndEnabled && priority >= best &&
                        volume.sharedProfile.TryGet(out ColorAdjustments colour) && colour.active && colour.postExposure.overrideState)
                    {
                        best = priority;
                        value = colour.postExposure.value;
                    }
                return value;
            }
        }

        /// <summary>Gives the chapter's sun or moon other authored values. Call it before the light is shown.</summary>
        public void SetKeyLight(Light sun, Color color, float intensity)
        {
            foreach (Lamp entry in keys)
            {
                if (!sun || entry.Light != sun)
                    continue;
                entry.Color = sun.color = color;
                entry.Intensity = intensity;
                float now = key;
                key = -1f;
                if (now >= 0f) SetKey(now);
                return;
            }
        }

        /// <summary>The sun of an outdoor chapter at another hour.</summary>
        public void SetSun(float scale, Color color)
        {
            sunScale = scale;
            sunColor = color;
            sunTinted = true;
            float now = key;
            key = -1f;
            SetKey(now < 0f ? 1f : now);
        }

        public Color SunColor => keys.Count > 0 ? keys[0].Color : Color.white;

        public void SetGrade(float value)
        {
            if (Mathf.Approximately(grade, value))
                return;
            grade = value;
            foreach ((Volume volume, float weight, float _) in grades)
                if (volume)
                    volume.weight = weight * value;
        }

        /// <summary>Directional lights: sun, moon, sky glow.</summary>
        public void SetKey(float value)
        {
            if (Mathf.Approximately(key, value))
                return;
            key = value;
            foreach (Lamp entry in keys)
            {
                if (!entry.Light)
                    continue;
                bool sun = sunTinted && entry == keys[0];
                entry.Light.enabled = value > 0.001f;
                entry.Light.intensity = entry.Intensity * value * (sun ? sunScale : 1f);
                if (sun)
                    entry.Light.color = sunColor;
            }
        }

        /// <param name="value">0 = all lamps off, 1 = as authored.</param>
        /// <param name="exposure">Below 1 while the picture is graded brighter than this chapter's own grade.</param>
        public void SetLamps(float value, float exposure = 1f)
        {
            if (Mathf.Approximately(lamp, value) && Mathf.Approximately(dim, exposure))
                return;
            lamp = value;
            dim = exposure;
            foreach (Lamp entry in lamps)
                Apply(entry);
        }

        /// <summary>Lamps in the parts that share space with the previous chapter.</summary>
        public void SetShared(float value)
        {
            if (Mathf.Approximately(shared, value))
                return;
            shared = value;
            foreach (Lamp entry in lamps)
                if (entry.Shared)
                    Apply(entry);
        }

        private void Apply(Lamp entry)
        {
            if (!entry.Light)
                return;
            float value = Mathf.Max(0f, lamp) * dim * (entry.Shared ? Mathf.Max(0f, shared) : 1f);
            entry.Light.enabled = value > 0.001f;
            entry.Light.intensity = entry.Intensity * value;
        }
    }
}
