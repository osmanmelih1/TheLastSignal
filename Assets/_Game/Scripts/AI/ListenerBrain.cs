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
        private SoundEvent accepted;
        private bool hasAccepted;
        private bool inspecting;

        /// <summary>It stands still because of a noise, not for the pause at a waypoint.</summary>
        public bool ListensToNoise => State == NpcState.Listen && hasListenCue;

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
            if (CanSeeTarget)
                hasAccepted = false;
            else if (heard)
                heard = AcceptCue(sound);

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
                    else if (waiting || UpdateInvestigateMove())
                    {
                        // At the place of the noise it listens for longer than at a waypoint.
                        inspecting = true;
                        BeginListen(false, default);
                    }
                    break;
                case NpcState.Chase:
                    // A distant broken bottle or alarm is a place to inspect, not confirmed prey.
                    if (heard && !CanSeeTarget && !IsClose(sound) && sound.Radius >= LoudSoundRadius)
                        React(sound, true);
                    else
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

        private bool IsClose(SoundEvent sound) =>
            (sound.Position - transform.position).sqrMagnitude <= ConfirmRadius * ConfirmRadius;

        // HearingSensor arbitrates pending events. This memory persists after TryConsume.
        // A close contact may interrupt an investigation. Repeated steps still confirm
        // a faint cue in Listen and sustain a blind chase at the last audible position.
        private bool AcceptCue(SoundEvent sound)
        {
            if (!IsClose(sound) && !TurnsTo(sound))
                return false;
            if (hasAccepted && sound.Time - accepted.Time < focusSeconds && !IsClose(sound))
            {
                if (sound.Radius < accepted.Radius)
                    return false;
                if (State == NpcState.Investigate && sound.Radius == accepted.Radius &&
                    (sound.Position - accepted.Position).sqrMagnitude < 0.64f)
                    return false;
            }

            hasAccepted = true;
            accepted = sound;
            LastKnownPosition = sound.Position;
            return true;
        }

        /// <param name="alert">True when already listening or searching: any sound is worth investigating.</param>
        private void React(SoundEvent sound, bool alert)
        {
            if (IsClose(sound))
                ChaseSound(sound.Position);
            else if (alert || sound.Radius >= LoudSoundRadius)
                Investigate(sound);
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
                listenEndTime = Time.time + (inspecting ? Mathf.Max(ListenDuration, config.InvestigateWaitTime) : ListenDuration);
                inspecting = false;
                return;
            }
            base.OnEnter(state);
        }
    }
}
