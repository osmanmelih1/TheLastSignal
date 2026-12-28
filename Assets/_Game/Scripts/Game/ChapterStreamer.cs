using System;
using System.Collections;
using System.Collections.Generic;
using TheLastSignal.Combat;
using TheLastSignal.Interaction;
using TheLastSignal.Player;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace TheLastSignal.Game
{
    /// <summary>
    /// Joins the chapters into one continuous walk, in both directions. The next chapter is loaded beside the running
    /// one while the player approaches the exit and stands complete behind a closed door. The door opens, the player
    /// walks through, and once player and camera are clear of it the door closes. On the first walk through a door the
    /// new chapter adopts the running player, camera, HUD and session (<see cref="ChapterScene.Adopt"/>): it is now the
    /// <see cref="Frontier"/>, which owns the objectives and the restart checkpoint. The chapter left behind is switched
    /// off, not removed. When the player comes back to its door it wakes as it was, and the same doors open the other
    /// way. Walking back changes neither the objectives nor the checkpoint. There is no fade, no teleport, no camera cut
    /// and no pause in input at any point.
    /// </summary>
    public static class ChapterStreamer
    {
        /// <summary>How far past the door the player and the camera must be before it closes.</summary>
        public const float PlayerClearance = 1.6f, CameraClearance = 0.6f;
        /// <summary>A known door opens at this distance and closes again when the player walks off.</summary>
        public const float OpenDistance = 4.5f, CloseDistance = 8f;

        // A chapter whose stairs stand in the neighbour's rooms must swap them while the player is close to the door,
        // where neither can be seen.
        private const float WakeDistance = 14f, SharedWakeDistance = 6.5f, DozeMargin = 1f;
        private const float DoorwayRange = 5f, DoorwayArm = 2.2f, Turned = 0.8f;
        private const float FloorPatience = 3f;

        private static AsyncOperation loading;
        private static string loadingScene, arriving;
        private static ChapterScene next, frontier, current;
        private static ChapterExit openExit;
        private static Action deferred;
        private static bool busy, crossing;
        private static int generation;
        private static Transform player;
        private static GameSession session;
        private static ObjectiveSystem objectives;
        private static float farthest;
        private static PassageDoor measured;

        // chapter -> the chapter its entrance leads back to. Kept over a restart, forgotten with a new game.
        private static readonly Dictionary<string, string> cameFrom = new();

        /// <summary>The chapter that is being loaded or stands ready for the first visit.</summary>
        public static string PreloadingScene => arriving;
        /// <summary>True when the next chapter stands complete behind its door.</summary>
        public static bool IsPreloadReady => next && next.IsStaged && !crossing;
        /// <summary>True from the moment a door opens until the chapter behind the player is switched off.</summary>
        public static bool IsStreaming => crossing;
        /// <summary>The furthest chapter: it owns the running player, the objectives and the restart checkpoint.</summary>
        public static string Frontier => frontier ? frontier.Name : null;
        /// <summary>The chapter the player stands in.</summary>
        public static string Current => current ? current.Name : null;
        /// <summary>False once the final stand has begun: the way back is shut until it is decided.</summary>
        public static bool CanTurnBack => objectives && !objectives.HoldsGround;

        public static event Action<string> DoorOpened;
        /// <summary>Raised with the old chapter's name on the frame the running systems move over.</summary>
        public static event Action<string> ChapterLeaving;
        /// <summary>Raised with the new chapter's name on that same frame, after the systems moved. Once per chapter.</summary>
        public static event Action<string> ChapterActivated;
        /// <summary>Raised when the player walks into a chapter that was entered before, in either direction.</summary>
        public static event Action<string> ChapterRevisited;
        /// <summary>Raised with the old chapter's name once the closed door hides it and it stops acting.</summary>
        public static event Action<string> ChapterHidden;

        internal static bool IsArriving(string scene) => loading != null && loadingScene == scene;
        internal static bool IsFirstVisit(ChapterScene chapter) => chapter && chapter == frontier && chapter == current;

        internal static Transform Player
        {
            get
            {
                if (!player)
                {
                    GameObject tagged = GameObject.FindWithTag("Player");
                    player = tagged ? tagged.transform : null;
                }
                return player;
            }
        }

        /// <summary>A chapter scene was started directly: a new game, a restart or a test.</summary>
        internal static void Begin(ChapterScene chapter)
        {
            generation++; // whatever ran for the chapters this load has replaced is over
            ChapterGradeFade.Cancel();
            crossing = busy = false;
            openExit = null;
            frontier = current = chapter;
            next = null;
            arriving = null;
            player = null;
            session = null;
            objectives = null;
            measured = null;
            Runner.Wake();
        }

        /// <summary>A new game starts: no chapter has been visited.</summary>
        internal static void ForgetRoute() => cameFrom.Clear();

        // ================================================================ first visit

        /// <summary>Loads the next chapter beside the running one. Safe to call every frame.</summary>
        public static void Preload(string scene)
        {
            if (arriving != null || busy || deferred != null || SceneFlow.IsTransitioning || string.IsNullOrEmpty(scene))
                return;
            if (!Application.CanStreamedLevelBeLoaded(scene) || SceneManager.GetSceneByName(scene).isLoaded)
                return;
            arriving = scene;
            busy = true;
            Runner.Instance.StartCoroutine(Arrive(scene, generation));
        }

        private static IEnumerator Arrive(string scene, int run)
        {
            yield return LoadBeside(scene, run);
            if (run != generation)
                yield break;
            next = ChapterScene.Find(scene);
            busy = false;
        }

        private static IEnumerator LoadBeside(string scene, int run)
        {
            ThreadPriority before = Application.backgroundLoadingPriority;
            Application.backgroundLoadingPriority = ThreadPriority.Low; // small slices: the player is still in play
            loadingScene = scene;
            loading = SceneManager.LoadSceneAsync(scene, LoadSceneMode.Additive);
            while (!loading.isDone)
                yield return null;
            loading = null;
            loadingScene = null;
            Application.backgroundLoadingPriority = before;
            if (run != generation || deferred != null)
                yield break;
            ChapterScene chapter = ChapterScene.Find(scene);
            if (!chapter)
            {
                Debug.LogError($"{scene} has no ChapterScene, so it cannot be entered on foot.");
                yield break;
            }
            yield return chapter.Stage();
        }

        /// <summary>Opens the way into the loaded chapter. Returns false until it is ready.</summary>
        public static bool Open(ChapterExit exit)
        {
            if (busy || !IsPreloadReady || !exit || exit.NextScene != arriving)
                return false;
            busy = true;
            openExit = exit;
            Runner.Instance.StartCoroutine(Enter(exit, generation));
            return true;
        }

        /// <summary>True while the door of <paramref name="exit"/> stands open for the first walk through it.</summary>
        internal static bool IsOpen(ChapterExit exit) => openExit && openExit == exit;

        private static IEnumerator Enter(ChapterExit exit, int run)
        {
            ChapterScene from = current, to = next;
            yield return Pass(exit, from, to, true, run);
            if (run != generation)
                yield break;
            openExit = null;
            // Once the systems were handed over this passage is used up, even if the player has walked back out since:
            // from then on both chapters are known neighbours. Keeping it would block every later chapter.
            if (frontier == to)
            {
                yield return PutAway(current == to ? from : to, current, run);
                if (run != generation)
                    yield break;
                next = null;
                arriving = null;
            }
            // Otherwise the player walked off before that. The next chapter still stands ready behind the closed door.
            Finish();
        }

        private static void Finish()
        {
            if (Player && Player.TryGetComponent(out PlayerCamera view)) view.RefreshVisualObstacles();
            measured = null;
            crossing = busy = false;
        }

        // ================================================================ way back

        // Runs every frame. A known neighbour wakes when the player turns towards its door, not just because the player
        // is still standing near the door that has only now closed.
        private static void Watch()
        {
            if (busy || loading != null || deferred != null || !current || !Player || SceneFlow.IsTransitioning)
                return;
            if (!session) session = UnityEngine.Object.FindFirstObjectByType<GameSession>();
            if (!objectives) objectives = UnityEngine.Object.FindFirstObjectByType<ObjectiveSystem>();
            if (!session || !session.IsPlaying || !CanTurnBack)
                return;

            string back = cameFrom.TryGetValue(current.Name, out string earlier) ? earlier : null;
            string on = null;
            foreach (KeyValuePair<string, string> step in cameFrom)
                if (step.Value == current.Name)
                    on = step.Key;
            PassageDoor backDoor = back != null ? current.Entrance : null;
            PassageDoor onDoor = on != null && current.Exit ? current.Exit.Door : null;
            if (!backDoor && !onDoor)
                return;
            bool goingBack = backDoor && (!onDoor || Away(backDoor) <= Away(onDoor));
            PassageDoor door = goingBack ? backDoor : onDoor;
            float distance = Away(door);
            if (measured != door)
            {
                measured = door;
                farthest = distance;
            }
            farthest = Mathf.Max(farthest, distance);
            float range = goingBack && current.SharesSpace ? SharedWakeDistance : WakeDistance;
            if (distance > range || distance > farthest - Turned)
                return;
            busy = true;
            Runner.Instance.StartCoroutine(Visit(goingBack ? back : on, goingBack, door, range, generation));
        }

        private static float Away(PassageDoor door) => Vector3.Distance(Player.position, door.transform.position);

        private static IEnumerator Visit(string neighbour, bool goingBack, PassageDoor door, float range, int run)
        {
            ChapterScene here = current, there = ChapterScene.Find(neighbour);
            if (goingBack)
                yield return here.HideShared();
            if (run != generation)
                yield break;
            if (!there)
            {
                // After a restart only the chapter that was restarted is in memory.
                yield return LoadBeside(neighbour, run);
                if (run != generation || deferred != null)
                    yield break;
                there = ChapterScene.Find(neighbour);
                if (!there)
                {
                    cameFrom.Remove(here.Name);
                    Finish();
                    yield break;
                }
                there.ShowShared();
                there.Lights.SetShared(1f);
            }
            yield return there.Wake(StepsBetween(there, frontier));
            if (run != generation)
                yield break;

            ChapterScene earlier = goingBack ? there : here, later = goingBack ? here : there;
            // The door only opens for a player who comes close; whoever walks off again finds it closed as before.
            while (Away(door) > OpenDistance)
            {
                if (Away(door) > range + DozeMargin || !CanTurnBack)
                {
                    yield return PutAway(there, here, run);
                    if (run == generation)
                        Finish();
                    yield break;
                }
                yield return null;
                if (run != generation)
                    yield break;
            }
            if (earlier.Exit)
                yield return Pass(earlier.Exit, earlier, later, false, run);
            if (run != generation)
                yield break;
            yield return PutAway(current == here ? there : here, current, run);
            if (run == generation)
                Finish();
        }

        private static int StepsBetween(ChapterScene from, ChapterScene to)
        {
            int steps = 0;
            string name = to ? to.Name : null;
            while (name != null && name != from.Name && steps < 8)
            {
                steps++;
                cameFrom.TryGetValue(name, out name);
            }
            return steps;
        }

        /// <summary>Switches the chapter behind the closed door off. Parts that shared its space come back first.</summary>
        private static IEnumerator PutAway(ChapterScene left, ChapterScene stay, int run)
        {
            left.Quiet();
            bool shared = stay.SharedHidden;
            if (shared)
                stay.ShowShared(softly: true);
            yield return left.Sleep();
            if (run != generation)
                yield break;
            if (stay.SharesSpace)
                yield return stay.LightShared();
        }

        // ================================================================ the doorway

        /// <summary>
        /// The doorway between two complete chapters, for as long as it is open. Both are real here: the player can stop,
        /// turn round, or walk back and forth. It ends when the door of the chapter the player is in has closed.
        /// </summary>
        private static IEnumerator Pass(ChapterExit exit, ChapterScene earlier, ChapterScene later, bool first, int run)
        {
            crossing = true;
            if (!session) session = UnityEngine.Object.FindFirstObjectByType<GameSession>();
            Camera view = Camera.main;
            Transform walker = Player;
            var playerCamera = walker.GetComponent<PlayerCamera>();
            PassageDoor outer = exit.Door, inner = later.Entrance;
            Vector3 way = exit.PassageForward, outerAt = exit.PassageOrigin;
            Vector3 innerAt = inner ? inner.transform.position : outerAt;
            bool inLater = current == later;
            float arm = first ? exit.DoorwayArm : DoorwayArm;

            ChapterScene beyond = inLater ? earlier : later;
            for (float waited = 0f; waited < FloorPatience && !FloorAnswers(beyond, exit, !inLater); waited += Time.deltaTime)
            {
                yield return null;
                if (run != generation)
                    yield break;
            }

            // Metres past the neighbour's door, and metres inside the chapter the player is in.
            float Into(Vector3 point) => inLater ? Vector3.Dot(outerAt - point, way) : Vector3.Dot(point - innerAt, way);
            float Inside(Vector3 point) => inLater ? Vector3.Dot(point - innerAt, way) : Vector3.Dot(outerAt - point, way);
            PassageDoor Near() => inLater ? inner : outer;

            ChapterGradeFade look = ChapterGradeFade.Begin(earlier, later, inLater, view);
            if (playerCamera) playerCamera.RefreshVisualObstacles();
            PassageDoor far = inLater ? outer : inner;
            if (far) far.Open(true); // hidden behind the one that is still closed
            if (Near()) Near().Open();
            DoorOpened?.Invoke(inLater ? earlier.Name : later.Name);

            bool closing = false, crossed = false;
            while (true)
            {
                yield return null;
                if (run != generation)
                    yield break;
                Vector3 body = walker.position, lens = view.transform.position;
                bool playing = first ? exit.CanLeave : session && session.IsPlaying;
                if (playing && Into(body) >= PlayerClearance && Into(lens) >= CameraClearance)
                {
                    if (first)
                        HandOver(earlier, later, walker);
                    else
                    {
                        current = inLater ? earlier : later;
                        ChapterRevisited?.Invoke(current.Name);
                    }
                    first = false;
                    inLater = !inLater;
                    closing = crossed = true;
                }
                look.Follow(inLater, Into(body));

                PassageDoor near = Near();
                if (!near)
                    break;
                // A player who turns back into the doorway holds the door open.
                bool clear = Inside(body) >= 0.8f && Inside(lens) >= 0.35f;
                float distance = Vector3.Distance(body, near.transform.position);
                if (clear && (distance > CloseDistance || !first && !CanTurnBack))
                    closing = true;
                if (closing && clear) near.Close();
                else near.Open();
                if (playerCamera && !first && (crossed || distance < DoorwayRange))
                {
                    // Past the door the arm stays short until the door has closed behind the camera.
                    playerCamera.LimitArm(arm, crossed || Inside(body) < 0f ? 0f : distance / DoorwayRange);
                    playerCamera.FollowThrough(near.transform.position, way);
                }
                if (closing && clear && near.IsClosed)
                    break;
            }

            ChapterScene hidden = inLater ? earlier : later;
            if (!first) hidden.Quiet(); // a chapter nobody has entered yet has nothing awake that acts
            look.DoorClosed(inLater);
            ChapterHidden?.Invoke(hidden.Name);
            // Its lamps go out softly: they have no shadows, so their last glow can reach through the wall.
            while (ChapterGradeFade.IsRunning)
            {
                yield return null;
                if (run != generation)
                    yield break;
            }
        }

        /// <summary>
        /// True when physics knows the floor behind the door. A chapter that was only just switched on can already be
        /// drawn while queries still pass through it (seen once on Windows, for 0.7 s), so the door waits for its floor.
        /// </summary>
        internal static bool FloorAnswers(ChapterScene chapter, ChapterExit exit, bool forward)
        {
            PassageDoor entrance = forward ? chapter.Entrance : null;
            Vector3 door = entrance ? entrance.transform.position : exit.PassageOrigin;
            Vector3 into = forward ? exit.PassageForward : -exit.PassageForward;
            return FloorAt(chapter, door + into * 1.2f) && FloorAt(chapter, door + into * 2.5f);
        }

        private static bool FloorAt(ChapterScene chapter, Vector3 point)
        {
            foreach (RaycastHit hit in Physics.RaycastAll(point + Vector3.up, Vector3.down, 2f, ~0, QueryTriggerInteraction.Ignore))
                if (hit.collider.gameObject.scene == chapter.gameObject.scene)
                    return true;
            return false;
        }

        // The world hands over while the door starts to close. The snapshot is only the checkpoint for a restart.
        private static void HandOver(ChapterScene from, ChapterScene to, Transform walker)
        {
            ChapterLeaving?.Invoke(from.Name);
            ChapterCarryOver.Store(to.Name, PlayerSnapshot.Capture(walker.GetComponent<Health>(), walker.GetComponent<Inventory>()));
            WorldState.CommitAll(); // also what was taken past the door, and on a walk back through older chapters
            cameFrom[to.Name] = from.Name;
            to.Adopt(from);
            frontier = current = to;
            ChapterActivated?.Invoke(to.Name);
        }

        // ================================================================ full loads

        /// <summary>
        /// Runs a full scene load (restart, menu, new game) as soon as no background load is in flight. Such a load
        /// replaces every chapter, including those that wait behind their doors.
        /// </summary>
        public static void RunWhenIdle(Action load)
        {
            if (load == null)
                return;
            bool waiting = deferred != null;
            deferred += load;
            if (waiting)
                return;
            if (loading == null)
                Flush();
            else
                Runner.Instance.StartCoroutine(FlushWhenIdle());
        }

        private static IEnumerator FlushWhenIdle()
        {
            while (loading != null)
                yield return null;
            Flush();
        }

        private static void Flush()
        {
            Action run = deferred;
            Forget();
            run?.Invoke();
        }

        private static void Forget()
        {
            generation++;
            deferred = null;
            loading = null;
            loadingScene = arriving = null;
            next = frontier = current = null;
            openExit = null;
            player = null;
            session = null;
            objectives = null;
            measured = null;
            crossing = busy = false;
            ChapterGradeFade.Cancel();
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetOnPlay()
        {
            Forget();
            cameFrom.Clear();
            DoorOpened = null;
            ChapterActivated = null;
            ChapterLeaving = null;
            ChapterRevisited = null;
            ChapterHidden = null;
        }

        /// <summary>Persistent coroutine host; it outlives every scene.</summary>
        private sealed class Runner : MonoBehaviour
        {
            private static Runner instance;

            public static Runner Instance
            {
                get
                {
                    if (instance)
                        return instance;
                    var host = new GameObject("ChapterStreamer");
                    DontDestroyOnLoad(host);
                    host.hideFlags = HideFlags.HideInHierarchy;
                    return instance = host.AddComponent<Runner>();
                }
            }

            public static void Wake() => _ = Instance;

            private void Update() => Watch();
        }
    }
}
