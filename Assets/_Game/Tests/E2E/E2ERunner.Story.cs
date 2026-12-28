#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using TheLastSignal.Audio;
using TheLastSignal.Cinematics;
using TheLastSignal.Companion;
using TheLastSignal.Config;
using TheLastSignal.Game;
using TheLastSignal.Interaction;
using TheLastSignal.Player;
using TheLastSignal.Story;
using TheLastSignal.UI;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace TheLastSignal.Tests.E2E
{
    /// <summary>
    /// TLS-FINAL-OVERNIGHT-PRODUCTION-01. "opening": the 25 seconds of a new game, their second for every line, the hand-over
    /// to the player and what is left afterwards. "opening-skip": X at every critical moment, restart, menu. "story": the
    /// earlier subtitle talk stays silent, the caption settings and the rules between speakers.
    /// "rescue-ladder": both climb the real ladder one after the other, walk to their seats and sit; cancel, pause, the last
    /// 20 seconds, and a ladder that does not fit.
    /// </summary>
    public sealed partial class E2ERunner
    {
        private OpeningCinematic Opening => OpeningCinematic.Instance;

        /// <summary>The way of the menu button, up to the first picture.</summary>
        private IEnumerator OpeningStart()
        {
            ChapterCarryOver.Clear();
            while (SceneFlow.IsTransitioning) yield return null;
            SceneFlow.NewGame();
            yield return WaitForScene(SceneFlow.FirstChapter);
            yield return OpeningRuns();
        }

        private IEnumerator OpeningRuns()
        {
            yield return WaitReal(() => Opening && Opening.Now == OpeningCinematic.Part.Playing, 20f);
            if (!Opening || Opening.Now != OpeningCinematic.Part.Playing) { Abort("the opening plays", Opening ? Opening.Now.ToString() : "none"); yield break; }
            if (!bot.Bind()) { Abort("player present", "ForgottenCity"); yield break; }
            bot.CombatEnabled = bot.UseKits = false;
        }

        /// <summary>For scenarios that begin at the menu and are about something else.</summary>
        private IEnumerator PassOpening()
        {
            yield return WaitReal(() => Opening && Opening.Now is OpeningCinematic.Part.Playing or OpeningCinematic.Part.Off && !OpeningCinematic.Wanted, 20f);
            if (Opening && Opening.Now == OpeningCinematic.Part.Playing) yield return Press(Key.X);
            yield return WaitSeconds(1.2f);
        }

        private static bool Overlap(RectTransform a, RectTransform b)
        {
            static Rect On(RectTransform r) { var c = new Vector3[4]; r.GetWorldCorners(c); return Rect.MinMaxRect(c[0].x, c[0].y, c[2].x, c[2].y); }
            return On(a).Overlaps(On(b));
        }

        private static readonly (string id, float from, float to)[] OpeningLines =
        {
            ("OPC_R1", 4.35f, 7.40f), ("OPC_R2", 7.62f, 8.13f), ("OPC_R3", 8.35f, 9.80f), ("OPC_01", 10.00f, 0f), ("OPC_02", 12.35f, 0f), ("OPC_03", 14.565f, 0f)
        };

        private int Leftovers(out string what)
        {
            var left = new List<string>();
            foreach (string name in new[] { "Cinematic look", "Cinematic score", "Sky fill", "Face fill" }) if (GameObject.Find(name)) left.Add(name);
            foreach (string name in new[] { "TLS_Duru_NotebookOpen", "TLS_Duru_NotebookClosed" }) if (Her && Her.Part(name) is { } book && book.gameObject.activeSelf) left.Add(name);
            Transform grip = Her ? Her.Part("NotebookGrip") : null;
            if (grip && (Vector3.Distance(grip.localPosition, CinematicStage.GripPlace) > 0.0005f || Quaternion.Angle(grip.localRotation, CinematicStage.GripTurn) > 0.1f)) left.Add("NotebookGrip");
            if (HerModel is { } model)
            {
                int face = model.GetLayerIndex("Face"), lips = model.GetLayerIndex("Lips");
                if (!model.GetCurrentAnimatorStateInfo(lips).IsName("Lip_Silent")) left.Add("lips");
                if (model.GetCurrentAnimatorStateInfo(face).IsName("Face_OPC_Performance")) left.Add("face");
            }
            what = string.Join(", ", left);
            return left.Count;
        }

        private bool InPlayersHands(out string why)
        {
            var session = FindFirstObjectByType<GameSession>();
            GameObject p = bot.Player;
            var bad = new List<string>();
            if (!session.IsPlaying) bad.Add(session.State.ToString());
            if (!p.GetComponent<PlayerActions>().enabled || !p.GetComponent<Interactor>().enabled || !p.GetComponent<CharacterController>().enabled || !bot.Health.enabled) bad.Add("controls");
            if (!bot.Camera.HasControl || !bot.Camera.GameplayInputReady) bad.Add("view");
            if (!Camera.main.GetComponent<Unity.Cinemachine.CinemachineBrain>().enabled) bad.Add("brain");
            if (Her.State == CompanionState.Cinematic) bad.Add("Morgan held");
            if (!FindFirstObjectByType<SandboxHud>().GetComponent<Canvas>().enabled) bad.Add("hud");
            if (Time.timeScale != 1f) bad.Add("time");
            why = string.Join(", ", bad);
            return bad.Count == 0;
        }

        /// <summary>Scenario "opening": a whole watch, then the first seconds of play.</summary>
        private IEnumerator OpeningScenario()
        {
            report.Info($"=== scenario opening at {Screen.width}x{Screen.height}");
            bool wasOn = DialogueOutput.Subtitles.Enabled, wasEnglish = DialogueOutput.Subtitles.English;
            DialogueOutput.Subtitles.Set(true); DialogueOutput.Subtitles.SetEnglish(false);
            yield return OpeningStart();
            if (aborted) yield break;
            OpeningCinematic film = Opening; CinematicStage stage = film.Stage; CinematicScore score = stage.Score;
            report.Check(score.Missing.Count == 0, "every sound of the opening is there", string.Join(" ", score.Missing));
            report.Check(!FindObjectsByType<OpeningDialogue>(FindObjectsSortMode.None).Any(d => d.enabled || d.IsRunning), "the earlier talk stays silent");
            var seen = new List<(string id, float at, float to, string text)>(); var late = new List<string>(); int lipless = 0, spoken = 0, armed = 0, floating = 0, frames = 0, books = 0, wrongFace = 0, dirty = 0, wide = 0;
            float tonyJump = 0f, morganJump = 0f; string shot = null; Vector3 t0 = default, m0 = default; Animator tony = bot.Player.GetComponentInChildren<Animator>(), morgan = HerModel;
            int face = morgan.GetLayerIndex("Face"), lips = morgan.GetLayerIndex("Lips"); var shots = new List<string>();
            var pictures = new Queue<float>(new[] { 1.5f, 5f, 6.6f, 9f, 11f, 13.4f, 15.3f, 17.2f, 19f, 20.8f, 22.4f, 23.6f, 24.6f });
            bool paused = false, held = true; Pose seenLast = default; float realStart = Time.unscaledTime;
            while (film.Now == OpeningCinematic.Part.Playing)
            {
                yield return new WaitForEndOfFrame();
                if (film.Now != OpeningCinematic.Part.Playing) break;
                float s = film.Second; frames++;
                string line = score.LineNow;
                if (line != null && (seen.Count == 0 || seen[^1].id != line)) seen.Add((line, s, s, score.Caption ? score.Caption.text : ""));
                else if (line != null) seen[^1] = (seen[^1].id, seen[^1].at, s, seen[^1].text);
                if (score.Caption && (score.Caption.text.Split('\n').Length > 2 || score.Caption.preferredWidth > ((RectTransform)score.Caption.transform.parent).rect.width)) wide++;
                if (score.Lips(s, out string mouth, out float since) && since > 0.04f)
                {
                    spoken++;
                    AnimatorStateInfo now = morgan.GetCurrentAnimatorStateInfo(lips);
                    if (!now.IsName(mouth) || Mathf.Abs(now.normalizedTime * now.length - since) > 0.06f && now.normalizedTime < 1f) lipless++;
                }
                if (s > 0.1f && !morgan.GetCurrentAnimatorStateInfo(face).IsName("Face_OPC_Performance")) wrongFace++;
                InHand(null, out int[] inHands); foreach (int n in inHands) if (n > 0) { armed++; break; }
                if (Her.Part("TLS_Duru_NotebookOpen").gameObject.activeSelf || Her.Part("TLS_Duru_NotebookClosed").gameObject.activeSelf) books++;
                if (Mathf.Abs(bot.Position.y - FloorUnder(bot.Position)) > 0.03f || Mathf.Abs(Her.transform.position.y - FloorUnder(Her.transform.position)) > 0.03f) floating++;
                if (stage.Shot != shot) { shot = stage.Shot; shots.Add($"{shot}@{s:F2}"); }
                else { tonyJump = Mathf.Max(tonyJump, Vector3.Distance(bot.Position, t0) / Time.deltaTime); morganJump = Mathf.Max(morganJump, Vector3.Distance(Her.transform.position, m0) / Time.deltaTime); }
                t0 = bot.Position; m0 = Her.transform.position; seenLast = new(Camera.main.transform.position, Camera.main.transform.rotation);
                if (GameObject.Find("TitleCard")) dirty++;
                if (pictures.Count > 0 && s >= pictures.Peek()) { yield return Picture($"opening-{pictures.Dequeue():00.0}"); t0 = bot.Position; m0 = Her.transform.position; }
                if (!paused && s > 11.5f)
                {
                    paused = true;
                    yield return input.Tap(Key.Escape); yield return WaitFrames(2);
                    float still = film.Second; Pose at = new(Camera.main.transform.position, Camera.main.transform.rotation); bool hid = !score.Caption || !score.Caption.enabled;
                    float real = Time.unscaledTime; while (Time.unscaledTime - real < 1f) yield return null;
                    held = still == film.Second && at.position == Camera.main.transform.position && hid && AudioListener.pause && FindFirstObjectByType<GameSession>().State == GameState.Paused;
                    yield return input.Tap(Key.Escape); yield return WaitFrames(2); t0 = bot.Position; m0 = Her.transform.position;
                }
            }
            float end = film.Second;
            report.Info("shots " + string.Join(" ", shots));
            report.Info("lines " + string.Join(" ", seen.Select(x => $"{x.id}@{x.at:F2}-{x.to:F2}")));
            foreach (var (id, from, _) in OpeningLines) if (!seen.Any(x => x.id == id && x.at >= from - 0.01f && x.at <= from + 0.06f)) late.Add(id);
            report.Check(seen.Count == 10 && late.Count == 0 && seen[0].text.StartsWith("Telsiz:") && seen.Any(x => x.text.StartsWith("Morgan:")) && seen.Any(x => x.text.StartsWith("Tony:")), "ten lines, each at its second and with its speaker", $"{seen.Count} lines, late [{string.Join(" ", late)}], last ends {seen[^1].to:F2}");
            report.Check(Mathf.Abs(seen[^1].to - 23.4f) < 0.06f, "the last subtitle leaves at 23.40", $"{seen[^1].to:F2}");
            report.Check(shots.Count == 12 && end >= 25f && end < 25.05f, "twelve shots, control at 25.00", $"{shots.Count} shots, {end:F3} s");
            report.Check(score.Voices == 7 && spoken > 100 && lipless <= 3, "seven recordings, lips start with the voice", $"{score.Voices} voices, lips off in {lipless} of {spoken} frames");
            report.Check(wide == 0, "subtitles fit in two lines"); report.Check(wrongFace == 0, "one uninterrupted face performance", $"{wrongFace} frames");
            report.Check(armed == 0 && books > 100, "nothing in Tony's hands, the notebook in Morgan's", $"armed {armed}, notebook {books} of {frames} frames");
            report.Check(floating == 0 && tonyJump < 2.2f && morganJump < 2.2f, "both stay on the ground and nobody jumps within a shot", $"{floating} frames off the ground, Tony {tonyJump:F2} m/s, Morgan {morganJump:F2} m/s");
            report.Check(held && dirty == 0, "pause holds picture, clock and text");
            Vector3 e = film.HandoverError;
            report.Check(e.x < 0.02f && e.y < 0.3f && e.z < 0.3f, "the player's camera stands where the last picture was taken", $"{e.x * 100f:F1} cm, {e.y:F2} degrees, lens {e.z:F2}");

            // the hand-over: no cut in the camera, he walks out, she follows
            Vector3 his = bot.Position, hers = Her.transform.position, camera = seenLast.position; float fastest = 0f, turned = 0f, rest = -1f, from0 = Time.time; int unseen = 0; bool ready = false, picture = false; Quaternion turn = seenLast.rotation; Vector3 lastHis = his, lastHers = hers; float herJump = 0f;
            Vector2 Flat(Vector3 v) => new(v.x, v.z);
            report.Check(Vector2.Distance(Flat(his), new Vector2(-91.979f, -277.360f)) < 0.05f && Vector2.Distance(Flat(hers), new Vector2(-91.645f, -278.330f)) < 0.05f, "both at the places of the last picture", $"Tony {his:F3}, Morgan {hers:F3}");
            for (float t = 0f; t < 3f; t += Time.deltaTime)
            {
                yield return new WaitForEndOfFrame();
                float dt = Time.deltaTime; Transform v = Camera.main.transform;
                fastest = Mathf.Max(fastest, Vector3.Distance(v.position, camera) / dt); turned = Mathf.Max(turned, Quaternion.Angle(v.rotation, turn) / dt); camera = v.position; turn = v.rotation;
                herJump = Mathf.Max(herJump, Vector3.Distance(Her.transform.position, lastHers) / dt); lastHers = Her.transform.position;
                float pace = Vector3.ProjectOnPlane(bot.Position - lastHis, Vector3.up).magnitude / dt; lastHis = bot.Position;
                if (rest < 0f && pace < 0.02f) rest = Time.time - from0;
                if (Her.InLens) unseen++;
                if (!ready) { ready = InPlayersHands(out string why); if (!ready && t > 0.1f) { report.Info("not ready: " + why); } }
                if (!picture && t > 0.1f) { picture = true; yield return Picture("opening-handover"); camera = v.position; turn = v.rotation; lastHis = bot.Position; lastHers = Her.transform.position; }
            }
            report.Check(ready && InPlayersHands(out string left), "the player has everything back", InPlayersHands(out left) ? "" : left);
            report.Check(fastest < 2.5f && turned < 12f, "no jump of the camera at the change", $"{fastest:F2} m/s, {turned:F1} degrees/s");
            report.Check(rest > 0.25f && rest < 0.6f && Vector3.ProjectOnPlane(bot.Position - his, Vector3.up).magnitude is > 0.15f and < 0.4f, "he walks out and stands still by himself", $"after {rest:F2} s, {Vector3.ProjectOnPlane(bot.Position - his, Vector3.up).magnitude:F2} m");
            report.Check(unseen == 0, "Morgan stays in the picture", $"{unseen} frames without her");
            report.Check(herJump < 6f && Her.State != CompanionState.Cinematic, "she goes on without a jump", $"{herJump:F1} m/s, {Her.State}");
            float yaw = bot.Camera.Yaw; Vector3 stood = bot.Position; Vector2? scripted = bot.Motor.ScriptedMove; bot.Motor.ScriptedMove = null;
            input.Hold(Key.W); yield return WaitSeconds(0.6f); input.Hold(); bot.Motor.ScriptedMove = scripted;
            report.Check(Vector3.Distance(stood, bot.Position) > 0.4f, "W walks", $"{Vector3.Distance(stood, bot.Position):F2} m", E2EEvidence.VirtualKey);
            input.MoveMouse(new Vector2(60f, 0f), true); yield return WaitFrames(8); input.MoveMouse(Vector2.zero); yield return WaitFrames(2);
            report.Check(Mathf.Abs(Mathf.DeltaAngle(yaw, bot.Camera.Yaw)) > 1f, "the mouse turns the view", $"{Mathf.DeltaAngle(yaw, bot.Camera.Yaw):F1} degrees", E2EEvidence.VirtualKey);
            AudioSource music = score ? score.GetComponents<AudioSource>().FirstOrDefault(a => a.clip && a.clip.name == "MUS_OPC_Opening") : null; float ran = Time.unscaledTime - realStart;
            if (ran < 38f) report.Check(music && music.isPlaying && music.volume > 0.02f, "the music goes on into the game", music ? $"at {music.time:F1} of 40 s after {ran:F1} s of real time" : $"no source after {ran:F1} s");
            else report.Info($"the music ended in real time already ({ran:F1} s): judged in opening-live");
            float deadline = Time.unscaledTime + 45f;
            while (film.Now != OpeningCinematic.Part.Off && Time.unscaledTime < deadline) { KeepAlive(); yield return null; }
            yield return WaitFrames(3);
            report.Check(film.Now == OpeningCinematic.Part.Off && Leftovers(out string rest1) == 0, "nothing of it is left after the music", Leftovers(out rest1) == 0 ? "" : rest1);

            // a restart from here begins with the game, not with the film
            var session = FindFirstObjectByType<GameSession>(); int loads = sceneLoads; session.Restart();
            for (int i = 0; i < 1200 && sceneLoads == loads; i++) yield return null;
            yield return WaitSeconds(2f);
            bot.Bind();
            report.Check(Opening && Opening.Now == OpeningCinematic.Part.Off && !OpeningCinematic.Wanted && InPlayersHands(out string after), "a restart later on does not play it again", InPlayersHands(out after) ? "" : after);
            DialogueOutput.Subtitles.Set(wasOn); DialogueOutput.Subtitles.SetEnglish(wasEnglish);
        }

        /// <summary>
        /// Scenario "opening-live": the same on the real clock, without a fixed frame time. The sounds run at their own speed
        /// here, so this is where voice and picture are compared, and where the frame rate is measured.
        /// </summary>
        private IEnumerator OpeningLiveScenario()
        {
            report.Info($"=== scenario opening-live at {Screen.width}x{Screen.height}, quality {QualitySettings.names[QualitySettings.GetQualityLevel()]}, {SystemInfo.graphicsDeviceName}");
            int vsync = QualitySettings.vSyncCount, limit = Application.targetFrameRate; float capture = Time.captureDeltaTime;
            var log = new FrameLog(); var ticker = gameObject.AddComponent<FrameTicker>(); bool counting = false; float skip = 0f;
            ticker.Tick = () => { if (counting && (skip -= Time.unscaledDeltaTime) <= 0f) log.Add(); };
            try
            {
                yield return OpeningStart();
                if (aborted) yield break;
                QualitySettings.vSyncCount = 0; Application.targetFrameRate = -1; Time.captureDeltaTime = 0f;
                OpeningCinematic film = Opening; CinematicScore score = film.Stage.Score; float began = Time.unscaledTime, first = film.Second, worst = 0f, musicOff = 0f, calm = 0f, world = 0f; int heard = 0; string worstAt = "";
                AudioDirector director = Sound; skip = 0.5f; counting = true;
                AudioSource Track(string clip) => score ? score.GetComponents<AudioSource>().FirstOrDefault(s => s.clip && s.clip.name == clip) : null;
                while (film.Now == OpeningCinematic.Part.Playing)
                {
                    yield return null;
                    float s = film.Second;
                    foreach (AudioSource source in score.GetComponents<AudioSource>())
                        if (source.isPlaying && source.clip.name.StartsWith("OPC_") && score.Lips(s, out string mouth, out float since) && mouth.EndsWith(source.clip.name) && since > 0.15f)
                        {
                            heard++; float gap = Mathf.Abs(source.time - since);
                            if (gap > worst) { worst = gap; worstAt = source.clip.name; }
                        }
                    if (s > 1f && Track("MUS_OPC_Opening") is { isPlaying: true } track) musicOff = Mathf.Max(musicOff, Mathf.Abs(track.time - s));
                    if (s > 3f) { calm = Mathf.Max(calm, director.CalmVolume); world = Mathf.Max(world, director.AmbienceVolume); }
                }
                counting = false;
                float real = Time.unscaledTime - began + first;
                report.Info(log.Report("opening, 25 seconds"));
                report.Check(Mathf.Abs(real - film.Second) < 0.35f, "25 seconds last 25 seconds", $"{real:F2} s of real time for {film.Second:F2} s");
                report.Check(heard > 60 && worst < 0.08f, "voice and lips stay together", $"{worst * 1000f:F0} ms at most ({worstAt}) in {heard} frames");
                report.Check(musicOff < 0.2f && calm < 0.02f && world < 0.02f, "music in step, music and air of the chapter silent below it", $"{musicOff * 1000f:F0} ms, calm {calm:F2}, air {world:F2}");
                AudioSource music = Track("MUS_OPC_Opening"), forest = Track("SFX_OPC_Forest"); log.Clear(); skip = 0.3f; counting = true;
                float gap2 = 0f, levelAt26 = 0f, airAt36 = 0f; bool forestAt30 = false, over = false;
                while (Time.unscaledTime - began < 46f)
                {
                    yield return null; KeepAlive();
                    float s = Time.unscaledTime - began + first;
                    if (s < 27f && music) { levelAt26 = music.isPlaying ? music.volume : 0f; }
                    if (s is > 29.5f and < 30.5f) forestAt30 = forest && forest.isPlaying;
                    if (s is > 26f and < 39f && music) gap2 = Mathf.Max(gap2, Mathf.Abs(music.time - s));
                    if (s > 36f && s < 37f) airAt36 = director.AmbienceVolume;
                    if (s > 31f && counting) { counting = false; report.Info(log.Report("first six seconds of play")); }
                    over |= s > 40.5f && !GameObject.Find("Cinematic score");
                }
                report.Check(levelAt26 > 0.05f && forestAt30 && airAt36 > 0.02f, "music and forest go on into the game, the chapter's air comes back", $"music {levelAt26:F2} at 26 s, forest at 30 s {forestAt30}, air {airAt36:F2} at 36 s, music off by {gap2 * 1000f:F0} ms");
                report.Check(over && film.Now == OpeningCinematic.Part.Off && director.CalmVolume > 0.02f, "the music ends at 40 s and the chapter's own takes over", $"{film.Now}, calm {director.CalmVolume:F2}");
            }
            finally
            {
                QualitySettings.vSyncCount = vsync; Application.targetFrameRate = limit; Time.captureDeltaTime = capture;
                Destroy(ticker);
            }
        }

        /// <summary>
        /// Scenario "still": Tony and Morgan at the edge of the last roof without interface, in every direction, as pictures
        /// for the main menu and the presentation. Judges nothing. "-tlsStill yaw" takes one direction in double size.
        /// </summary>
        private IEnumerator StillScenario()
        {
            report.Info("=== scenario still: pictures without interface");
            yield return CompanionStart("LastSignal");
            if (aborted) yield break;
            string[] args = Environment.GetCommandLineArgs(); int at = Array.IndexOf(args, "-tlsStill"); float one = at >= 0 ? float.Parse(args[at + 1], System.Globalization.CultureInfo.InvariantCulture) : -1f;
            foreach (Canvas canvas in FindObjectsByType<Canvas>(FindObjectsSortMode.None)) canvas.enabled = false;
            var hold = new PlayerHold(); Camera view = Camera.main;
            hold.Take(bot.Health, view.GetComponent<Unity.Cinemachine.CinemachineBrain>(), FindFirstObjectByType<SandboxHud>().GetComponent<Canvas>());
            Her.SetCinematic(true);
            foreach (float yaw in one >= 0f ? new[] { one } : Enumerable.Range(0, 8).Select(i => i * 45f))
            {
                Vector3 ahead = Quaternion.Euler(0f, yaw, 0f) * Vector3.forward, right = Vector3.Cross(Vector3.up, ahead), from = new(0f, 12f, 17f);
                UnityEngine.AI.NavMesh.SamplePosition(from, out UnityEngine.AI.NavMeshHit ground, 3f, -1);
                UnityEngine.AI.NavMesh.Raycast(ground.position, ground.position + ahead * 80f, out UnityEngine.AI.NavMeshHit edge, -1);
                Vector3 his = edge.position - ahead * 0.5f, hers = his + right * 0.95f;
                bot.Motor.PoseForShot(new Pose(his, Quaternion.LookRotation(ahead)));
                Her.MoveForShot(new Pose(hers, Quaternion.LookRotation(ahead - right * 0.15f)), false);
                yield return null;
                Her.MoveForShot(new Pose(hers, Quaternion.LookRotation(ahead - right * 0.15f)), false);
                yield return WaitSeconds(1.5f);
                Vector3 place = his - ahead * 4.2f - right * 1.5f + Vector3.up * 1.75f;
                view.transform.SetPositionAndRotation(place, Quaternion.LookRotation(his + right * 0.2f + ahead * 6f + Vector3.up * 2.1f - place));
                view.fieldOfView = 42f; view.nearClipPlane = 0.1f;
                yield return WaitFrames(30);
                var film = new RenderTexture(2560, 1440, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
                view.targetTexture = film;
                yield return WaitFrames(20); // the anti-aliasing over time settles at the new size
                yield return new WaitForEndOfFrame();
                RenderTexture.active = film; var picture = new Texture2D(2560, 1440, TextureFormat.RGB24, false);
                picture.ReadPixels(new Rect(0, 0, 2560, 1440), 0, 0); picture.Apply(); RenderTexture.active = null; view.targetTexture = null;
                File.WriteAllBytes(Path.Combine(PictureFolder, $"still-{yaw:000}.png"), picture.EncodeToPNG()); Destroy(picture); Destroy(film);
                report.Info($"yaw {yaw:0}: edge {edge.position:F1}, {Vector3.Distance(edge.position, from):F1} m from the middle");
            }
            report.Check(true, "pictures taken");
        }

        /// <summary>Scenario "opening-skip": X at the first frame, with the notebook, in a sentence and during the last walk.</summary>
        private IEnumerator OpeningSkipScenario()
        {
            report.Info("=== scenario opening-skip");
            bool wasEnglish = DialogueOutput.Subtitles.English;
            foreach (float when in new[] { 0f, 10.9f, 15f, 18.7f, 23.6f, 24.85f })
            {
                string label = $"skipped at {when:F2}";
                DialogueOutput.Subtitles.SetEnglish(when > 14f && when < 16f);
                yield return OpeningStart();
                if (aborted) yield break;
                while (Opening.Now == OpeningCinematic.Part.Playing && Opening.Second < when) yield return null;
                CinematicScore score = Opening.Stage.Score; string words = score.Caption ? score.Caption.text : "";
                if (when is 15f) report.Check(words.Length > 0 && !words.Any("ığşçİĞŞ".Contains), "English captions when they are chosen", words.Replace('\n', '|'));
                yield return input.Tap(Key.X);
                yield return null;
                bool now = InPlayersHands(out string why); float real = Time.unscaledTime;
                Vector2 At(Vector3 v) => new(v.x, v.z);
                float his = Vector2.Distance(At(bot.Position), new Vector2(-91.979f, -277.360f)), hers = Vector2.Distance(At(Her.transform.position), new Vector2(-91.645f, -278.330f));
                yield return WaitFrames(2);
                Transform view = Camera.main.transform; float cam = Vector3.Distance(view.position, new Vector3(-93.384f, 10.676f, -281.064f)), lens = Camera.main.fieldOfView;
                report.Check(Opening.WasSkipped && now, $"{label}: the player has control at once", why, E2EEvidence.VirtualKey);
                report.Check(his < 0.05f && hers < 0.25f && cam < 0.12f && Mathf.Abs(lens - 55f) < 0.5f, $"{label}: both and the camera at their places", $"Tony {his:F2} m, Morgan {hers:F2} m, camera {cam:F2} m, lens {lens:F1}");
                report.Check(!Her.InLens, $"{label}: Morgan is in the picture");
                report.Check(!score || !score.Caption, $"{label}: no caption is left");
                if (when is 10.9f) yield return Picture("opening-skipped");
                while (Time.unscaledTime - real < 0.6f) yield return null;
                bool silent = !GameObject.Find("Cinematic score");
                for (float t = 0f; t < 1.4f; t += Time.deltaTime) yield return null;
                report.Check(silent && Opening.Now == OpeningCinematic.Part.Off && Leftovers(out string left) == 0, $"{label}: sound, light and notebook are gone", $"silent {silent}, {Opening.Now}, {(Leftovers(out left) == 0 ? "clean" : left)}");
                yield return Back();
                if (aborted) yield break;
            }
            DialogueOutput.Subtitles.SetEnglish(wasEnglish);

            // restart in the middle: from the beginning; the menu in the middle: nothing stays
            yield return OpeningStart();
            if (aborted) yield break;
            while (Opening.Second < 6f) yield return null;
            int loads = sceneLoads; FindFirstObjectByType<GameSession>().Restart();
            for (int i = 0; i < 1200 && sceneLoads == loads; i++) yield return null;
            yield return WaitFrames(3);
            yield return OpeningRuns();
            if (aborted) yield break;
            report.Check(Opening.Second < 3f && FindObjectsByType<CinematicScore>(FindObjectsSortMode.None).Length == 1, "a restart in the middle begins it again, once", $"{Opening.Second:F1} s");
            while (Opening.Second < 5f) yield return null;
            yield return Back();
            report.Check(!GameObject.Find("Cinematic look") && !GameObject.Find("Cinematic score") && !OpeningCinematic.Wanted && Time.timeScale == 1f && !AudioListener.pause, "the menu in the middle leaves nothing behind");
        }

        private IEnumerator Back()
        {
            SceneFlow.ToMainMenu();
            yield return WaitForScene(SceneFlow.MainMenuScene);
            while (SceneFlow.IsTransitioning) yield return null;
            if (SceneManager.GetActiveScene().name != SceneFlow.MainMenuScene) Abort("back to the menu", SceneManager.GetActiveScene().name);
        }

        /// <summary>Scenario "story": a chapter opened directly has no film; settings and rules of everything spoken.</summary>
        private IEnumerator StoryScenario()
        {
            report.Info("=== scenario story: captions and speakers");
            ChapterCarryOver.Clear();
            yield return LoadScene("ForgottenCity");
            if (!bot.Bind()) { Abort("player present", "ForgottenCity"); yield break; }
            bot.CombatEnabled = bot.UseKits = false;
            yield return WaitSeconds(3f);
            report.Check(Opening && Opening.Now == OpeningCinematic.Part.Off && InPlayersHands(out _), "a chapter opened directly starts with the game");
            report.Check(!FindObjectsByType<OpeningDialogue>(FindObjectsSortMode.None).Any(d => d.enabled || d.IsRunning) && !GameObject.Find("Cinematic score"), "the earlier subtitle talk does not play");
            report.Check("ığşçöüİĞŞ“”".All(c => UiTheme.Font.HasCharacter(c)), "Turkish letters exist in the font");

            bool wasOn = DialogueOutput.Subtitles.Enabled, wasEnglish = DialogueOutput.Subtitles.English;
            DialogueOutput.Subtitles.Set(true); DialogueOutput.Subtitles.SetEnglish(false);
            yield return input.Tap(Key.Escape);
            yield return WaitFrames(5);
            SessionHud hud = FindFirstObjectByType<SessionHud>();
            hud.Settings.Open();
            yield return WaitFrames(5);
            Button toggle = hud.Settings.transform.Find("Rows/Subtitles").GetComponent<Button>();
            bool one = DialogueOutput.Subtitles.Enabled; toggle.onClick.Invoke();
            bool two = DialogueOutput.Subtitles.Enabled; string label = toggle.transform.Find("Value").GetComponent<Text>().text; int stored = PlayerPrefs.GetInt("TLS.Settings.SubtitlesTR", -1);
            yield return Picture("story-settings");
            toggle.onClick.Invoke();
            report.Check(one && !two && label.Contains("Off") && stored == 0 && DialogueOutput.Subtitles.Enabled, "the setting turns captions off and on and is stored", $"'{label}'");
            var language = hud.Settings.transform.Find("Rows/SubtitleLanguage")?.GetComponent<Button>();
            string turkish = language ? language.transform.Find("Value").GetComponent<Text>().text : "";
            if (language) language.onClick.Invoke();
            string english = language ? language.transform.Find("Value").GetComponent<Text>().text : ""; int kept = PlayerPrefs.GetInt("TLS.Settings.SubtitlesEN", -1); bool chosen = DialogueOutput.Subtitles.English;
            if (language) language.onClick.Invoke();
            report.Check(language && chosen && kept == 1 && !DialogueOutput.Subtitles.English && turkish != english, "the language of the captions can be chosen and is stored", $"'{turkish}' '{english}'");
            var back = (RectTransform)hud.Settings.BackButton.transform; var sheet = (RectTransform)hud.Settings.transform;
            Vector3[] corners = new Vector3[4], outer = new Vector3[4]; back.GetWorldCorners(corners); sheet.GetWorldCorners(outer);
            report.Check(corners[0].y > outer[0].y && outer[0].y >= 0f && outer[2].y <= Screen.height, "the settings fit the panel", $"back button {corners[0].y - outer[0].y:F0} px above the edge");
            hud.Settings.Close();
            DialogueOutput.Subtitles.Set(wasOn); DialogueOutput.Subtitles.SetEnglish(wasEnglish);
            yield return PolicyChecks();
        }

        private void CompleteStep(ObjectiveSystem objectives)
        {
            if (objectives.Current is not { } step) return;
            if (step.Kind != ObjectiveSequence.Kind.CollectItem) objectives.Report(step.Id);
            else if (step.Id == Player.Inventory.WeaponItemId) bot.Inventory.TryAddWeapon(0);
            else if (step.Id == Player.Inventory.AxeItemId) bot.Inventory.TryAddAxe();
            else bot.Inventory.TryAddQuestItem(step.Id);
        }

        // The rules that need no scene: who may talk over whom, and how far the music steps back.
        private IEnumerator PolicyChecks()
        {
            var lane = new DialoguePolicy(); object opening = new(), radio = new(); int cut = 0;
            bool first = lane.Begin(opening, VoicePriority.Opening, () => cut++), same = lane.Begin(new object(), VoicePriority.Opening, () => { }), higher = lane.Begin(radio, VoicePriority.Radio, () => { });
            lane.End(opening);
            report.Check(first && !same && higher && cut == 1 && lane.Owns(radio), "the radio may cut in, a second talk may not");
            float silent = lane.Music; for (int i = 0; i < 20; i++) lane.TickMix(false, 0.05f); float text = lane.Music; for (int i = 0; i < 20; i++) lane.TickMix(true, 0.05f);
            report.Check(silent == 1f && text == 1f && lane.Music < 0.45f && lane.Rotor < 0.42f && lane.Ambience < 0.66f, "only a recorded voice lowers music, ambience and rotor", $"{lane.Music:F2} {lane.Ambience:F2} {lane.Rotor:F2}");
            yield break;
        }

        // ================================================================ scenario "rescue-ladder"

        private static RescueLadder StandInLadder(RescueFinale finale)
        {
            // Rungs every 30 cm beside the hovering aircraft, a cabin floor above them. Nothing of it is part of the game.
            Transform craft = finale.Shot.transform; Vector3 at = finale.Point.transform.position;
            float roof = FloorUnder(at);
            var root = new GameObject("Stand-in ladder"); root.transform.position = new Vector3(at.x, roof, at.z);
            Transform Mark(string name, Vector3 local, float yaw) { var g = new GameObject(name).transform; g.SetParent(root.transform, false); g.localPosition = local; g.localRotation = Quaternion.Euler(0f, yaw, 0f); return g; }
            for (int i = 0; i < 23; i++)
            {
                GameObject rung = GameObject.CreatePrimitive(PrimitiveType.Cylinder); Destroy(rung.GetComponent<Collider>());
                rung.transform.SetParent(root.transform, false); rung.transform.localPosition = new Vector3(0f, 0.3f + 0.3f * i, 0f); rung.transform.localRotation = Quaternion.Euler(0f, 0f, 90f); rung.transform.localScale = new Vector3(0.03f, 0.22f, 0.03f);
                rung.GetComponent<Renderer>().sharedMaterial = finale.Point.GetComponentInChildren<Renderer>(true) ? finale.Point.GetComponentInChildren<Renderer>(true).sharedMaterial : rung.GetComponent<Renderer>().sharedMaterial;
            }
            var ladder = root.AddComponent<RescueLadder>();
            ladder.Fill(Mark("lowest", new Vector3(0f, 0.3f, 0f), 0f), Mark("highest", new Vector3(0f, 0.3f + 0.3f * 22, 0f), 0f), Mark("foot", new Vector3(0f, 0f, -0.45f), 0f),
                Mark("sill", new Vector3(0f, 6.6f, 0.45f), 0f), finale.Shot.Ladder);
            return ladder;
        }

        private IEnumerator RescueLadderScenario()
        {
            report.Info("=== scenario rescue-ladder: Morgan first, then Tony, to their seats, and the last 20 seconds");
            yield return CompanionStart("LastSignal");
            if (aborted) yield break;
            report.Check(Her, "Morgan is on the roof");
            Shield();
            var session = FindFirstObjectByType<GameSession>(); var finale = FindFirstObjectByType<RescueFinale>(); var objectives = session.GetComponent<ObjectiveSystem>();
            if (!TryStartWave(out IEnumerator start)) { report.Fail("the wave starts", "no"); yield break; }
            yield return start;
            yield return KeepAliveUntil(() => IsEvacuating(objectives) || session.IsOver, 100f);
            npcs.RemoveEnemies("this scenario is about the ladder");
            int old = 0;
            for (float t = 0f; t < 20f && finale.Phase != RescuePhase.Ready; t += Time.deltaTime)
            {
                foreach (FinaleDialogue d in FindObjectsByType<FinaleDialogue>(FindObjectsSortMode.None)) if (d.enabled || d.CurrentLineId != null) old++;
                yield return null;
            }
            yield return WaitFrames(2);
            report.Check(finale.Phase == RescuePhase.Ready, "the helicopter waits", finale.Phase.ToString());
            report.Check(old == 0, "the earlier last words are not spoken", $"{old} frames");
            if (finale.Phase != RescuePhase.Ready) yield break;

            RescueLadder ladder = finale.Shot.Ladder; var flight = finale.GetComponent<RescueFlight>(); Transform craft = finale.transform.Find("Aircraft");
            report.Check(ladder && craft && craft.gameObject.activeInHierarchy && !finale.transform.Find("Aircraft (old greybox, off)").gameObject.activeInHierarchy, "the delivered helicopter hovers alone, the old one is off");
            if (!ladder) yield break;
            report.Check(ladder.Problems().Count == 0 && ladder.Rungs == 23, "23 rungs every 30 cm, the tables lead both to a seat", $"{string.Join(", ", ladder.Problems())} rungs {ladder.Rungs}, Morgan {ladder.Route.Seconds("Morgan"):F1} s, Tony {ladder.Route.Seconds("Tony"):F1} s, both {ladder.Seconds(true):F1} s");
            Animator tony = bot.Player.GetComponentInChildren<Animator>(), morgan = HerModel; Vector3 player = bot.Position, her = Her.transform.position;

            // 1. a ladder that does not fit is refused, the short climb would stand in
            RescueLadder wrong = StandInLadder(finale); wrong.transform.localScale = new Vector3(1f, 35f / 30f, 1f);
            report.Check(wrong.Problems().Count > 0, "rungs every 35 cm are refused", string.Join(", ", wrong.Problems()));
            Destroy(wrong.gameObject);

            var result = new E2EResult();
            // The last places before the climb takes over: that is where a cancelled climb has to put them.
            IEnumerator Watch() { while (finale.Phase == RescuePhase.Ready) { player = bot.Position; her = Her.transform.position; yield return null; } }
            bool Back() => finale.Phase == RescuePhase.Ready && Vector3.Distance(bot.Position, player) < 0.5f && Vector3.Distance(Her.transform.position, her) < 1.2f && Her.State != CompanionState.Cinematic && !objectives.IsComplete && Mathf.Approximately(tony.speed, 1f) && Mathf.Approximately(morgan.speed, 1f) && !GameObject.Find("Cinematic look") && !GameObject.Find("Cinematic score");
            Coroutine watch = StartCoroutine(Watch());
            yield return bot.Interact(finale.Point, finale.Point.GetComponent<Collider>(), result, true);
            StopCoroutine(watch);
            report.Check(finale.Phase == RescuePhase.Climbing && finale.Shot.OnLadder && finale.Shot.Stage != null, "boarding takes the real ladder and prepares the ending", $"{result.Reason} {finale.Phase}");
            if (finale.Phase != RescuePhase.Climbing) yield break;

            // 2. cancel in the middle: she climbs, he still waits below
            for (float t = 0f; t < 12f; t += Time.deltaTime) yield return null;
            bool alone = finale.Shot.PassengerStage == LadderStage.Climb && finale.Shot.PlayerStage == LadderStage.Wait && Mathf.Abs(bot.Position.y - player.y) < 0.15f;
            yield return Press(Key.Backspace);
            yield return WaitFrames(5);
            report.Check(alone && Back(), "Backspace puts both back on the roof", $"{finale.Phase}, Tony {Vector3.Distance(bot.Position, player):F2} m, Morgan {Vector3.Distance(Her.transform.position, her):F2} m, {Her.State}, waiting below {alone}");

            // 3. all the way, with a pause; the first time it is called off in the air, the second time it ends the game
            for (int round = 0; round < 2; round++)
            {
                string label = round == 0 ? "called off in the air" : "to the end";
                watch = StartCoroutine(Watch());
                yield return bot.Interact(finale.Point, finale.Point.GetComponent<Collider>(), result, true);
                StopCoroutine(watch);
                float started = Time.time, off = 0f, jump = 0f, slow = 0f, hisStep = 0f, herStep = 0f; int early = 0, onRungs = 0, herRungs = 0, hisBad = 0, herBad = 0, near = 0, armed = 0; bool pausedOnce = false, stood = true, fresh = true;
                var stages = new List<string>(); var clips = new List<string>(); Vector3 p0 = bot.Position, c0 = Her.transform.position; LadderStage mine = LadderStage.None, hers = LadderStage.None; string fastestAt = "";
                var shots = new Queue<(float, string)>(new[] { (1.5f, "start"), (3.6f, "morgan-grab"), (6.0f, "morgan-foot"), (14.0f, "morgan-climbs"), (21.5f, "morgan-top"), (24.6f, "morgan-enters"), (26.8f, "morgan-walks"), (29.2f, "morgan-seated"), (32.0f, "tony-foot"), (38.0f, "tony-climbs"), (43.5f, "tony-top"), (47.6f, "tony-enters"), (49.6f, "tony-walks"), (52.0f, "tony-seated") });
                float gather = -1f;
                while (finale.Phase == RescuePhase.Climbing && Time.time - started < 120f)
                {
                    yield return new WaitForEndOfFrame();
                    if (finale.Phase != RescuePhase.Climbing) break;
                    Vector3 p = bot.Position, c = Her.transform.position; float dt = Mathf.Max(Time.deltaTime, 0.001f), now = Time.time - started;
                    if (!fresh) { float speed = Mathf.Max(Vector3.Distance(p, p0), Vector3.Distance(c, c0)) / dt; if (speed > jump) { jump = speed; fastestAt = $"{now:F1} s, Tony {mine}, Morgan {hers}"; } }
                    fresh = false;
                    if (finale.Shot.PlayerStage != mine) { mine = finale.Shot.PlayerStage; stages.Add($"Tony {mine}@{now:F1}"); }
                    if (finale.Shot.PassengerStage != hers) { hers = finale.Shot.PassengerStage; stages.Add($"Morgan {hers}@{now:F1}"); }
                    foreach (string clip in new[] { "Companion_Ladder_Approach", "Companion_Ladder_Grab", "Companion_Ladder_Mount", "LadderClimb", "Companion_Ladder_TopOut", "Companion_Cabin_Enter", "Companion_Cabin_Move", "Companion_Cabin_SitDown", "Companion_Cabin_Seated" })
                        if (morgan.GetCurrentAnimatorStateInfo(0).IsName(clip) && !clips.Contains(clip)) clips.Add(clip);
                    foreach (string clip in new[] { "Player_Ladder_Mount", "Player_Ladder_Climb", "Player_Ladder_TopOut", "Player_Cabin_Enter", "Player_Cabin_Move", "Player_Cabin_SitDown", "Player_Cabin_Seated" })
                        if (tony.GetCurrentAnimatorStateInfo(0).IsName(clip) && !clips.Contains(clip)) clips.Add(clip);
                    if (mine > LadderStage.Wait && !morgan.GetCurrentAnimatorStateInfo(0).IsName("Companion_Cabin_Seated")) early++;
                    if (Vector3.Distance(p, c) < 0.55f && hers > LadderStage.Wait) near++;
                    InHand(null, out int[] inHands); foreach (int n in inHands) if (n > 0) { armed++; break; }
                    if (mine == LadderStage.Climb) JudgeRungs(ladder, ladder.PlayerBody, p, tony, "Player_Ladder_Climb", 2f, ref off, ref hisStep, ref onRungs, ref hisBad);
                    if (mine == LadderStage.Climb) slow = Mathf.Max(slow, (p.y - p0.y) / dt);
                    if (hers == LadderStage.Climb) JudgeRungs(ladder, ladder.CompanionBody, c, morgan, "LadderClimb", 1f, ref off, ref herStep, ref herRungs, ref herBad);
                    if (round == 1 && shots.Count > 0 && now >= shots.Peek().Item1) { yield return Picture("ladder-" + shots.Dequeue().Item2); fresh = true; }
                    if (!pausedOnce && mine == LadderStage.Climb)
                    {
                        pausedOnce = true; session.Pause(); yield return WaitFrames(2); Vector3 a = bot.Position, b = Her.transform.position; float at = tony.GetCurrentAnimatorStateInfo(0).normalizedTime;
                        float real = Time.unscaledTime; while (Time.unscaledTime - real < 1f) yield return null;
                        stood = a == bot.Position && b == Her.transform.position && at == tony.GetCurrentAnimatorStateInfo(0).normalizedTime; session.Resume(); fresh = true;
                    }
                    p0 = bot.Position; c0 = Her.transform.position;
                }
                foreach (string note in RungNotes) report.Info(note);
                RungNotes.Clear();
                report.Info($"{label}: {string.Join("  ", stages)}  all {Time.time - started:F1} s, gather {gather:F1}");
                report.Check(clips.Count == 16, $"{label}: all sixteen clips are shown, entering, walking and sitting included", $"{clips.Count}: {string.Join(" ", clips)}");
                report.Check(early == 0 && hers == LadderStage.Seated && mine == LadderStage.Seated, $"{label}: Tony takes the first rung only when Morgan sits in the cabin", $"{early} frames too early");
                report.Check(near == 0, $"{label}: they never stand in each other", $"{near} frames closer than 0.55 m");
                report.Check(armed == 0, $"{label}: empty hands", $"{armed} frames");
                report.Check(off < 0.003f && onRungs > 200 && herRungs > 200, $"{label}: both stay on the line of the rungs", $"{off * 1000f:F1} mm at most, Tony {onRungs} and Morgan {herRungs} frames, upwards {slow:F2} m/s");
                report.Check(hisBad <= 2 && herBad <= 2, $"{label}: hands and feet are in step with the rungs", $"clip off by {hisStep * 1000f:F0} mm (Tony) and {herStep * 1000f:F0} mm (Morgan) of the way at most, {hisBad}/{herBad} frames over 20 mm");
                report.Check(jump < 5f, $"{label}: no jump on the way", $"fastest {jump:F1} m/s at {fastestAt}");
                report.Check(stood, $"{label}: pause holds both on the ladder and their clips");
                report.Check(finale.Phase == RescuePhase.Pullback && finale.Shot.Stage != null, $"{label}: the last cinematic follows", finale.Phase.ToString());
                if (finale.Phase != RescuePhase.Pullback) yield break;
                yield return Ending(finale, flight, craft, ladder, round == 1, label);
                if (round == 1) continue;
                float away = Vector3.Distance(craft.position, hoverPlace);
                yield return Press(Key.Backspace);
                yield return WaitFrames(5);
                report.Check(away > 4f && Back() && Vector3.Distance(craft.position, hoverPlace) < 0.05f && flight.LadderVisible, "called off in the air: the aircraft hovers again, both stand on the roof", $"{away:F0} m away, {finale.Phase}, ladder {flight.LadderVisible}");
                if (finale.Phase != RescuePhase.Ready) yield break;
            }
            for (float t = 0f; t < 12f && !session.IsOver; t += Time.deltaTime) yield return null;
            yield return WaitFrames(5);
            report.Check(session.State == GameState.Won && objectives.IsComplete && Vector3.Distance(Her.transform.position, ladder.CompanionSeat.position) < 0.05f, "victory after the whole way, and she is still aboard", session.State.ToString());
            float shown = Time.unscaledTime; while (Time.unscaledTime - shown < 2.5f) yield return null; // the end screen comes on the real clock
            yield return Picture("flight-victory");
            CinematicScore over = FindFirstObjectByType<CinematicScore>();
            bool plays = over && over.GetComponents<AudioSource>().Any(a => a.isPlaying && a.clip.name == "MUS_FNC_Final" && a.volume > 0.02f);
            report.Check(plays && over.Over && over.Fade == 1f && !bot.Camera.GameplayInputReady, "the last music goes on under the end screen, the controls stay off", over ? $"fade {over.Fade:F1}, over {over.Over}, input {bot.Camera.GameplayInputReady}, {string.Join(" ", over.GetComponents<AudioSource>().Select(a => $"{a.clip.name} {a.isPlaying} {a.volume:F2} {a.time:F1}"))}" : "no score");
        }

        /// <summary>
        /// Scenario "final-skip": X during the climb does nothing; X in the first words, and again under the title, goes out in
        /// 0.3 seconds to the last screen. From there once R and once the main menu: nothing of the cinematic may be left.
        /// </summary>
        private IEnumerator FinalSkipScenario()
        {
            report.Info("=== scenario final-skip: X in the last cinematic, then restart and main menu");
            foreach (float when in new[] { 2.8f, 16.5f })
            {
                string label = $"skipped at {when:F1}";
                yield return CompanionStart("LastSignal");
                if (aborted) yield break;
                Shield();
                var session = FindFirstObjectByType<GameSession>(); var finale = FindFirstObjectByType<RescueFinale>(); var objectives = session.GetComponent<ObjectiveSystem>();
                if (!TryStartWave(out IEnumerator start)) { report.Fail("the wave starts", "no"); yield break; }
                yield return start;
                yield return KeepAliveUntil(() => IsEvacuating(objectives) || session.IsOver, 100f);
                npcs.RemoveEnemies("this scenario is about the last cinematic");
                for (float t = 0f; t < 20f && finale.Phase != RescuePhase.Ready; t += Time.deltaTime) yield return null;
                yield return WaitFrames(2);
                yield return bot.Interact(finale.Point, finale.Point.GetComponent<Collider>(), new E2EResult(), true);
                yield return WaitSeconds(3f);
                yield return Press(Key.X);
                yield return WaitSeconds(0.5f);
                report.Check(finale.Phase == RescuePhase.Climbing, $"{label}: X does nothing on the way up", finale.Phase.ToString());
                for (float t = 0f; t < 90f && finale.Phase == RescuePhase.Climbing; t += Time.deltaTime) yield return null;
                for (float t = 0f; t < 25f && finale.Phase == RescuePhase.Pullback && finale.Shot.EndingSecond < when; t += Time.deltaTime) yield return null;
                CinematicStage stage = finale.Shot.Stage; CinematicScore score = stage?.Score; Animator morgan = HerModel;
                report.Check(finale.Phase == RescuePhase.Pullback && score, $"{label}: in the middle of the cinematic", $"{finale.Phase} {finale.Shot.EndingSecond:F2}");
                if (finale.Phase != RescuePhase.Pullback) yield break;
                float from = Time.time, dark = -1f, quiet = -1f, won = -1f, real = Time.unscaledTime;
                input.Hold(Key.X); yield return null; yield return null; input.Hold();
                while (Time.unscaledTime - real < 3f && (won < 0f || quiet < 0f)) // sound runs on the real clock, the picture on the game's
                {
                    if (dark < 0f && (stage.Look.Black > 0.99f)) dark = Time.time - from;
                    if (quiet < 0f && (!score || score.Fade <= 0.001f || score.GetComponents<AudioSource>().All(s => !s.isPlaying || s.volume < 0.005f))) quiet = Time.unscaledTime - real;
                    if (session.State == GameState.Won) won = Time.time - from;
                    yield return null;
                }
                report.Check(dark is >= 0f and < 0.45f && quiet is >= 0f and < 0.45f, $"{label}: picture and sound are out after 0.3 seconds", $"black {dark:F2}, silent {quiet:F2}");
                report.Check(won is >= 0f and < 1f && objectives.IsComplete && !bot.Camera.GameplayInputReady, $"{label}: the last screen follows, the controls stay off", $"{session.State} after {won:F2} s");
                yield return WaitFrames(10);
                int face = morgan.GetLayerIndex("Face"), lips = morgan.GetLayerIndex("Lips");
                report.Check(morgan.GetCurrentAnimatorStateInfo(face).IsName("Face_Neutral") && morgan.GetCurrentAnimatorStateInfo(lips).IsName("Lip_Silent"), $"{label}: neutral face, closed mouth");
                report.Check(!GameObject.Find("Face fill") || !GameObject.Find("Face fill").GetComponent<Light>().enabled, $"{label}: the lights of the cinematic are off");
                float shown = Time.unscaledTime; while (Time.unscaledTime - shown < 2.5f) yield return null;
                yield return Picture(when < 10f ? "final-skipped" : "final-skipped-title");
                if (when < 10f)
                {
                    yield return Press(Key.R);
                    float limit = Time.unscaledTime + 40f; while (Time.unscaledTime < limit && (session || !FindFirstObjectByType<GameSession>() || SceneFlow.IsTransitioning)) yield return null;
                    if (!bot.Bind()) { Abort("player present", "after restart"); yield break; }
                    yield return WaitForTitle(); yield return WaitSeconds(1.5f);
                    finale = FindFirstObjectByType<RescueFinale>(); session = FindFirstObjectByType<GameSession>();
                    report.Check(session.State == GameState.Playing && InPlayersHands(out _) && Leftovers(out _) == 0 && finale.Phase == RescuePhase.Waiting, $"{label}: R begins the chapter clean", $"{session.State}, {finale.Phase}, {(InPlayersHands(out string why) ? "controls back" : why)}, left: {(Leftovers(out string left) == 0 ? "nothing" : left)}");
                }
                else
                {
                    yield return Press(Key.DownArrow); yield return Press(Key.Enter);
                    float limit = Time.unscaledTime + 40f; while (Time.unscaledTime < limit && (!FindFirstObjectByType<TheLastSignal.UI.MainMenuController>() || SceneFlow.IsTransitioning)) yield return null;
                    yield return WaitFrames(30);
                    report.Check(FindFirstObjectByType<TheLastSignal.UI.MainMenuController>() && Time.timeScale == 1f && Cursor.visible && !GameObject.Find("Cinematic score") && !GameObject.Find("Cinematic look"), $"{label}: the main menu is clean", $"time {Time.timeScale}, pointer {Cursor.visible}");
                }
            }
        }

        private Vector3 hoverPlace;

        /// <summary>The 20 seconds from both seats to the black: talk, way off, the last picture of the aircraft, the title.</summary>
        private IEnumerator Ending(RescueFinale finale, RescueFlight flight, Transform craft, RescueLadder ladder, bool whole, string label)
        {
            CinematicStage stage = finale.Shot.Stage; CinematicScore score = stage.Score; Animator tony = bot.Player.GetComponentInChildren<Animator>(), morgan = HerModel; int lips = morgan.GetLayerIndex("Lips");
            Vector3 hover = hoverPlace = craft.position, was = craft.position; Quaternion heading = craft.rotation; float line1 = -1f, slip = 0f, fastest = 0f, turn = 0f, lost = 0f, blocked = 0f, left = -1f, end = 0f, title = -1f, black = -1f, lastTurn = 0f; int silent = 0, spoken = 0, ladderSeen = 0;
            var lines = new List<string>(); var shots = new List<string>(); string shot = null; int next = 0; float[] at = { 0.5f, 2.6f, 5f, 7f, 9f, 10.4f, 11.8f, 13.5f, 15f, 16.9f, 18f, 19f };
            bool skyless = true;
            while (finale.Phase == RescuePhase.Pullback)
            {
                yield return new WaitForEndOfFrame();
                if (finale.Phase != RescuePhase.Pullback) break;
                float s = finale.Shot.EndingSecond, dt = Mathf.Max(Time.deltaTime, 0.001f); end = s;
                slip = Mathf.Max(slip, Vector3.Distance(bot.Position, stage.Root(CinematicStage.Tony, s).position), Vector3.Distance(Her.transform.position, stage.Root(CinematicStage.Morgan, s).position));
                if (Vector3.Distance(ladder.PlayerSeat.position, bot.Position) > 0.15f || Vector3.Distance(ladder.CompanionSeat.position, Her.transform.position) > 0.15f) lost += dt;
                fastest = Mathf.Max(fastest, Vector3.Distance(craft.position, was) / dt); turn = Mathf.Max(turn, Quaternion.Angle(craft.rotation, heading) / dt); was = craft.position; heading = craft.rotation;
                if (left < 0f && Vector3.Distance(craft.position, hover) > 0.05f) left = s;
                if (flight.LadderShown) ladderSeen++;
                if (line1 < 0f && score.LineNow != null) line1 = s;
                if (score.LineNow is { } line && (lines.Count == 0 || !lines[^1].StartsWith(line))) lines.Add($"{line}@{s:F2}");
                if (score.Lips(s, out string mouth, out float since) && since > 0.04f) { spoken++; if (!morgan.GetCurrentAnimatorStateInfo(lips).IsName(mouth)) silent++; }
                if (stage.Shot != shot) { shot = stage.Shot; shots.Add($"{shot}@{s:F2}"); }
                skyless &= stage.Look.Sky == 0f;
                if (title < 0f && stage.Look.TitleAlpha > 0.02f) title = s;
                if (s > 17f && black < 0f && stage.Look.Black > 0.98f) black = s;
                if (shot == "F09")
                {
                    Camera view = Camera.main; Vector3 seen = view.WorldToViewportPoint(flight.Centre);
                    if (seen.z < 0f || seen.x < 0.02f || seen.x > 0.98f || seen.y < 0.02f || seen.y > 0.98f) blocked += dt;
                    else if (Physics.Linecast(view.transform.position, flight.Centre, out RaycastHit hit, ~0, QueryTriggerInteraction.Ignore) && !hit.collider.transform.IsChildOf(craft)) blocked += dt;
                    lastTurn = craft.eulerAngles.y;
                }
                if (!whole && s > 12f) break;
                if (whole && next < at.Length && s >= at[next]) { yield return Picture($"final-{at[next++]:00.0}"); was = craft.position; heading = craft.rotation; }
            }
            report.Info($"{label}: shots {string.Join(" ", shots)}  lines {string.Join(" ", lines)}");
            report.Check(score.Missing.Count == 0 && slip < 0.02f && lost == 0f, $"{label}: both stay in their seats while the aircraft flies", $"{slip * 1000f:F0} mm at most, {lost:F1} s away from the seat, missing sounds [{string.Join(" ", score.Missing)}]");
            report.Check(Mathf.Abs(left - 7.5f) < 0.35f && ladderSeen == 0, $"{label}: the way off begins after 7.5 s, with the ladder in", $"{left:F2} s, ladder in {ladderSeen} frames");
            if (!whole) yield break;
            report.Check(lines.Count == 4 && lines[0].StartsWith("FNC_01") && line1 is > 3.76f and < 3.84f && spoken > 60 && silent <= 3, "four lines at their seconds, lips with the voice", $"{string.Join(" ", lines)}, lips off in {silent} of {spoken}");
            report.Check(shots.Count == 8 && Mathf.Abs(end - 20f) < 0.06f, "eight shots in 20 seconds", $"{shots.Count}, {end:F2} s");
            report.Check(Mathf.Abs(title - 15.7f) < 0.1f && Mathf.Abs(black - 19.7f) < 0.1f && skyless, "title at 15.70, black at 19.70, no fill of the opening", $"title {title:F2}, black {black:F2}");
            float away = Vector3.Distance(was, hover);
            report.Check(away > 100f && was.y > hover.y + 30f && fastest < 65f && turn < 70f, "the aircraft leaves the roof and flies over the city", $"{away:F0} m away, {was.y - hover.y:F0} m higher, up to {fastest:F0} m/s, turns {turn:F0} deg/s");
            report.Check(blocked < 0.05f, "the aircraft stands free in the last picture", $"{blocked:F2} s hidden or outside, heading {lastTurn:F0}");
        }

        private static readonly List<string> RungNotes = new();

        /// <summary>Root on the line of the rungs, and the clip at the place of the loop that belongs to this height.</summary>
        private static void JudgeRungs(RescueLadder ladder, RescueLadder.Climber who, Vector3 feet, Animator model, string state, float rungsPerLoop, ref float off, ref float step, ref int frames, ref int bad)
        {
            float rung = (feet.y - ladder.Feet(0f, who).y) / RescueLadder.ContractSpacing;
            if (rung > ladder.Steps) return; // above the last foothold the way leaves the rungs on purpose
            frames++;
            off = Mathf.Max(off, ladder.OffLadder(feet, who));
            AnimatorStateInfo now = model.GetNextAnimatorStateInfo(0); // while it is blended in
            if (!now.IsName(state)) now = model.GetCurrentAnimatorStateInfo(0);
            float wrong = !now.IsName(state) ? 1f : Mathf.Abs(Mathf.DeltaAngle(now.normalizedTime * 360f, rung / rungsPerLoop * 360f)) / 360f * rungsPerLoop * RescueLadder.ContractSpacing;
            if (frames == 1 && wrong == 1f) return; // the state is asked for in this frame and stands from the next on
            step = Mathf.Max(step, wrong);
            if (wrong <= 0.02f) return;
            if (bad++ < 6 || bad % 10 == 0) RungNotes.Add($"{state} rung {rung:F2} clip {now.normalizedTime:F2} {wrong * 1000f:F0} mm");
        }
    }
}
#endif
