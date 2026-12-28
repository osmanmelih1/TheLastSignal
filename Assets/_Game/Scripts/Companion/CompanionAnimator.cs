using System;
using UnityEngine;

namespace TheLastSignal.Companion
{
    /// <summary>Optional in-place presentation on a visual child. No animation controls movement.</summary>
    [DisallowMultipleComponent]
    public sealed class CompanionAnimator : MonoBehaviour
    {
        [SerializeField] private Animator model = null;
        [Tooltip("Optional overrides when imported clips do not have the standard slot names.")]
        [SerializeField] private AnimationClip idle = null, walk = null, run = null, crouchIdle = null,
            crouchWalk = null, talking = null, hide = null, ladderClimb = null;

        private static readonly int Speed = Animator.StringToHash("Speed");
        private static readonly int Crouch = Animator.StringToHash("Crouch");
        private static readonly int Talk = Animator.StringToHash("Talking");
        private static readonly int Hide = Animator.StringToHash("Hide");
        private static readonly int Climb = Animator.StringToHash("LadderClimb");
        // Second package of the model. Every name is optional: without the state she simply keeps her base movement.
        private static readonly int Standing = Animator.StringToHash("Standing"),
            Ladder = Animator.StringToHash("LadderClimb"), Alert = Animator.StringToHash("AlertIdle"),
            Startled = Animator.StringToHash("DangerReact"), Listen = Animator.StringToHash("Listen");
        private static readonly int[] Pastimes =
        {
            Animator.StringToHash("LookAround"), Animator.StringToHash("CheckSurroundings"), Animator.StringToHash("RelaxIdle")
        };
        private const float BriskWalk = 1.25f, SlowRun = 1.5f;
        private const float FirstPastime = 7f, NextPastime = 11f, RelaxSeconds = 7f;
        private int faceLayer = -1, lipLayer = -1, face, extra, pastime;
        private string lips;
        private float restless, extraUntil;
        private bool wasDanger, speaking;
        private RuntimeAnimatorController bound;
        private bool hasSpeed, hasWalk, hasRun, hasCrouch, hasLowWalk, hasTalk, hasHide, hasClimb;

        private void Awake()
        {
            if (!model) model = GetComponentInChildren<Animator>(true);
            if (!model || !model.transform.IsChildOf(transform) || model.transform == transform)
            {
                model = null;
                return;
            }
            model.applyRootMotion = false;
            model.fireEvents = false;
        }

        // Rebind after a controller swap, or explicitly after changing an override in place.
        public void Refresh() => bound = null;

        private void Bind(RuntimeAnimatorController controller)
        {
            bound = controller;
            AnimationClip[] clips = controller.animationClips;
            AnimatorControllerParameter[] parameters = model.parameters;
            bool Has(AnimationClip clip, string slot) => Array.Exists(clips, c =>
                c && c.length > 0f && (clip ? c == clip : c.name == slot));
            bool Parameter(int id, AnimatorControllerParameterType type = AnimatorControllerParameterType.Bool) =>
                Array.Exists(parameters, p => p.nameHash == id && p.type == type);

            hasSpeed = Parameter(Speed, AnimatorControllerParameterType.Float) && Has(idle, "Idle");
            hasWalk = Has(walk, "Walk");
            hasRun = Has(run, "Run");
            hasCrouch = Parameter(Crouch) && Has(crouchIdle, "CrouchIdle");
            hasLowWalk = Has(crouchWalk, "CrouchWalk");
            hasTalk = Parameter(Talk) && Has(talking, "Talking");
            hasHide = Parameter(Hide) && Has(hide, "Hide");
            hasClimb = Parameter(Climb) && Has(ladderClimb, "LadderClimb");
            faceLayer = model.GetLayerIndex("Face");
            lipLayer = model.GetLayerIndex("Lips");
            lips = null;
            face = extra = 0;
            if (!hasSpeed || !hasWalk || !hasRun || !hasCrouch || !hasLowWalk || !hasTalk)
                Debug.LogWarning("Companion: incomplete locomotion or dialogue clips/parameters. Check the contract.", this);
        }

        internal string FaceShown => faceLayer < 0 ? "none" : model.GetCurrentAnimatorClipInfoCount(faceLayer) > 0
            ? model.GetCurrentAnimatorClipInfo(faceLayer)[0].clip.name : "-";
        internal int Extra => extra;

        private Cinematics.StagedClips stage;

        /// <summary>
        /// A director plays her clips from here on and everything of her own rests. Given back, she stands with a neutral face
        /// and a closed mouth.
        /// </summary>
        internal Cinematics.StagedClips Perform(bool on, float blend)
        {
            if (!model || !model.runtimeAnimatorController) return null;
            if (on) return stage ??= hasClimb ? new Cinematics.StagedClips(model, "LadderClimb", "LadderClimb") : new Cinematics.StagedClips(model);
            if (stage == null) return null;
            stage.Leave(0, "Standing", blend);
            if (faceLayer >= 0) stage.Leave(faceLayer, "Face_Neutral", blend);
            if (lipLayer >= 0) stage.Leave(lipLayer, "Lip_Silent", blend);
            if (blend <= 0f && model.isActiveAndEnabled) model.Update(0f); // also while time stands still
            stage = null;
            lips = null;
            face = Animator.StringToHash("Face_Neutral");
            extra = 0;
            restless = 0f;
            return null;
        }

        internal void Drive(float speed, float walkRate, float runRate, float lowRate,
            bool low, bool talk, bool hidden, bool climbing)
        {
            if (!model || !model.isActiveAndEnabled || !model.isInitialized) return;
            if (model.applyRootMotion) model.applyRootMotion = false;
            if (!model.runtimeAnimatorController) { Refresh(); return; }
            if (bound != model.runtimeAnimatorController) Bind(model.runtimeAnimatorController);
            if (stage != null) return;

            bool crouched = low && hasCrouch;
            float blend = 0f, pace = 1f;
            if (crouched && hasLowWalk)
            {
                // The player crouches a little slower than her clip. Mixed with the crouched idle the feet would slide,
                // so the whole step is played, only slower.
                float share = speed / lowRate;
                blend = Mathf.Clamp01(share * 1.6f);
                if (share > 0.625f) pace = Mathf.Min(share, 1.15f);
            }
            else if (!crouched && hasWalk)
            {
                // Half of each clip makes the feet slide. She walks briskly or runs slowly, and the clip keeps to her pace.
                float share = hasRun ? Mathf.InverseLerp(walkRate * BriskWalk, walkRate * SlowRun, speed) : 0f;
                blend = speed <= walkRate ? 0.5f * Mathf.Clamp01(speed / walkRate) : 0.5f + 0.5f * share;
                if (speed > walkRate) pace = Mathf.Clamp(speed / Mathf.Lerp(walkRate, runRate, share), 0.75f, BriskWalk);
            }

            if (!climbing) model.speed = Mathf.MoveTowards(model.speed, pace, 2f * Time.deltaTime);
            if (hasSpeed) model.SetFloat(Speed, blend, 0.09f, Time.deltaTime);
            if (hasCrouch) model.SetBool(Crouch, crouched);
            if (hasTalk) model.SetBool(Talk, talk || speaking);
            if (hasHide) model.SetBool(Hide, hidden);
            if (hasClimb) model.SetBool(Climb, climbing);
        }

        /// <summary>
        /// On a ladder the clip belongs to the place on the rungs and not to its own clock: one loop is one rung.
        /// Negative rungs are the way to the first one.
        /// </summary>
        internal void OnRungs(bool on, float rungs, float rungsPerSecond)
        {
            if (!model || !model.isActiveAndEnabled || !model.isInitialized || stage != null) return;
            if (!on || !hasClimb)
            {
                if (!Mathf.Approximately(model.speed, 1f)) model.speed = 1f;
                return;
            }
            Leave(0.1f);
            AnimatorStateInfo now = model.GetCurrentAnimatorStateInfo(0);
            if (now.shortNameHash != Ladder)
            {
                if (rungs >= 0f) model.Play(Ladder, 0, Mathf.Repeat(rungs, 1f));
                return;
            }
            float natural = now.length > 0f ? 1f / (now.length * Mathf.Max(0.01f, model.speed)) : rungsPerSecond;
            model.speed = Mathf.Clamp(rungsPerSecond / natural, 0.2f, 1.4f);
            float next = now.normalizedTime + rungsPerSecond * Time.deltaTime;
            if (Mathf.Abs(Mathf.DeltaAngle(next * 360f, rungs * 360f)) > 12f) model.Play(Ladder, 0, Mathf.Repeat(rungs, 1f));
        }

        /// <summary>
        /// What she does besides walking: a face that fits, a look around when nothing happens, a start when an enemy comes.
        /// The base movement always wins: the first step, a crouch or the ladder ends it.
        /// </summary>
        internal void Express(CompanionState state, bool speaks, bool spokenTo, bool danger, float pace)
        {
            if (!model || !model.isActiveAndEnabled || !model.isInitialized || !bound || stage != null) return;
            Face(state == CompanionState.Cinematic ? "Face_Determined" : danger ? "Face_Fear"
                : state == CompanionState.Hide || state == CompanionState.CrouchFollow || hasCrouch && model.GetBool(Crouch) ? "Face_Concerned"
                : speaks ? "Face_Hopeful" : spokenTo ? "Face_Listening" : state == CompanionState.CatchUp ? "Face_Determined" : "Face_Neutral");

            bool rests = state is CompanionState.Idle or CompanionState.Wait && pace < 0.05f && !(hasCrouch && model.GetBool(Crouch)) &&
                (speaking || !(hasTalk && model.GetBool(Talk))) && !(hasHide && model.GetBool(Hide));
            if (!rests)
            {
                Leave(0.18f);
                restless = 0f;
                speaking = false;
                wasDanger = danger;
                return;
            }
            speaking = speaks && !danger;
            if (extra != 0 && Time.time >= extraUntil) Leave(0.45f);
            if (danger)
            {
                if (!wasDanger) Do(Startled, 0.12f, 1.35f);
                else if (extra == 0 || IsPastime(extra) || extra == Listen) Do(Alert, 0.35f, 60f);
            }
            else if (extra == Alert) Leave(0.5f);
            else if (speaks) Leave(0.3f);
            else if (spokenTo)
            {
                if (extra != Listen) Do(Listen, 0.35f, 30f);
            }
            else if (extra == Listen) Leave(0.45f);
            else if (extra == 0 && (restless += Time.deltaTime) > (pastime == 0 ? FirstPastime : NextPastime))
            {
                int next = Pastimes[pastime++ % Pastimes.Length];
                Do(next, 0.45f, next == Pastimes[2] ? RelaxSeconds : 5.2f);
            }
            wasDanger = danger;
        }

        private static bool IsPastime(int state) => Array.IndexOf(Pastimes, state) >= 0;

        private void Do(int state, float fade, float seconds)
        {
            restless = 0f;
            if (!model.HasState(0, state)) return;
            model.CrossFadeInFixedTime(state, fade, 0);
            extra = state;
            extraUntil = Time.time + seconds;
        }

        // The one-shots return by themselves at the end of the clip; the loops and everything interrupted go back from here.
        private void Leave(float fade)
        {
            if (extra == 0) return;
            AnimatorStateInfo now = model.GetCurrentAnimatorStateInfo(0), next = model.GetNextAnimatorStateInfo(0);
            if ((now.shortNameHash == extra && next.shortNameHash == 0 || next.shortNameHash == extra) && model.HasState(0, Standing))
                model.CrossFadeInFixedTime(Standing, fade, 0);
            extra = 0;
        }

        /// <summary>
        /// The mouth for a recorded line, "Lip_" and the id of the line, in the frame the voice starts. Null closes it.
        /// The clips are timed to Hayrunisa's recordings, so nothing moves under a subtitle without a voice.
        /// </summary>
        internal void Lips(string line)
        {
            if (stage != null || line == lips || lipLayer < 0 || !model || !model.isActiveAndEnabled || !model.isInitialized) return;
            lips = line;
            int state = Animator.StringToHash(line == null ? "Lip_Silent" : "Lip_" + line);
            if (!model.HasState(lipLayer, state)) state = Animator.StringToHash("Lip_Silent");
            if (model.HasState(lipLayer, state)) model.CrossFadeInFixedTime(state, 0.05f, lipLayer);
        }

        private void Face(string state)
        {
            int wanted = Animator.StringToHash(state);
            if (faceLayer < 0 || face == wanted || !model.HasState(faceLayer, wanted)) return;
            model.CrossFadeInFixedTime(wanted, 0.35f, faceLayer);
            face = wanted;
        }
    }
}
