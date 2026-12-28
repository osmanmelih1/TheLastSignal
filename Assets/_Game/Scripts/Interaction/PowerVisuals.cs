using System;
using System.Collections.Generic;
using TheLastSignal.Game;
using UnityEngine;

namespace TheLastSignal.Interaction
{
    /// <summary>
    /// Shows the lamps and glowing parts of the hospital as they are before or after a machine was switched on, also when
    /// that machine stands in another chapter. There are two circuits: the hospital's own fuse panel F1 feeds the red
    /// emergency lamps, and the generator of Awakening feeds the main lamps and screens. It only reads what
    /// <see cref="ObjectiveSwitch"/> writes into <see cref="WorldState"/> and keeps no state of its own, so restart,
    /// checkpoint and the way back are right by themselves. It works when it wakes and when a switch is used, not every
    /// frame. Lamps are found below this object, by the start of the name of their group:
    /// <list type="bullet">
    /// <item>LIGHT_AlwaysOn, LIGHT_Battery: never touched.</item>
    /// <item>LIGHT_F1Powered, EMISSIVE_F1Powered: dark before the fuse panel, on after.</item>
    /// <item>LIGHT_GeneratorPowered, LIGHT_Emergency, EMISSIVE_GeneratorPowered: dark before the generator, on after.</item>
    /// <item>LIGHT_Broken: stays dark.</item>
    /// </list>
    /// Glowing parts of furniture and fixtures that stand elsewhere in the chapter are found below
    /// <see cref="fixtures"/> by their material. Fixture models stay visible; only light and glow change. All light groups
    /// must be below this object: a chapter that wakes switches it on as one piece.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class PowerVisuals : MonoBehaviour
    {
        private enum Rule { Untouched, Generator, Panel, Dark }

        private static readonly (string start, Rule rule)[] Groups =
        {
            ("LIGHT_AlwaysOn", Rule.Untouched), ("LIGHT_Battery", Rule.Untouched),
            ("LIGHT_F1Powered", Rule.Panel), ("EMISSIVE_F1Powered", Rule.Panel),
            ("LIGHT_GeneratorPowered", Rule.Generator), ("LIGHT_Emergency", Rule.Generator), ("EMISSIVE_GeneratorPowered", Rule.Generator),
            ("LIGHT_Broken", Rule.Dark)
        };
        private static readonly int Emission = Shader.PropertyToID("_EmissionColor");
        private static MaterialPropertyBlock unlit;

        [Header("Generator: main lamps and screens")]
        [Tooltip("Scene of the switch that brings the power.")]
        [SerializeField] private string chapter = "Awakening";
        [Tooltip("Objective event id of that switch.")]
        [SerializeField] private string eventId = "aw_generator";
        [Tooltip("Materials below Fixtures that glow with this power.")]
        [SerializeField] private Material[] generatorGlow = Array.Empty<Material>();

        [Header("Fuse panel F1: red emergency lamps")]
        [SerializeField] private string panelChapter = "SilentHospital";
        [SerializeField] private string panelEventId = "fh_panel";
        [SerializeField] private Material[] panelGlow = Array.Empty<Material>();

        [Header("Furniture and lamp housings outside this object")]
        [SerializeField] private Transform[] fixtures = Array.Empty<Transform>();

        /// <summary>One material slot that glows. Slot -1 is the whole renderer.</summary>
        private readonly struct Glow
        {
            public readonly Renderer Model;
            public readonly int Slot;
            public Glow(Renderer model, int slot) => (Model, Slot) = (model, slot);
        }

        // Lamps are switched by their object. ChapterLight dims the Light components themselves and would undo that.
        private sealed class Circuit
        {
            public readonly List<GameObject> Lamps = new();
            public readonly List<Glow> Glows = new();
            public bool On, Shown;
        }

        private readonly Circuit generator = new(), panel = new();

        /// <summary>What the picture shows now: the generator's lamps and screens.</summary>
        public bool IsPowered => generator.On;
        /// <summary>What the picture shows now: the emergency lamps behind the fuse panel.</summary>
        public bool IsPanelPowered => panel.On;

        private void Awake()
        {
            var dark = new Circuit();
            var asleep = new List<GameObject>();
            Collect(transform, Rule.Untouched, dark, asleep);
            CollectFixtures();
            Switch(dark, false);
            Switch(generator, false);
            Switch(panel, false);
            // Suggested groups arrive switched off as a whole. Their lamps are dark now, so the group itself may wake.
            foreach (GameObject group in asleep)
                group.SetActive(true);
        }

        private Circuit Of(Rule rule, Circuit dark) => rule switch { Rule.Generator => generator, Rule.Panel => panel, _ => dark };

        private void Collect(Transform parent, Rule inherited, Circuit dark, List<GameObject> asleep)
        {
            foreach (Transform part in parent)
            {
                Rule rule = inherited;
                bool lamp = part.TryGetComponent(out Light _);
                foreach ((string start, Rule named) in Groups)
                    if (part.name.StartsWith(start, StringComparison.Ordinal))
                    {
                        rule = named;
                        if (!lamp && !part.gameObject.activeSelf && rule is Rule.Generator or Rule.Panel)
                            asleep.Add(part.gameObject);
                    }
                if (rule != Rule.Untouched)
                {
                    if (lamp)
                    {
                        if (part.GetComponentInChildren<Renderer>(true))
                            Debug.LogWarning($"{name}: lamp {part.name} stays on. Give the light an object of its own, without a model on or below it.", part);
                        else
                            Of(rule, dark).Lamps.Add(part.gameObject);
                    }
                    if (part.TryGetComponent(out Renderer model) && Glows(model))
                        Of(rule, dark).Glows.Add(new Glow(model, -1));
                }
                Collect(part, rule, dark, asleep);
            }
        }

        private static bool Glows(Renderer model)
        {
            foreach (Material material in model.sharedMaterials)
                if (material && material.HasProperty(Emission))
                    return true;
            return false;
        }

        // Every level of detail of a model has a renderer of its own, so all of them are found.
        private void CollectFixtures()
        {
            if (generatorGlow.Length + panelGlow.Length == 0)
                return;
            var models = new List<Renderer>();
            var slots = new List<Material>();
            foreach (Transform group in fixtures)
            {
                if (!group)
                    continue;
                group.GetComponentsInChildren(true, models);
                foreach (Renderer model in models)
                {
                    model.GetSharedMaterials(slots);
                    for (int i = 0; i < slots.Count; i++)
                    {
                        if (!slots[i])
                            continue;
                        if (Array.IndexOf(generatorGlow, slots[i]) >= 0) generator.Glows.Add(new Glow(model, i));
                        else if (Array.IndexOf(panelGlow, slots[i]) >= 0) panel.Glows.Add(new Glow(model, i));
                    }
                }
            }
        }

        private void OnEnable()
        {
            ObjectiveSwitch.AnyActivated += HandleActivated;
            Show();
        }

        // A full scene load drops unsaved progress only after the scene's objects woke, so look once more.
        private void Start() => Show();

        private void OnDisable() => ObjectiveSwitch.AnyActivated -= HandleActivated;

        private void HandleActivated(ObjectiveSwitch source) => Show();

        private void Show()
        {
            Show(panel, WorldState.IsSet(WorldState.KeyOfEvent(panelChapter, panelEventId)));
            Show(generator, WorldState.IsSet(WorldState.KeyOfEvent(chapter, eventId)));
        }

        private static void Show(Circuit circuit, bool on)
        {
            if (circuit.Shown && on == circuit.On)
                return;
            circuit.Shown = true;
            circuit.On = on;
            Switch(circuit, on);
        }

        // The authored material is the lit look. Unlit is a property override, so no material is copied.
        private static void Switch(Circuit circuit, bool on)
        {
            foreach (GameObject lamp in circuit.Lamps)
                if (lamp)
                    lamp.SetActive(on);
            if (unlit == null)
            {
                unlit = new MaterialPropertyBlock();
                unlit.SetColor(Emission, Color.black);
            }
            foreach (Glow glow in circuit.Glows)
            {
                if (!glow.Model)
                    continue;
                if (glow.Slot < 0) glow.Model.SetPropertyBlock(on ? null : unlit);
                else glow.Model.SetPropertyBlock(on ? null : unlit, glow.Slot);
            }
        }
    }
}
