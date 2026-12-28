#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using TheLastSignal.Audio;
using TheLastSignal.Game;
using UnityEngine;

namespace TheLastSignal.Tests.E2E
{
    // Audio coverage: synthesis, mixer routing, music and ambience per scene, pause, end, restart, 3D range,
    // voice limits, clipping and gameplay sound triggers. Waits use real time with explicit timeouts because
    // synthesis and music scheduling run on the audio clock, not the captured game clock.
    public sealed partial class E2ERunner
    {
        private const float AudioTimeout = 10f;
        private bool spatialProbed;
        private int stingsSeen;

        private static AudioDirector Sound => AudioDirector.Instance;

        private static IEnumerator WaitReal(Func<bool> done, float seconds)
        {
            float end = Time.realtimeSinceStartup + seconds;
            while (!done() && Time.realtimeSinceStartup < end)
                yield return null;
        }

        /// <summary>True when no SoundBus hearing subscriber belongs to the audio presentation layer.</summary>
        private static bool AudioOutsideHearing(out int listeners)
        {
            listeners = SoundBus.ListenerCount;
            FieldInfo field = typeof(SoundBus).GetField("listeners", BindingFlags.NonPublic | BindingFlags.Static);
            if (field?.GetValue(null) is not List<Action<SoundEvent>> list) return false;
            foreach (Action<SoundEvent> listener in list)
                if (listener?.Target != null && listener.Target.GetType().Namespace == typeof(AudioDirector).Namespace)
                    return false;
            return true;
        }

        private IEnumerator MenuAudioChecks()
        {
            AudioDirector audio = Sound;
            if (!audio)
            {
                report.Fail("audio system ready", "no AudioDirector");
                yield break;
            }
            yield return WaitReal(() => audio.SfxReady && audio.MusicPlaying && audio.CalmClip == "Menu" && audio.AmbiencePlaying, AudioTimeout);
            report.Check(audio.SfxReady && audio.VoiceCount == AudioDirector.Voices2D + AudioDirector.Voices3D,
                "audio system ready", $"{audio.VoiceCount} pooled voices, effects synthesised in {audio.GenerationMilliseconds:F0} ms");
            report.Check(audio.MusicPlaying && audio.CalmClip == "Menu" && audio.AmbienceClip == "MenuAmbience" && audio.AmbiencePlaying,
                "menu music and ambience", $"music {audio.CalmClip}, ambience {audio.AmbienceClip}");
            report.Check(audio.AllRouted, "audio routed to mixer groups", "effects and ambience -> SFX, music and stingers -> Music");
            report.Check(AudioOutsideHearing(out int listeners), "audio observers are not AI listeners",
                $"SoundBus listeners {listeners}, none from {typeof(AudioDirector).Namespace}", E2EEvidence.ApiProbe);
            audio.ResetStats();
            stingsSeen = 0;
        }

        private IEnumerator ChapterAudioChecks(string scene)
        {
            AudioDirector audio = Sound;
            if (!audio)
            {
                report.Fail("chapter audio " + scene, "no AudioDirector");
                yield break;
            }
            string calm = scene + "Calm", bed = scene + "Ambience";
            yield return WaitReal(() => audio.MusicPlaying && audio.CalmClip == calm && audio.AmbiencePlaying && audio.AmbienceClip == bed &&
                                        audio.Played(SoundCue.ChapterSting) > stingsSeen, AudioTimeout);
            bool sting = audio.Played(SoundCue.ChapterSting) > stingsSeen;
            stingsSeen = audio.Played(SoundCue.ChapterSting);
            GameObject player = GameObject.FindWithTag("Player");
            report.Check(audio.MusicPlaying && audio.CalmClip == calm && audio.TensionClip == scene + "Tension" && audio.AmbiencePlaying &&
                         audio.AmbienceClip == bed && sting && player && player.GetComponent<PlayerAudio>(),
                "chapter music and ambience " + scene, $"music {audio.CalmClip}/{audio.TensionClip}, ambience {audio.AmbienceClip}, sting {sting}");
            report.Check(audio.AllRouted && AudioOutsideHearing(out _), "chapter audio routing " + scene);
            if (!spatialProbed)
            {
                spatialProbed = true;
                yield return SpatialProbe();
            }
        }

        private IEnumerator SpatialProbe()
        {
            AudioDirector audio = Sound;
            var listener = FindFirstObjectByType<AudioListener>();
            if (!listener)
            {
                report.Fail("3D range and culling", "no AudioListener");
                yield break;
            }
            report.Intervention(E2EEvidence.ApiProbe, "play test cues near, far and repeatedly to probe 3D range and voice limits");
            Vector3 near = listener.transform.position + listener.transform.forward * 2f;
            Vector3 far = listener.transform.position + Vector3.right * 200f;
            int culledBefore = audio.Culled(SoundCue.SwitchClunk);
            bool nearPlayed = audio.Play(SoundCue.SwitchClunk, near, null);
            float range = audio.ActiveRange(SoundCue.SwitchClunk);
            yield return WaitReal(() => false, 0.15f);
            bool farPlayed = audio.Play(SoundCue.SwitchClunk, far, null);
            report.Check(nearPlayed && Mathf.Approximately(range, SoundLibrary.Spec(SoundCue.SwitchClunk).MaxDistance) && !farPlayed &&
                         audio.Culled(SoundCue.SwitchClunk) == culledBefore + 1, "3D range and culling",
                $"near played {nearPlayed} range {range:F0} m, 200 m away culled {!farPlayed}", E2EEvidence.ApiProbe);

            int limit = SoundLibrary.Spec(SoundCue.HitFlesh).MaxInstances;
            int most = 0;
            for (int i = 0; i < limit + 3; i++)
            {
                audio.Play(SoundCue.HitFlesh, near, null);
                most = Mathf.Max(most, audio.InstancesOf(SoundCue.HitFlesh));
                yield return WaitReal(() => false, 0.04f);
            }
            report.Check(most == limit, "voice limit per cue", $"{limit + 3} requests, at most {most} sounding (limit {limit})", E2EEvidence.ApiProbe);
            audio.StopCue(SoundCue.HitFlesh);
            audio.StopCue(SoundCue.SwitchClunk);
        }

        private void PauseAudioCheck()
        {
            AudioDirector audio = Sound;
            report.Check(audio && audio.Ducked && audio.MusicPlaying && AudioListener.pause, "pause ducks music and holds world sound",
                audio ? $"music {audio.CalmVolume:F2}, listener paused {AudioListener.pause}" : "no AudioDirector");
        }

        private void ResumeAudioCheck()
        {
            AudioDirector audio = Sound;
            report.Check(audio && !audio.Ducked && !AudioListener.pause && audio.MusicPlaying, "resume restores audio");
        }

        private void EndAudioCheck(bool won)
        {
            AudioDirector audio = Sound;
            MusicTrack want = won ? MusicTrack.Victory : MusicTrack.Defeat;
            // The player's death cry starts right after the defeat; any other effect must have been cut.
            int left = audio ? audio.ActiveEffectVoices - audio.InstancesOf(SoundCue.PlayerDeath) : -1;
            // The last cinematic brings its own music, which goes on under the end screen. Then the sting has to stay silent.
            var score = won ? FindFirstObjectByType<Cinematics.CinematicScore>() : null; bool film = false;
            if (score) foreach (AudioSource track in score.GetComponents<AudioSource>()) film |= track.isPlaying && track.clip && track.clip.name == "MUS_FNC_Final" && track.volume > 0.02f;
            report.Check(audio && audio.LastSting == want && audio.StingPlaying == !film && left == 0,
                won ? "victory music" : "defeat music",
                audio ? $"sting {audio.LastSting}, playing {audio.StingPlaying}, music of the cinematic {film}, other effect voices {left}" : "no AudioDirector");
        }

        private void RestartAudioCheck(string scene, string label)
        {
            AudioDirector audio = Sound;
            report.Check(audio && audio.MusicPlaying && audio.CalmClip == scene + "Calm" && !audio.StingPlaying,
                "restart keeps chapter music " + label, audio ? $"music {audio.CalmClip}, sting playing {audio.StingPlaying}" : "no AudioDirector");
        }

        private IEnumerator MenuReturnAudioCheck()
        {
            AudioDirector audio = Sound;
            if (!audio) yield break;
            yield return WaitReal(() => audio.MusicPlaying && audio.CalmClip == "Menu", AudioTimeout);
            report.Check(audio.MusicPlaying && audio.CalmClip == "Menu" && audio.AmbienceClip == "MenuAmbience" && audio.ActiveEffectVoices == 0,
                "menu music after return", $"music {audio.CalmClip}, effect voices {audio.ActiveEffectVoices}");
        }

        /// <summary>After the full run: an empty-gun click through the mouse, then totals for every sound family.</summary>
        private IEnumerator AudioFinalChecks()
        {
            AudioDirector audio = Sound;
            if (!audio || !bot.Bind())
                yield break;
            report.Intervention(E2EEvidence.ApiProbe, "empty the magazine before the dry-fire click");
            int reserve = bot.Inventory.Reserve;
            while (bot.Inventory.Loaded > 0 && bot.Inventory.TrySpendRound()) { }
            int gunNoise = 0;
            void Observe(SoundEvent sound)
            {
                if (sound.Kind == SoundKind.Gunshot) gunNoise++;
            }
            int dryBefore = audio.Played(SoundCue.DryFire), shotsBefore = audio.Played(SoundCue.Gunshot);
            // A click on an uncaptured cursor only recaptures it (game rule); capture first, as a player would.
            int recapture = 0;
            for (; recapture < 3 && !bot.Camera.GameplayInputReady; recapture++)
            {
                yield return input.Click();
                yield return WaitFrames(5);
            }
            SoundBus.Published += Observe;
            try
            {
                yield return WaitFrames(2);
                yield return input.Click();
                yield return WaitFrames(5);
            }
            finally
            {
                SoundBus.Published -= Observe;
            }
            report.Check(audio.Played(SoundCue.DryFire) == dryBefore + 1 && audio.Played(SoundCue.Gunshot) == shotsBefore && gunNoise == 0 &&
                         bot.Inventory.Loaded == 0 && bot.Inventory.Ammo == reserve, "dry fire click without noise",
                $"clicks {audio.Played(SoundCue.DryFire) - dryBefore}, gunshot noise {gunNoise}, cursor recapture clicks {recapture}",
                E2EEvidence.VirtualAction);

            int P(SoundCue c) => audio.Played(c);
            report.Check(P(SoundCue.Reload) > 0, "reload sound played", $"{P(SoundCue.Reload)} reloads");
            report.Check(P(SoundCue.Gunshot) == bot.Shots, "gunshot sound per shot", $"{P(SoundCue.Gunshot)} sounds, {bot.Shots} shots");
            report.Check(P(SoundCue.Hitmarker) > 0 && P(SoundCue.HitFlesh) > 0, "hit sounds",
                $"hit confirm {P(SoundCue.Hitmarker)} (hits {bot.Hits}), impacts {P(SoundCue.HitFlesh)}");
            report.Check(P(SoundCue.StepWalk) + P(SoundCue.StepRun) > 0 && P(SoundCue.StepRun) > 0 && P(SoundCue.Jump) > 0 && P(SoundCue.Land) > 0,
                "footstep, jump and landing sounds",
                $"walk {P(SoundCue.StepWalk)}, run {P(SoundCue.StepRun)}, jump {P(SoundCue.Jump)}, land {P(SoundCue.Land)}");
            report.Check(P(SoundCue.RunnerDetect) > 0 && P(SoundCue.RunnerChase) + P(SoundCue.RunnerIdle) > 0 && P(SoundCue.RunnerAttack) > 0 &&
                         P(SoundCue.RunnerDeath) > 0 && P(SoundCue.RunnerStep) > 0, "Runner voice set",
                $"idle {P(SoundCue.RunnerIdle)}, detect {P(SoundCue.RunnerDetect)}, chase {P(SoundCue.RunnerChase)}, attack {P(SoundCue.RunnerAttack)}, " +
                $"death {P(SoundCue.RunnerDeath)}, steps {P(SoundCue.RunnerStep)}");
            report.Check(P(SoundCue.ListenerIdle) + P(SoundCue.ListenerDetect) + P(SoundCue.ListenerChase) > 0, "Listener voice set",
                $"idle {P(SoundCue.ListenerIdle)}, detect {P(SoundCue.ListenerDetect)}, chase {P(SoundCue.ListenerChase)}, attack {P(SoundCue.ListenerAttack)}, " +
                $"death {P(SoundCue.ListenerDeath)}, steps {P(SoundCue.ListenerStep)}");
            report.Check(P(SoundCue.BottleThrow) > 0 && P(SoundCue.BottleBreak) > 0, "bottle throw and break sounds",
                $"throw {P(SoundCue.BottleThrow)}, break {P(SoundCue.BottleBreak)}");
            report.Check(P(SoundCue.PickupWeapon) > 0 && P(SoundCue.PickupAmmo) > 0 && P(SoundCue.PickupItem) > 0, "pickup sounds",
                $"weapon {P(SoundCue.PickupWeapon)}, ammo {P(SoundCue.PickupAmmo)}, item {P(SoundCue.PickupItem)}, kit {P(SoundCue.PickupKit)}, kit use {P(SoundCue.KitUse)}");
            report.Check(P(SoundCue.DoorOpen) > 0 && P(SoundCue.GeneratorStart) > 0 && P(SoundCue.Alarm) > 0 && P(SoundCue.Radio) > 0,
                "door, generator, alarm and radio sounds",
                $"door {P(SoundCue.DoorOpen)}, generator {P(SoundCue.GeneratorStart)}/hum {P(SoundCue.GeneratorHum)}, alarm {P(SoundCue.Alarm)}, radio {P(SoundCue.Radio)}");
            report.Check(audio.PeakTension > 0.5f, "tension music follows threat", $"peak tension weight {audio.PeakTension:F2}");

            int overLimit = 0, culled = 0;
            for (int c = 0; c < SoundLibrary.CueCount; c++)
            {
                if (audio.PeakInstances((SoundCue)c) > SoundLibrary.Spec((SoundCue)c).MaxInstances) overLimit++;
                culled += audio.Culled((SoundCue)c);
            }
            int sources = FindObjectsByType<AudioSource>(FindObjectsInactive.Include, FindObjectsSortMode.None).Length;
            int budget = audio.VoiceCount + 4 + 2;
            report.Check(overLimit == 0 && audio.PeakActiveVoices <= audio.VoiceCount && sources <= budget, "voice and AudioSource budget",
                $"peak voices {audio.PeakActiveVoices}/{audio.VoiceCount}, cues over limit {overLimit}, AudioSources {sources}/{budget}");
            report.Check(culled > 0, "distance culling of far sounds", $"{culled} far requests skipped");
            report.Check(audio.OutputBlocks > 0 && audio.OutputPeak > 0.01f, "audio output present",
                $"peak {audio.OutputPeak:F3} over {audio.OutputBlocks} blocks");
            report.Check(audio.LimiterActive && audio.ClippedSamples == 0 && audio.OutputPeak < 0.999f, "no clipping in the mix",
                $"output peak {audio.OutputPeak:F3}, clipped samples {audio.ClippedSamples}, pre-limiter peak {audio.PreLimiterPeak:F3}, " +
                $"limited blocks {audio.LimiterReductions}");
            report.Info("Audio listening and human evaluation of the sound design are NOT RUN by this runner.");
        }
    }
}
#endif
