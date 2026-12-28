using System.Collections.Generic;
using TheLastSignal.Combat;
using TheLastSignal.Interaction;
using TheLastSignal.Player;
using Unity.Cinemachine;
using UnityEngine;

namespace TheLastSignal.Cinematics
{
    /// <summary>
    /// Takes the player's body out of the hands of whoever plays, and gives back exactly what it took. Session, Escape and
    /// cursor stay with <see cref="Game.GameSession"/>, so pause works through every cutscene.
    /// </summary>
    internal sealed class PlayerHold
    {
        private readonly List<Behaviour> suspended = new();
        private CharacterController body;
        private PlayerCamera view;

        internal void Take(Health player, CinemachineBrain brain, Canvas gameplayHud)
        {
            view = player.GetComponent<PlayerCamera>();
            body = player.GetComponent<CharacterController>();
            Suspend(brain);
            // GuardView can have hidden the body near a wall on the preceding frame, and it rests with the brain.
            view.SetBodyHidden(false);
            Suspend(player.GetComponent<PlayerActions>());
            Suspend(player.GetComponent<Interactor>());
            Suspend(player.GetComponent<AxeMelee>());
            Suspend(player.GetComponent<Weapon>());
            Suspend(player.GetComponent<BottleThrower>());
            // Empty hands: neither a real model nor a stand-in may stay in them.
            Suspend(player.GetComponent<WeaponFeedback>());
            Suspend(player.GetComponent<WeaponSocketRig>());
            view.SetHold(ViewHold.Captured);
            // NpcBrain checks target.isActiveAndEnabled even at the end of an attack windup.
            Suspend(player);
            Suspend(gameplayHud);
            body.enabled = false;
        }

        private void Suspend(Behaviour component)
        {
            if (!component || !component.enabled) return;
            suspended.Add(component);
            component.enabled = false;
        }

        /// <summary>Ahead of the rest, for the camera that has to be in place before the player gets it.</summary>
        internal void Return(Behaviour component)
        {
            if (component && suspended.Remove(component)) component.enabled = true;
        }

        internal void Give(Behaviour except = null)
        {
            if (body) body.enabled = true;
            if (view) view.SetHold(ViewHold.None);
            // Only what this hold has switched off. GameSession still gates pause and outcomes.
            foreach (Behaviour component in suspended)
                if (component && component != except) component.enabled = true;
            suspended.Clear();
        }
    }
}
