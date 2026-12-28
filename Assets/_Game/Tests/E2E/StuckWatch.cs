#if DEVELOPMENT_BUILD && !UNITY_EDITOR
using System;
using System.Collections;
using System.Linq;
using TheLastSignal.AI;
using TheLastSignal.Game;
using TheLastSignal.Player;
using UnityEngine;

namespace TheLastSignal.Tests.E2E
{
    /// <summary>
    /// Only with <c>-tlsStuckWatch</c>: writes into the log what stands around a player who has not moved for five real seconds
    /// between two open chapters. It changes nothing and judges nothing.
    /// </summary>
    public sealed class StuckWatch : MonoBehaviour
    {
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Launch()
        {
            if (Array.IndexOf(Environment.GetCommandLineArgs(), "-tlsStuckWatch") < 0) return;
            var host = new GameObject(nameof(StuckWatch));
            DontDestroyOnLoad(host);
            host.AddComponent<StuckWatch>();
        }

        private IEnumerator Start()
        {
            Vector3 last = Vector3.zero;
            float since = Time.realtimeSinceStartup;
            int told = 0;
            while (true)
            {
                yield return new WaitForSecondsRealtime(0.25f);
                var player = FindFirstObjectByType<PlayerMotor>();
                if (!player || !ChapterStreamer.IsStreaming || (player.transform.position - last).sqrMagnitude > 0.04f)
                {
                    if (player) last = player.transform.position;
                    since = Time.realtimeSinceStartup;
                    told = 0;
                    continue;
                }
                if (Time.realtimeSinceStartup - since < 5f * (told + 1) || told >= 3) continue;
                told++;
                string near = string.Join("\n", Physics.OverlapSphere(last + Vector3.up, 1.6f, ~0, QueryTriggerInteraction.Ignore)
                    .Select(c => $"  {c.gameObject.scene.name} {PathOf(c.transform)} {c.GetType().Name} centre {c.bounds.center:F2} size {c.bounds.size:F2} layer {LayerMask.LayerToName(c.gameObject.layer)}"));
                string people = string.Join("\n", FindObjectsByType<NpcBrain>(FindObjectsSortMode.None).Where(n => (n.transform.position - last).magnitude < 8f)
                    .Select(n => $"  {n.name} of {n.gameObject.scene.name} at {n.transform.position:F2} dead {n.IsDead}"));
                Debug.Log($"[STUCK] {ChapterStreamer.Current} player {last:F2} looks {player.transform.eulerAngles.y:F0}\naround:\n{near}\nenemies:\n{people}");
            }
        }

        private static string PathOf(Transform t) => t.parent ? PathOf(t.parent) + "/" + t.name : t.name;
    }
}
#endif
