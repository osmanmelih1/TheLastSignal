using TheLastSignal.Audio;
using TheLastSignal.Config;
using UnityEngine;

namespace TheLastSignal.AI
{
    /// <summary>
    /// Hearing-led Listener. A faint sound makes it stop and listen; a second sound, or a loud one, sends it to
    /// investigate. A sound within the confirm radius starts a chase that heard sounds keep alive. Its vision is
    /// short and narrow. It never tracks the target's live position without sight.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class ListenerBrain : NpcBrain
    {
        private ListenerConfig listenerConfig;
        private float listenEndTime;
        private bool hasListenCue;
        private Vector3 listenCue;

        protected override bool SoundSustainsChase => true;

        private float ListenDuration => listenerConfig ? listenerConfig.ListenDuration : 1.5f;
        private float ConfirmRadius => listenerConfig ? listenerConfig.ConfirmRadius : 4f;
        private float LoudSoundRadius => listenerConfig ? listenerConfig.LoudSoundRadius : 12f;

        protected override void Awake()
        {
            base.Awake();
            listenerConfig = config as ListenerConfig;
            if (config && !listenerConfig)
                Debug.LogWarning($"{name} uses a plain NpcConfig. Listener defaults apply.", this);
        }

        protected override void Think(bool targetAlive, bool heard, SoundEvent sound)
        {
            switch (State)
            {
                case NpcState.Patrol:
                    if (CanSeeTarget) Enter(NpcState.Chase);
                    else if (heard) React(sound, false);
                    else if (UpdatePatrol())
                    {
                        // Pause at every waypoint to listen, then continue the route.
                        resumeNextWaypoint = true;
                        BeginListen(false, default);
                    }
                    break;
                case NpcState.Listen:
                    if (CanSeeTarget) Enter(NpcState.Chase);
                    else if (heard) React(sound, true);
                    else UpdateListen();
                    break;
                case NpcState.Investigate:
                    if (CanSeeTarget) Enter(NpcState.Chase);
                    else if (heard) React(sound, true);
                    else if (waiting || UpdateInvestigateMove()) BeginListen(false, default);
                    break;
                case NpcState.Chase:
                    UpdateChase(targetAlive, heard, sound);
                    break;
                case NpcState.Attack:
                    UpdateAttack(targetAlive);
                    break;
                case NpcState.Search:
                    if (CanSeeTarget) Enter(NpcState.Chase);
                    else if (heard) React(sound, true);
                    else UpdateSearch();
                    break;
            }
        }

        /// <param name="alert">True when already listening or searching: any sound is worth investigating.</param>
        private void React(SoundEvent sound, bool alert)
        {
            Vector3 offset = sound.Position - transform.position;
            offset.y = 0f;
            if (offset.sqrMagnitude <= ConfirmRadius * ConfirmRadius)
                ChaseSound(sound.Position);
            else if (alert || sound.Radius >= LoudSoundRadius)
                Investigate(sound.Position);
            else
                BeginListen(true, sound.Position);
        }

        private void BeginListen(bool withCue, Vector3 cue)
        {
            hasListenCue = withCue;
            listenCue = cue;
            Enter(NpcState.Listen);
        }

        private void UpdateListen()
        {
            if (hasListenCue)
                FacePoint(listenCue);
            else
                LookAround();

            if (Time.time >= listenEndTime)
                Enter(NpcState.Patrol);
        }

        protected override void OnEnter(NpcState state)
        {
            // Only a waypoint pause resumes the route at the next waypoint.
            if (state != NpcState.Listen && state != NpcState.Patrol)
                resumeNextWaypoint = false;

            if (state == NpcState.Listen)
            {
                Stop();
                listenEndTime = Time.time + ListenDuration;
                return;
            }
            base.OnEnter(state);
        }
    }
}
