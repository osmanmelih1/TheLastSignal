using TheLastSignal.AI;
using TheLastSignal.Combat;
using TheLastSignal.Game;
using UnityEngine;
using UnityEngine.AI;

namespace TheLastSignal.Audio
{
    /// <summary>
    /// Voice of one NPC, added at runtime by the <see cref="AudioDirector"/>. It only observes the brain's public
    /// events and state; it owns no AudioSource and never publishes to the <see cref="SoundBus"/>, so AI hearing
    /// is unchanged. Runner and Listener each have their own idle, detection, chase, attack, death and step sounds.
    /// The pauses are those of Hayrunisa's guide (SES_REHBERI.md): mostly silence, seldom a quiet growl.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class NpcAudio : MonoBehaviour
    {
        private NpcBrain brain;
        private Health health;
        private NavMeshAgent agent;
        private GameSession session;
        private bool listenerKind;
        private int lastHealth;
        private float nextVocal, nextAlert, nextInvestigation, nextHurt, stepTimer;
        private bool deathPlayed, aware;
        private static float nextAmbient;

        /// <summary>A new scene starts without the pause that the enemies of the old one had agreed on.</summary>
        internal static void ResetShared() => nextAmbient = 0f;

        public bool IsDead => !brain || brain.IsDead;
        public NpcState State => brain ? brain.State : NpcState.Dead;
        public bool IsListener => listenerKind;

        private SoundCue Idle => listenerKind ? SoundCue.ListenerIdle : SoundCue.RunnerIdle;
        private SoundCue Investigate => listenerKind ? SoundCue.ListenerInvestigate : SoundCue.RunnerInvestigate;
        private SoundCue Detect => listenerKind ? SoundCue.ListenerDetect : SoundCue.RunnerDetect;
        private SoundCue Chase => listenerKind ? SoundCue.ListenerChase : SoundCue.RunnerChase;
        private SoundCue Attack => listenerKind ? SoundCue.ListenerAttack : SoundCue.RunnerAttack;
        private SoundCue Death => listenerKind ? SoundCue.ListenerDeath : SoundCue.RunnerDeath;
        private SoundCue Hurt => listenerKind ? SoundCue.ListenerHurt : SoundCue.RunnerHurt;
        private SoundCue Step => listenerKind ? SoundCue.ListenerStep : SoundCue.RunnerStep;

        private void Awake()
        {
            brain = GetComponent<NpcBrain>();
            health = GetComponent<Health>();
            agent = GetComponent<NavMeshAgent>();
            listenerKind = brain is ListenerBrain;
            session = FindFirstObjectByType<GameSession>();
            if (health) lastHealth = health.Current;
            nextVocal = Time.time + Random.Range(3f, 16f);
        }

        // Wave NPCs can already be hunting when their voice is attached.
        private void Start()
        {
            if (brain && brain.State is NpcState.Chase or NpcState.Attack)
                Alert();
        }

        private void Alert()
        {
            if (Time.time < nextAlert) return;
            Emit(Detect);
            nextAlert = Time.time + Random.Range(12f, 18f);
            nextVocal = Time.time + Random.Range(4f, 6f);
        }

        private void OnEnable()
        {
            if (brain)
            {
                brain.StateChanged += HandleState;
                brain.AttackStarted += HandleAttack;
            }
            if (health)
            {
                health.OnChanged += HandleHealth;
                health.OnDied += HandleDied;
            }
            AudioDirector.Instance?.Register(this);
        }

        private void OnDisable()
        {
            if (brain)
            {
                brain.StateChanged -= HandleState;
                brain.AttackStarted -= HandleAttack;
            }
            if (health)
            {
                health.OnChanged -= HandleHealth;
                health.OnDied -= HandleDied;
            }
            AudioDirector.Instance?.Unregister(this);
        }

        private bool Audible => AudioDirector.Instance && (!session || session.IsPlaying);

        private bool Emit(SoundCue cue, float volume = 1f) =>
            Audible && AudioDirector.Instance.Play(cue, transform.position + Vector3.up * 1.4f, transform, volume);

        // Repeated voices of all enemies share the air. Detection, attack and death are warnings and always get through.
        private static bool MayVocalise(bool chasing)
        {
            int sounding = AudioDirector.Instance.ActiveNpcVoices;
            if (chasing) return sounding < 2;
            return sounding == 0 && Time.time >= nextAmbient;
        }

        private bool HearsNoise => brain is ListenerBrain { ListensToNoise: true };

        private void HandleState(NpcState previous, NpcState next)
        {
            // Aware from the first noise until it walks its route again. The pause at a waypoint is no noise.
            bool notices = listenerKind && !aware && (next == NpcState.Investigate || next == NpcState.Listen && HearsNoise);
            if (next == NpcState.Patrol) aware = false;
            else if (next != NpcState.Listen || HearsNoise) aware = true;

            if (next == NpcState.Chase && previous is not (NpcState.Attack or NpcState.Chase))
                Alert();
            else if (notices)
            {
                Emit(SoundCue.ListenerNotice);
                nextInvestigation = Time.time + Random.Range(2f, 3.5f);
                nextVocal = Time.time + Random.Range(6f, 10f);
            }
            else if (next == NpcState.Investigate && Time.time >= nextInvestigation)
            {
                Emit(Investigate);
                nextInvestigation = Time.time + Random.Range(2f, 3.5f);
                nextVocal = Time.time + Random.Range(6f, 10f);
            }
        }

        private void HandleAttack()
        {
            Emit(Attack);
            nextVocal = Time.time + Random.Range(2.5f, 4f);
        }

        private void HandleHealth(int current, int maximum)
        {
            if (current < lastHealth && current > 0)
            {
                Emit(SoundCue.HitFlesh);
                // About every second hit has a voice.
                if (Time.time >= nextHurt && Random.value < 0.5f)
                {
                    Emit(Hurt);
                    nextHurt = Time.time + 0.8f;
                    nextVocal = Mathf.Max(nextVocal, Time.time + Random.Range(0.9f, 1.5f));
                }
            }
            lastHealth = current;
        }

        private void HandleDied()
        {
            if (deathPlayed) return;
            deathPlayed = true;
            // The body falls where it died: the death cry stays at that spot.
            if (Audible)
                AudioDirector.Instance.Play(Death, transform.position + Vector3.up * 1.2f, null);
        }

        private void Update()
        {
            if (IsDead || !Audible || Time.deltaTime <= 0f) return;
            NpcState state = brain.State;
            if (Time.time >= nextVocal)
            {
                bool hunting = state is NpcState.Chase or NpcState.Attack;
                bool searching = state is NpcState.Investigate or NpcState.Search || state == NpcState.Listen && HearsNoise;
                // Only a voice that is really heard makes the others wait, not one at the far end of the city.
                if (state != NpcState.Attack && MayVocalise(hunting) &&
                    Emit(hunting ? Chase : searching ? Investigate : Idle, hunting ? 1f : 0.8f) && !hunting)
                    nextAmbient = Time.time + Random.Range(5f, 9f);
                // Also when it kept silent: those who waited would otherwise all follow at once.
                nextVocal = Time.time + (hunting
                    ? listenerKind ? Random.Range(7f, 12f) : Random.Range(6f, 10f)
                    : Random.Range(14f, 28f));
            }

            float speed = agent && agent.enabled ? agent.velocity.magnitude : 0f;
            if (speed < 0.5f)
            {
                stepTimer = 0f;
                return;
            }
            stepTimer += Time.deltaTime;
            float interval = Mathf.Clamp((listenerKind ? 1.9f : 1.5f) / speed, 0.24f, 0.7f);
            if (stepTimer >= interval)
            {
                stepTimer = 0f;
                if (AudioDirector.Instance)
                    AudioDirector.Instance.Play(Step, transform.position, null, Mathf.Clamp01(0.5f + speed * 0.1f));
            }
        }
    }
}
