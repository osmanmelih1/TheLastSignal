using TheLastSignal.Audio;
using UnityEngine;

namespace TheLastSignal.Game
{
    /// <summary>Authored aerial path. All positions come from scene anchors, including the final hover.</summary>
    [DisallowMultipleComponent]
    public sealed class RescueFlight : MonoBehaviour
    {
        [Header("Aircraft and world anchors")]
        [SerializeField] private Transform aircraft = null;
        [SerializeField] private Transform approach = null;
        [Tooltip("Optional quadratic Bezier control point, not a waypoint.")]
        [SerializeField] private Transform bend = null;
        [SerializeField] private Transform hover = null;
        [Tooltip("Top pivot. The fully extended mesh hangs along local -Y.")]
        [SerializeField] private Transform ladder = null;
        [Header("Optional way off, from the hover on. Without it the aircraft stays and only the camera moves back.")]
        [SerializeField] private Transform[] departure = System.Array.Empty<Transform>();
        [Tooltip("The ladder is pulled in during this part of the way.")]
        [SerializeField, Range(0.05f, 0.5f)] private float ladderIn = 0.2f;

        [Header("Local rotor axes and signed RPM")]
        [SerializeField] private Transform mainRotor = null;
        [SerializeField] private Vector3 mainAxis = Vector3.up;
        [SerializeField] private float mainRpm = 280f;
        [SerializeField] private Transform tailRotor = null;
        [SerializeField] private Vector3 tailAxis = Vector3.right;
        [SerializeField] private float tailRpm = -1070f;

        [Header("Searchlight")]
        [SerializeField] private Light spotlight = null;
        [SerializeField] private Transform target = null;
        [SerializeField] private Color beamColor = new(1f, 0.79f, 0.53f);
        [SerializeField] private RescueAudio sound = null;

        private Vector3 fullScale;
        private float intensity;

        /// <summary>The aircraft flies off after the climb.</summary>
        internal bool Departs => departure.Length > 1 && System.Array.TrueForAll(departure, p => p && !p.IsChildOf(aircraft));
        internal Transform Aircraft => aircraft;
        internal Vector3 Centre => aircraft.position + Vector3.up * 1.2f;

        /// <summary>The place on the way off: a smooth line through all points, slow at first.</summary>
        internal Vector3 Way(float progress)
        {
            float t = Mathf.Clamp01(progress);
            // Rises gently, then keeps getting faster. Constant steps between points would be fast at once.
            float s = departure.Length * Mathf.Pow(t, 1.25f);
            int i = Mathf.Min((int)s, departure.Length - 1);
            Vector3 P(int k) => k <= 0 ? hover.position : departure[Mathf.Min(k, departure.Length) - 1].position;
            Vector3 a = P(i - 1), b = P(i), c = P(i + 1), d = i + 2 > departure.Length ? 2f * c - b : P(i + 2);
            float u = s - i;
            return 0.5f * (2f * b + (c - a) * u + (2f * a - 5f * b + 4f * c - d) * (u * u) + (3f * b - a - 3f * c + d) * (u * u * u));
        }

        // Nose down and into the turn, as far as a loaded helicopter with people in the door would.
        private void Depart(float progress)
        {
            const float step = 0.012f;
            Vector3 here = Way(progress), ahead = Way(progress + step) - here, past = here - Way(progress - step);
            if (progress + step > 1f) ahead = past;
            Vector3 flat = Vector3.ProjectOnPlane(ahead, Vector3.up);
            // It lifts off and slides sideways with the nose where it was. Only with some speed does the nose follow the course.
            float fast = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.4f, 0.7f, progress));
            float turn = Vector3.SignedAngle(Vector3.ProjectOnPlane(past, Vector3.up), flat, Vector3.up);
            Quaternion course = flat.sqrMagnitude > 0.0001f ? Quaternion.LookRotation(flat) : hover.rotation;
            Quaternion attitude = Quaternion.Slerp(hover.rotation, course, fast) *
                Quaternion.Euler(9f * fast, 0f, -Mathf.Clamp(turn * 1.2f, -14f, 14f) * fast);
            float ease = 1f - Mathf.Exp(-3f * Time.deltaTime);
            aircraft.SetPositionAndRotation(here, Quaternion.Slerp(aircraft.rotation, attitude, ease));
            Vector3 scale = fullScale;
            scale.y *= Mathf.SmoothStep(1f, 0.02f, progress / ladderIn);
            ladder.localScale = scale;
        }

        internal bool InFlight => IsConfigured && aircraft.gameObject.activeInHierarchy;
        internal bool LadderVisible => ladder && ladder.gameObject.activeInHierarchy;
        /// <summary>It hangs and can be seen.</summary>
        internal bool LadderShown => LadderVisible && ladder.GetComponentInChildren<Renderer>() is { forceRenderingOff: false };
        internal bool Carries(Transform node) => aircraft && node && node.IsChildOf(aircraft);
        internal bool UnderTrigger(Transform trigger) => aircraft && aircraft.IsChildOf(trigger);
        internal bool IsConfigured => isActiveAndEnabled && aircraft && !transform.IsChildOf(aircraft) &&
            (!aircraft.parent || aircraft.parent.gameObject.activeInHierarchy) &&
            approach && hover && !approach.IsChildOf(aircraft) && !hover.IsChildOf(aircraft) &&
            (!bend || !bend.IsChildOf(aircraft)) && LadderCanDeploy() &&
            (!mainRotor || (mainRotor != aircraft && mainRotor.IsChildOf(aircraft))) &&
            (!tailRotor || (tailRotor != aircraft && tailRotor.IsChildOf(aircraft))) &&
            (!spotlight || (target && spotlight.type == LightType.Spot && spotlight.transform != aircraft &&
                spotlight.transform.IsChildOf(aircraft)));

        private bool LadderCanDeploy()
        {
            if (!ladder || ladder == aircraft || !ladder.IsChildOf(aircraft)) return false;
            // The aircraft and ladder are toggled by this script. Their intermediate parents are not.
            for (var t = ladder.parent; t && t != aircraft; t = t.parent)
                if (!t.gameObject.activeSelf) return false;
            return true;
        }

        internal void Prepare()
        {
            fullScale = ladder.localScale;
            if (spotlight)
            {
                intensity = spotlight.intensity;
                spotlight.color = beamColor;
                spotlight.enabled = false;
            }
            aircraft.gameObject.SetActive(false);
            ladder.gameObject.SetActive(false);
        }

        internal void Arrive()
        {
            // A retry can start in the middle of a deployment. Never capture a partially deployed scale.
            ladder.gameObject.SetActive(false);
            ladder.localScale = fullScale;
            StowLadder(false);
            if (spotlight) spotlight.enabled = false;
            aircraft.SetPositionAndRotation(approach.position, approach.rotation);
            aircraft.gameObject.SetActive(true);
            if (sound) sound.Arrive();
        }

        internal void Show(RescuePhase phase, float progress, float delta)
        {
            if (phase == RescuePhase.Approach)
            {
                // Brake into the hover without a position jump at the phase boundary.
                float t = 1f - (1f - progress) * (1f - progress);
                Vector3 a = approach.position, b = hover.position;
                Vector3 position = bend
                    ? Vector3.Lerp(Vector3.Lerp(a, bend.position, t), Vector3.Lerp(bend.position, b, t), t)
                    : Vector3.Lerp(a, b, t);
                aircraft.SetPositionAndRotation(position, Quaternion.Slerp(approach.rotation, hover.rotation, t));
                if (spotlight)
                {
                    spotlight.enabled = true;
                    spotlight.intensity = intensity * Mathf.SmoothStep(0f, 1f, progress * 3f);
                }
            }
            if (spotlight && target)
            {
                Vector3 direction = target.position - spotlight.transform.position;
                if (direction.sqrMagnitude > 0.001f) spotlight.transform.forward = direction;
            }
            if (mainRotor) mainRotor.Rotate(mainAxis, 6f * mainRpm * delta, Space.Self);
            if (tailRotor) tailRotor.Rotate(tailAxis, 6f * tailRpm * delta, Space.Self);
            if (phase == RescuePhase.Deploying)
            {
                Vector3 scale = fullScale;
                scale.y *= Mathf.SmoothStep(0.001f, 1f, progress);
                ladder.localScale = scale;
                if (!ladder.gameObject.activeSelf) ladder.gameObject.SetActive(true);
            }
            if (phase == RescuePhase.Pullback && Departs) Depart(progress);
            if (sound && phase == RescuePhase.Pullback) sound.FadeOut(Departs ? Mathf.InverseLerp(0.45f, 1f, progress) : progress);
        }

        /// <summary>Both are aboard and the picture is black: the ladder is in before it can be seen again.</summary>
        internal void StowLadder(bool stowed)
        {
            foreach (Renderer part in ladder.GetComponentsInChildren<Renderer>(true)) part.forceRenderingOff = stowed;
        }

        internal void Board()
        {
            if (sound) sound.Board();
        }

        internal void RestoreHover()
        {
            aircraft.SetPositionAndRotation(hover.position, hover.rotation);
            ladder.localScale = fullScale;
            StowLadder(false);
            if (sound) sound.FadeOut(0f);
        }

        internal void StopFlight(bool keepPose)
        {
            if (sound) sound.StopPlayback();
            if (!keepPose && aircraft) aircraft.gameObject.SetActive(false);
        }
    }
}
