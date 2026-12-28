using System.Collections.Generic;
using UnityEngine;

namespace TheLastSignal.Cinematics
{
    /// <summary>
    /// Shows states of an Animator at the second a director wants. The Animator keeps its own clock; it is only put back
    /// into step when it has lost more than a picture. States carry the names of their clips.
    /// </summary>
    internal sealed class StagedClips
    {
        private const float Drift = 0.034f;
        private readonly Animator model;
        private readonly Dictionary<string, float> lengths = new();
        private readonly int[] wanted, askedIn;

        // A state of the game's own Animator graph that leaves again by itself as soon as its flag is off.
        private readonly int flagged, flag;

        internal StagedClips(Animator model, string flaggedState = null, string flag = null)
        {
            this.model = model;
            flagged = flaggedState == null ? 0 : Animator.StringToHash(flaggedState);
            this.flag = flag == null ? 0 : Animator.StringToHash(flag);
            wanted = new int[model.layerCount];
            askedIn = new int[model.layerCount];
            if (model.runtimeAnimatorController)
                foreach (AnimationClip clip in model.runtimeAnimatorController.animationClips)
                    if (clip) lengths[clip.name] = clip.length;
            model.speed = 1f;
        }

        internal Animator Model => model;
        internal int Layer(string name) => model.GetLayerIndex(name);
        internal float Length(string clip) => lengths.TryGetValue(clip, out float length) ? length : 0f;
        internal bool Knows(int layer, string state) => layer >= 0 && model.HasState(layer, Animator.StringToHash(state));

        /// <param name="blend">Seconds over which the state replaces the one before. 0 is a cut.</param>
        internal bool Show(int layer, string state, float second, bool loops = false, float blend = 0f)
        {
            if (!model || !model.isActiveAndEnabled || !model.isInitialized || !Knows(layer, state)) return false;
            int id = Animator.StringToHash(state);
            float length = Mathf.Max(0.01f, Length(state));
            float at = loops ? Mathf.Repeat(second, length) : Mathf.Clamp(second, 0f, length);
            if (wanted[layer] != id)
            {
                wanted[layer] = id;
                askedIn[layer] = Time.frameCount;
                if (flagged != 0 && layer == 0) model.SetBool(flag, id == flagged);
                if (blend > 0f) model.CrossFadeInFixedTime(id, blend, layer, at);
                else model.Play(id, layer, at / length);
                return true;
            }
            if (Time.deltaTime <= 0f || Time.frameCount <= askedIn[layer] + 1) return true;
            AnimatorStateInfo now = model.GetNextAnimatorStateInfo(layer);
            if (now.shortNameHash != id) now = model.GetCurrentAnimatorStateInfo(layer);
            if (now.shortNameHash == id)
            {
                float next = now.normalizedTime * length + Time.deltaTime;
                float off = loops ? Mathf.DeltaAngle(next / length * 360f, at / length * 360f) / 360f * length
                    : Mathf.Clamp(next, 0f, length) - at;
                if (Mathf.Abs(off) <= Drift) return true;
            }
            model.Play(id, layer, at / length);
            askedIn[layer] = Time.frameCount;
            return true;
        }

        /// <summary>Back to a state that keeps its own time.</summary>
        internal void Leave(int layer, string state, float blend)
        {
            if (!model || !model.isActiveAndEnabled || !model.isInitialized || !Knows(layer, state)) return;
            wanted[layer] = 0;
            if (flagged != 0 && layer == 0) model.SetBool(flag, false);
            int id = Animator.StringToHash(state);
            if (blend > 0f) model.CrossFadeInFixedTime(id, blend, layer, 0f);
            else model.Play(id, layer, 0f);
        }
    }
}
