using TheLastSignal.Game;
using TheLastSignal.Player;
using TheLastSignal.UI;
using UnityEngine;
using UnityEngine.UI;

namespace TheLastSignal.Interaction
{
    /// <summary>Standalone roof trigger. Entry alone does nothing. Interactor supplies reach, aim and LOS.</summary>
    [DisallowMultipleComponent, RequireComponent(typeof(BoxCollider))]
    public sealed class RescuePoint : MonoBehaviour, IInteractable
    {
        [SerializeField, Min(0.25f)] private float boardingRadius = 2.5f;
        [SerializeField] private string prompt = "Climb rescue ladder";

        private RescueFinale finale;
        private BoxCollider trigger;
        private Text marker;
        private Transform player;
        private Camera view;
        private int lastDistance = -1;
        private string lastDirection;

        private bool InReach => player && (player.position - transform.position).sqrMagnitude <= boardingRadius * boardingRadius;
        public string Prompt => isActiveAndEnabled && finale && finale.CanBoard && InReach ? prompt : string.Empty;
        internal bool IsConfigured => enabled && (!transform.parent || transform.parent.gameObject.activeInHierarchy) &&
            (trigger || TryGetComponent(out trigger)) && trigger.enabled && trigger.isTrigger;
        internal bool IsOpenFor(RescueFinale owner) => isActiveAndEnabled && finale == owner && marker && player && view;

        internal void Open(RescueFinale owner, Transform survivor, Camera camera, SandboxHud hud)
        {
            if (marker) return;
            lastDirection = null;
            lastDistance = -1;
            finale = owner;
            player = survivor;
            view = camera;
            marker = UiTheme.Label("Evacuation", hud.transform, "", 24, TextAnchor.MiddleCenter,
                UiTheme.Accent, FontStyle.Bold);
            marker.gameObject.AddComponent<Shadow>().effectDistance = new Vector2(2f, -2f);
            gameObject.SetActive(true);
            LateUpdate();
        }

        public bool TryInteract(Inventory inventory) =>
            isActiveAndEnabled && finale && inventory && inventory.transform == player && InReach && finale.TryBoard(this);

        private void LateUpdate()
        {
            if (!marker || !view || !player) return;
            Vector3 point = view.WorldToViewportPoint(transform.position + Vector3.up * 2.6f);
            if (point.z <= 0f)
            {
                point.x = point.x > 0.5f ? 0f : 1f;
                point.y = 0.5f;
            }
            string direction = point.x < 0.08f ? "<  EVAC" : point.x > 0.92f ? "EVAC  >" : "EVAC";
            int distance = Mathf.CeilToInt(Vector3.Distance(player.position, transform.position));
            if (distance != lastDistance || lastDirection != direction)
            {
                marker.text = $"{direction}   {distance} m";
                lastDistance = distance;
                lastDirection = direction;
            }
            Vector2 anchor = new(Mathf.Clamp(point.x, 0.1f, 0.9f), Mathf.Clamp(point.y, 0.22f, 0.78f));
            UiTheme.Place(marker.rectTransform, anchor, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(210f, 40f));
        }

        internal void Close()
        {
            ClearMarker();
            gameObject.SetActive(false);
        }

        private void OnDisable() => ClearMarker();

        private void ClearMarker()
        {
            finale = null;
            player = null;
            view = null;
            if (!marker) return;
            marker.gameObject.SetActive(false);
            Destroy(marker.gameObject);
            marker = null;
        }
    }
}
