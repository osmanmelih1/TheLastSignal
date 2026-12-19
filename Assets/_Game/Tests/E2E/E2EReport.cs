#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace TheLastSignal.Tests.E2E
{
    /// <summary>
    /// How a test step touched the game. Real: ordinary gameplay (physics, AI, triggers, raycasts) with no help.
    /// VirtualAction observes the bound Player action and VirtualKey observes a direct device read.
    /// InputBypass: the bot supplied the input a player would (move/look/interact/fire/kit) through the
    /// component the device action would reach. ApiProbe: a direct call to check a rule (for example a locked door).
    /// Artificial: help a player could not get (teleport, forced interaction); every use is listed in the report.
    /// </summary>
    public enum E2EEvidence { Real, VirtualAction, VirtualKey, InputBypass, ApiProbe, Artificial }

    /// <summary>Collects check results and interventions of one automated run and writes them as plain text.</summary>
    public sealed class E2EReport
    {
        private readonly StringBuilder text = new();
        private readonly Dictionary<string, int> interventions = new();

        public int Passed { get; private set; }
        public int Failed { get; private set; }
        public int Issues { get; private set; }
        public int ArtificialCount { get; private set; }
        public string Text => text.ToString();

        public void Pass(string check, string detail = "") => Add("PASS", check, detail, () => Passed++);
        public void Fail(string check, string detail = "") => Add("FAIL", check, detail, () => Failed++);
        /// <summary>A problem worth fixing that does not stop the run, such as an aim fallback.</summary>
        public void Issue(string check, string detail = "") => Add("ISSUE", check, detail, () => Issues++);
        public void Info(string message) => Add("INFO", message, "", null);

        public void Check(bool condition, string check, string detail = "", E2EEvidence evidence = E2EEvidence.Real)
        {
            check = $"[{evidence}] {check}";
            if (condition) Pass(check, detail);
            else Fail(check, detail);
        }

        /// <summary>Counts one intervention. Artificial ones are also written as a line.</summary>
        public void Intervention(E2EEvidence kind, string what)
        {
            string key = kind + ": " + what;
            interventions.TryGetValue(key, out int count);
            interventions[key] = count + 1;
            if (kind == E2EEvidence.Artificial)
            {
                ArtificialCount++;
                Add("ARTIFICIAL", what, "", null);
            }
        }

        public bool Success => Passed > 0 && Failed == 0 && Issues == 0 && ArtificialCount == 0;

        public string Summary =>
            $"{(Success ? "PASS" : "FAIL")}: {Passed} passed, {Failed} failed, {Issues} issues, {ArtificialCount} artificial interventions";

        public string Build()
        {
            var output = new StringBuilder();
            output.AppendLine("THE LAST SIGNAL automated end-to-end report");
            output.AppendLine(Summary);
            output.AppendLine();
            output.AppendLine("Interventions (kind: what = count):");
            foreach (KeyValuePair<string, int> pair in interventions)
                output.AppendLine($"  {pair.Key} = {pair.Value}");
            output.AppendLine();
            output.Append(text);
            return output.ToString();
        }

        public void WriteTo(string path)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path)));
            File.WriteAllText(path, Build());
        }

        private void Add(string kind, string check, string detail, System.Action count)
        {
            count?.Invoke();
            string line = $"[{Time.time,7:F1}s {SceneManager.GetActiveScene().name}] {kind} {check}" +
                          (string.IsNullOrEmpty(detail) ? "" : " - " + detail);
            text.AppendLine(line);
            Debug.Log("[E2E] " + line);
        }
    }

    /// <summary>Outcome of one bot action, filled in by a coroutine.</summary>
    public sealed class E2EResult
    {
        public bool Ok;
        public string Reason = "";

        public E2EResult Reset()
        {
            Ok = false;
            Reason = "";
            return this;
        }
    }
}
#endif
