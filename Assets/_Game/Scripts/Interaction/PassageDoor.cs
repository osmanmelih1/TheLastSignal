using System;
using UnityEngine;

namespace TheLastSignal.Interaction
{
    /// <summary>
    /// A solid sliding door in a doorway shared by two chapters. Its panels are real obstacles in every position, so
    /// what the player sees and what blocks them always match. The object stands on the floor in the middle of the
    /// doorway and its forward axis is the walking direction. Place the panels at their closed pose.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class PassageDoor : MonoBehaviour
    {
        [Serializable]
        private struct Panel
        {
            public Transform part;
            [Tooltip("Local offset from the closed to the open pose.")]
            public Vector3 openOffset;
        }

        [SerializeField] private Panel[] panels = Array.Empty<Panel>();
        [SerializeField, Min(0.05f)] private float seconds = 0.7f;

        private Vector3[] closed;
        private float position, target;

        public bool IsOpen => position >= 1f;
        public bool IsClosed => position <= 0f;
        /// <summary>Raised with true when the door starts to open and with false when it starts to close.</summary>
        public static event Action<PassageDoor, bool> Moved;

        private void Awake() => Capture();

        private void Capture()
        {
            if (closed != null)
                return;
            closed = new Vector3[panels.Length];
            for (int i = 0; i < panels.Length; i++)
                if (panels[i].part)
                    closed[i] = panels[i].part.localPosition;
        }

        public void Open(bool instantly = false) => Move(1f, instantly);
        public void Close(bool instantly = false) => Move(0f, instantly);

        private void Move(float to, bool instantly)
        {
            Capture();
            bool changed = !Mathf.Approximately(target, to);
            target = to;
            if (instantly)
            {
                position = to;
                Pose();
            }
            else if (changed)
                Moved?.Invoke(this, to > 0.5f);
        }

        private void Update()
        {
            if (position == target) // exactly: a hair below 1 would count as not open
                return;
            position = Mathf.MoveTowards(position, target, Time.deltaTime / seconds);
            Pose();
        }

        private void Pose()
        {
            float t = Mathf.SmoothStep(0f, 1f, position);
            for (int i = 0; i < panels.Length; i++)
                if (panels[i].part)
                    panels[i].part.localPosition = closed[i] + panels[i].openOffset * t;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetOnPlay() => Moved = null;
    }
}
