using TheLastSignal.Audio;
using UnityEngine;

namespace TheLastSignal.AI
{
    /// <summary>
    /// Vision-led Runner. Sight starts a chase from any living state. Sounds send it to investigate the
    /// sound's location. Losing sight leads to a timed search, then back to patrol. Uses no Listen state.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class RunnerBrain : NpcBrain
    {
        protected override void Think(bool targetAlive, bool heard, SoundEvent sound)
        {
            switch (State)
            {
                case NpcState.Patrol:
                    if (CanSeeTarget) Enter(NpcState.Chase);
                    else if (heard) Investigate(sound);
                    else if (UpdatePatrol()) WaitAtWaypoint();
                    else if (waiting) LookAround();
                    break;
                case NpcState.Investigate:
                    if (CanSeeTarget) Enter(NpcState.Chase);
                    else if (heard && TurnsTo(sound)) Investigate(sound);
                    else UpdateInvestigate();
                    break;
                case NpcState.Chase:
                    UpdateChase(targetAlive, heard, sound);
                    break;
                case NpcState.Attack:
                    UpdateAttack(targetAlive);
                    break;
                case NpcState.Search:
                    if (CanSeeTarget) Enter(NpcState.Chase);
                    else if (heard) Investigate(sound);
                    else UpdateSearch();
                    break;
            }
        }

        private void UpdateInvestigate()
        {
            if (waiting)
            {
                LookAround();
                if (Time.time >= waitUntil)
                    Enter(NpcState.Patrol);
                return;
            }

            if (UpdateInvestigateMove())
                waiting = BeginWait(config.InvestigateWaitTime);
        }
    }
}
