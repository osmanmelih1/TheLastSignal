using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using TheLastSignal.AI;
using TheLastSignal.Config;
using TheLastSignal.Interaction;
using TheLastSignal.Player;
using TheLastSignal.UI;
using Unity.AI.Navigation;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;

namespace TheLastSignal.Game
{
    /// <summary>
    /// One chapter of the continuous world. All chapters share one coordinate system, so the player walks from one
    /// into the next, and back, through a real door. Each scene keeps its own player, camera, HUD and session (the rig)
    /// for a direct start or a restart. When the scene is loaded next to a running chapter, this component wakes first,
    /// removes that local rig, keeps the rest asleep, and then switches it on a little per frame. The running rig is
    /// adopted on arrival, so the player, camera, HUD, audio and session are the same objects for the whole walk.
    /// A chapter the player has left stays in memory, switched off: every body, item, door and machine is still as it
    /// was when it wakes for the way back.
    /// </summary>
    // Before every other Awake of the scene: a duplicate player or session must never wake up.
    [DefaultExecutionOrder(-10000)]
    [DisallowMultipleComponent]
    public sealed class ChapterScene : MonoBehaviour
    {
        private const float StageBudgetMs = 1.5f;
        private const int GroupSize = 40;

        [Tooltip("Player, main camera, Cinemachine camera, session, HUDs. Used for a direct start or restart only.")]
        [SerializeField] private GameObject[] rig = System.Array.Empty<GameObject>();
        [Tooltip("NavMesh and enemies. They wake once the player has arrived and the door behind is closing.")]
        [SerializeField] private GameObject[] onArrival = System.Array.Empty<GameObject>();
        [Tooltip("Parts that share space with the previous chapter. They appear only while that chapter is switched off.")]
        [SerializeField] private GameObject[] onceAlone = System.Array.Empty<GameObject>();
        [Tooltip("Stand in for those parts while they are switched off: what an open doorway shows then instead of a hole.")]
        [SerializeField] private GameObject[] meanwhile = System.Array.Empty<GameObject>();
        [Tooltip("This chapter's own door in the doorway shared with the previous chapter.")]
        [SerializeField] private PassageDoor entrance;

        private static readonly int BaseColor = Shader.PropertyToID("_BaseColor");
        private static readonly List<ChapterScene> loaded = new();
        private static MaterialPropertyBlock tint;

        private readonly List<GameObject> home = new();
        private readonly List<GameObject> units = new();
        private readonly List<GameObject> arrivals = new();
        private readonly List<GameObject> lates = new();
        private readonly List<GameObject> sleeping = new();
        private GameSession.ChapterSettings settings;
        private ObjectiveSystem.ChapterSettings goals;
        private CameraClearFlags clear = CameraClearFlags.SolidColor;
        private Color background = Color.black;
        private ChapterGradeFade.Look look;
        private ChapterEvening evening;
        private ChapterExit exit;
        private bool streamed;

        public string Name { get; private set; }
        public PassageDoor Entrance => entrance;
        /// <summary>True when the streamed chapter stands complete behind its closed door.</summary>
        public bool IsStaged { get; private set; }
        /// <summary>False while the chapter waits in memory, switched off, for the player to come back.</summary>
        public bool IsAwake { get; private set; }
        /// <summary>True while the parts that share space with the previous chapter are switched off.</summary>
        public bool SharedHidden => lates.Count > 0;
        /// <summary>True when this chapter has parts in the same space as the previous one.</summary>
        public bool SharesSpace => onceAlone.Length > 0;
        internal ChapterLight Lights { get; private set; }
        internal ChapterGradeFade.Look LookNow => evening != null ? evening.Now : look;
        /// <summary>Exposure in stops of this chapter's own grade.</summary>
        internal float Stops => Lights.Exposure + (evening?.ExtraExposure ?? 0f);
        /// <summary>0 = the authored daylight, 1 = night. Only the first chapter lies outside at the start.</summary>
        public float Hour => evening?.Hour ?? 0f;

        public ChapterExit Exit
        {
            get
            {
                if (!exit)
                    foreach (GameObject root in gameObject.scene.GetRootGameObjects())
                        if (exit = root.GetComponentInChildren<ChapterExit>(true))
                            break;
                return exit;
            }
        }

        public static IReadOnlyList<ChapterScene> Loaded => loaded;

        public static ChapterScene Find(string sceneName)
        {
            foreach (ChapterScene chapter in loaded)
                if (chapter && chapter.Name == sceneName)
                    return chapter;
            return null;
        }

        public static ChapterScene Of(Scene scene) => Find(scene.name);

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetOnPlay() => loaded.Clear();

        private void Awake()
        {
            Scene scene = gameObject.scene;
            Name = scene.name;
            loaded.RemoveAll(c => !c || c.Name == Name);
            loaded.Add(this);
            streamed = ChapterStreamer.IsArriving(Name);
            foreach (GameObject root in scene.GetRootGameObjects())
                if (root != gameObject)
                    home.Add(root);
            if (!streamed)
            {
                // Direct start or restart: the scene's own rig runs.
                IsStaged = IsAwake = true;
                ChapterStreamer.Begin(this);
                return;
            }

            foreach (GameObject root in home)
                if (root.activeSelf)
                {
                    root.SetActive(false);
                    units.Add(root);
                }
            PutToSleep(onArrival, arrivals);
            PutToSleep(onceAlone, lates);
            StandIn(true);

            foreach (GameObject part in rig)
            {
                if (!part)
                    continue;
                if (part.TryGetComponent(out GameSession session)) settings = session.Settings;
                if (part.TryGetComponent(out ObjectiveSystem objectives)) goals = objectives.Settings;
                if (part.TryGetComponent(out Camera camera)) (clear, background) = (camera.clearFlags, camera.backgroundColor);
                units.Remove(part);
                home.Remove(part);
                HoldPlace(part);
                Destroy(part);
            }
            rig = System.Array.Empty<GameObject>();
        }

        private void Start()
        {
            if (streamed)
                return;
            Camera view = Camera.main;
            ReadLight(ChapterGradeFade.Look.Current(view));
            LookNow.Apply(view);
            Lights.SetGrade(1f);
            Lights.SetKey(1f);
            Lights.SetShared(1f);
            Lights.SetLamps(1f);
        }

        private void OnDestroy()
        {
            loaded.Remove(this);
            evening?.Release();
        }

        private void ReadLight(ChapterGradeFade.Look authored)
        {
            look = authored;
            home.RemoveAll(root => !root);
            Lights = new ChapterLight(home, rig, onceAlone, Mathf.Max(0, gameObject.scene.buildIndex));
            // Here and not in the scene's render settings: Unity shows those of the active scene only, and a chapter that
            // waits behind its door must not touch the picture. The look is applied when the player is in it.
            ChapterAtmosphere atmosphere = ChapterAtmosphere.For(Name);
            if (atmosphere)
            {
                look.Use(atmosphere);
                Lights.SetKeyLight(look.Sun, atmosphere.KeyColor, atmosphere.KeyIntensity);
            }
            if (Name == SceneFlow.FirstChapter && look.Skybox)
                evening = new ChapterEvening(transform, look, Lights);
        }

        internal void SetGrade(float value)
        {
            Lights.SetGrade(value);
            evening?.SetGrade(value);
        }

        // Only while this is the chapter the player is in and no doorway is open; a doorway blend reads LookNow itself.
        private void LateUpdate()
        {
            if (evening == null || !IsAwake || !ChapterStreamer.IsFirstVisit(this) || Time.deltaTime <= 0f)
                return;
            Transform player = ChapterStreamer.Player;
            if (!player || !Exit || !evening.Walk(player.position, Exit.PassageOrigin, Time.deltaTime))
                return;
            evening.SetGrade(1f);
            if (!ChapterGradeFade.IsRunning)
                evening.Now.Apply(null);
        }

        // WorldState keys are sibling paths, so an empty object keeps the place of each rig part that leaves.
        private static void HoldPlace(GameObject part)
        {
            var place = new GameObject(part.name);
            place.SetActive(false);
            Transform t = part.transform;
            if (t.parent)
                place.transform.SetParent(t.parent, false);
            else
                SceneManager.MoveGameObjectToScene(place, part.scene);
            place.transform.SetSiblingIndex(t.GetSiblingIndex());
        }

        private static void PutToSleep(GameObject[] from, List<GameObject> into)
        {
            foreach (GameObject part in from)
                if (part && part.activeSelf)
                {
                    part.SetActive(false);
                    into.Add(part);
                }
        }

        // ================================================================ first arrival

        /// <summary>Switches the sleeping scenery on, a few objects per frame, so the running chapter does not stutter.</summary>
        internal IEnumerator Stage()
        {
            // Render settings can only be read once the scene has finished loading, so not in Awake.
            ReadLight(ChapterGradeFade.Look.Of(gameObject.scene, clear, background));
            Darken();
            Lights.SetShared(0f);
            var order = new List<GameObject>();
            foreach (GameObject root in units)
                Split(root.transform, order);
            units.Clear();
            yield return WakeOverTime(order);
            IsStaged = IsAwake = true;
        }

        private void Darken()
        {
            SetGrade(0f);
            Lights.SetKey(0f);
            Lights.SetLamps(0f);
        }

        /// <summary>NavMesh and enemies.</summary>
        internal void Populate()
        {
            foreach (GameObject part in arrivals)
                if (part)
                    part.SetActive(true);
            arrivals.Clear();
        }

        private static IEnumerator WakeOverTime(List<GameObject> order)
        {
            var clock = Stopwatch.StartNew();
            foreach (GameObject unit in order)
            {
                if (unit)
                    unit.SetActive(true);
                if (clock.Elapsed.TotalMilliseconds < StageBudgetMs)
                    continue;
                yield return null;
                clock.Restart();
            }
        }

        // Plain groups are switched on child by child. An object with its own components stays whole, because its
        // Awake may look for its children.
        private static void Split(Transform part, List<GameObject> order)
        {
            order.Add(part.gameObject);
            if (!IsGroup(part))
                return;
            foreach (Transform child in part)
            {
                if (!child.gameObject.activeSelf)
                    continue;
                child.gameObject.SetActive(false);
                Split(child, order);
            }
        }

        private static bool IsGroup(Transform part)
        {
            int left = GroupSize;
            return part.childCount > 0 && part.gameObject.GetComponentCount() == 1 && Exceeds(part, ref left);
        }

        private static bool Exceeds(Transform part, ref int left)
        {
            if (--left < 0)
                return true;
            // By index: this runs for the whole city in one frame, and "foreach" over a Transform allocates.
            for (int i = 0, count = part.childCount; i < count; i++)
                if (Exceeds(part.GetChild(i), ref left))
                    return true;
            return false;
        }

        /// <summary>Takes over the running rig. The player has walked in; nothing of it is moved or reset.</summary>
        internal void Adopt(ChapterScene previous)
        {
            Scene scene = gameObject.scene;
            GameSession session = null;
            ObjectiveSystem objectives = null;
            SessionHud hud = null;
            PlayerCamera view = null;
            previous.ReleaseRig();
            foreach (GameObject part in previous.rig)
            {
                if (!part)
                    continue;
                SceneManager.MoveGameObjectToScene(part, scene);
                if (!session) session = part.GetComponent<GameSession>();
                if (!objectives) objectives = part.GetComponent<ObjectiveSystem>();
                if (!hud) hud = part.GetComponent<SessionHud>();
                if (!view) view = part.GetComponent<PlayerCamera>();
            }
            rig = previous.rig;
            previous.rig = System.Array.Empty<GameObject>();
            EventSystem events = EventSystem.current;
            if (events && events.gameObject.scene == previous.gameObject.scene && !events.transform.parent)
                SceneManager.MoveGameObjectToScene(events.gameObject, scene);

            SceneManager.SetActiveScene(scene);
            if (session) session.EnterChapter(settings);
            if (hud) hud.EnterChapter(scene.name);
            if (objectives) objectives.EnterChapter(goals);
            if (view) view.RefreshVisualObstacles();
            Populate();
        }

        // In a scene that was started directly the rig still stands inside the scene's own groups.
        private void ReleaseRig()
        {
            foreach (GameObject part in rig)
            {
                if (!part)
                    continue;
                // An adopted rig stands behind the scene's own objects, where nothing depends on its place.
                if (home.Remove(part) || part.transform.parent)
                    HoldPlace(part);
                part.transform.SetParent(null, true);
            }
        }

        // ================================================================ leaving and coming back

        /// <summary>
        /// Everything that acts stops at once: enemies, waves and the NavMesh. Called when the closed door hides this
        /// chapter. <see cref="Sleep"/> then takes the scenery away over several frames.
        /// </summary>
        internal void Quiet()
        {
            if (!IsAwake)
                return;
            IsAwake = false;
            ReleaseRig();
            sleeping.Clear();
            foreach (GameObject root in home)
                if (root)
                    Collect(root.transform, sleeping);
            // Wake order: NavMesh, scenery, and enemies last, so that no agent looks through a wall that is still off.
            var surfaces = new List<GameObject>();
            var scenery = new List<GameObject>();
            var actors = new List<GameObject>();
            HashSet<GameObject> acting = Acting();
            foreach (GameObject unit in sleeping)
                (unit.GetComponent<NavMeshSurface>() ? surfaces : acting.Contains(unit) ? actors : scenery).Add(unit);
            for (int i = actors.Count - 1; i >= 0; i--)
                actors[i].SetActive(false);
            sleeping.Clear();
            sleeping.AddRange(surfaces);
            sleeping.AddRange(scenery);
            sleeping.AddRange(actors);
        }

        /// <summary>Every enemy and wave, together with the groups they stand in.</summary>
        private HashSet<GameObject> Acting()
        {
            var found = new HashSet<GameObject>();
            void Mark(Component actor)
            {
                for (Transform t = actor.transform; t && found.Add(t.gameObject);)
                    t = t.parent;
            }
            // Asked by type. Walking through every object of the city to find ten enemies was felt as a stutter.
            void MarkAll<T>() where T : Component
            {
                foreach (T actor in FindObjectsByType<T>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                    if (actor.gameObject.scene == gameObject.scene)
                        Mark(actor);
            }
            MarkAll<NpcBrain>();
            MarkAll<EnemyWaveSpawner>();
            return found;
        }

        /// <summary>
        /// True for an object that was switched off only because this chapter sleeps, so it is on again after
        /// <see cref="Wake"/>. Something the player has taken is not among them.
        /// </summary>
        internal bool Rests(GameObject part) => !IsAwake && sleeping.Contains(part);

        private static void Collect(Transform part, List<GameObject> order)
        {
            if (!part.gameObject.activeSelf)
                return;
            order.Add(part.gameObject);
            if (!IsGroup(part))
                return;
            for (int i = 0, count = part.childCount; i < count; i++)
                Collect(part.GetChild(i), order);
        }

        internal IEnumerator Sleep()
        {
            Quiet();
            Darken();
            var clock = Stopwatch.StartNew();
            for (int i = sleeping.Count - 1; i >= 0; i--)
            {
                if (sleeping[i])
                    sleeping[i].SetActive(false);
                if (clock.Elapsed.TotalMilliseconds < StageBudgetMs)
                    continue;
                yield return null;
                clock.Restart();
            }
        }

        /// <summary>Switches a left chapter on again behind its closed door, exactly as it was.</summary>
        /// <param name="chaptersLater">How many chapters further the player has got since.</param>
        internal IEnumerator Wake(int chaptersLater)
        {
            evening?.Pass(chaptersLater);
            Darken();
            if (!IsAwake)
            {
                // A copy: the list is rebuilt when the chapter is left again, possibly before this has finished.
                var order = new List<GameObject>(sleeping);
                sleeping.Clear();
                yield return WakeOverTime(order);
                IsAwake = true;
            }
            Populate();
        }

        /// <summary>Switches off the parts that stand where the previous chapter's rooms are.</summary>
        internal IEnumerator HideShared()
        {
            if (onceAlone.Length == 0)
                yield break;
            StandIn(true, 0f);
            for (float t = Mathf.Max(0f, Lights.Shared); t > 0f;)
            {
                t = Mathf.MoveTowards(t, 0f, Time.deltaTime / 0.35f);
                Lights.SetShared(t);
                StandIn(true, 1f - t);
                yield return null;
            }
            StandIn(true);
            PutToSleep(onceAlone, lates);
        }

        private void StandIn(bool shown, float cover = 1f)
        {
            foreach (GameObject part in meanwhile)
            {
                if (!part)
                    continue;
                part.SetActive(shown);
                if (!part.TryGetComponent(out Renderer veil))
                    continue;
                Color color = veil.sharedMaterial.GetColor(BaseColor);
                color.a = cover;
                tint ??= new MaterialPropertyBlock();
                tint.SetColor(BaseColor, color);
                veil.SetPropertyBlock(tint);
            }
        }

        /// <summary>Brings them back once the previous chapter is switched off.</summary>
        /// <param name="softly">The stand-in stays for <see cref="LightShared"/>, which lets it fade while the lamps come up.</param>
        internal void ShowShared(bool softly = false)
        {
            foreach (GameObject part in lates)
                if (part)
                    part.SetActive(true);
            lates.Clear();
            StandIn(softly);
        }

        internal IEnumerator LightShared()
        {
            for (float t = Mathf.Max(0f, Lights.Shared); t < 1f;)
            {
                yield return null;
                t = Mathf.MoveTowards(t, 1f, Time.deltaTime / 0.8f);
                Lights.SetShared(t);
                StandIn(true, 1f - t);
            }
            StandIn(false);
        }
    }
}
