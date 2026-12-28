using TheLastSignal.Companion;
using UnityEngine;

namespace TheLastSignal.Audio
{
    /// <summary>
    /// Morgan's footsteps in the game, added at runtime by the <see cref="AudioDirector"/>. A step sounds when her foot comes
    /// down. The cinematics bring their own steps, so she is silent while a director has her. Nothing here reaches the
    /// <see cref="SoundBus"/>: enemies do not hear her, as before.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class CompanionAudio : MonoBehaviour
    {
        private const float MinimumPace = 0.4f;
        // Halfway between her brisk walk and her slow run, and the pace at which she catches up.
        private const float RunPace = 5f, SprintPace = 6.3f;
        // The fallback intervals of the audio guide, for a model without feet.
        private const float WalkInterval = 0.52f, RunInterval = 0.34f, SprintInterval = 0.3f, CrouchInterval = 0.355f;

        private enum Ground { Hard, Grass, Dirt, Metal }

        private readonly RaycastHit[] below = new RaycastHit[8];
        private Collider floor;
        private Ground ground;
        private int solid;
        private CompanionController her;
        private FootContacts feet;
        private float stepTimer;

        private void Awake()
        {
            her = GetComponent<CompanionController>();
            Animator model = GetComponentInChildren<Animator>(true);
            // She is heard behind the camera as well, so her feet have to move there.
            if (model) model.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            feet = new FootContacts(model, 0.09f, 0.048f);
            solid = LayerMask.GetMask("Default", "World", "Interactable");
        }

        /// <summary>What she stands on, read from the material of the floor. Looked up again only on another floor.</summary>
        private Ground Below()
        {
            int hits = Physics.RaycastNonAlloc(transform.position + Vector3.up * 0.4f, Vector3.down, below, 1.2f, solid, QueryTriggerInteraction.Ignore);
            Collider found = null;
            float nearest = float.MaxValue;
            for (int i = 0; i < hits; i++)
                if (below[i].distance < nearest && !below[i].transform.IsChildOf(transform))
                {
                    nearest = below[i].distance;
                    found = below[i].collider;
                }
            if (found == floor) return ground;
            floor = found;
            Material look = found && found.TryGetComponent(out Renderer surface) ? surface.sharedMaterial : null;
            string named = look ? look.name : string.Empty;
            return ground = Has(named, "Grass") ? Ground.Grass : Has(named, "Dirt") || Has(named, "Soil") ? Ground.Dirt
                : Has(named, "Metal") || Has(named, "Rust") ? Ground.Metal : Ground.Hard;
        }

        private static bool Has(string text, string word) => text.IndexOf(word, System.StringComparison.OrdinalIgnoreCase) >= 0;

        // Crouched steps and sprinting were recorded on concrete only.
        private SoundCue Cue(float pace)
        {
            if (her.IsCrouching) return SoundCue.MorganStepCrouch;
            bool runs = pace >= RunPace;
            return Below() switch
            {
                Ground.Grass => runs ? SoundCue.MorganStepGrassRun : SoundCue.MorganStepGrassWalk,
                Ground.Dirt => runs ? SoundCue.MorganStepDirtRun : SoundCue.MorganStepDirtWalk,
                Ground.Metal => runs ? SoundCue.MorganStepMetalRun : SoundCue.MorganStepMetalWalk,
                _ => pace >= SprintPace ? SoundCue.MorganStepSprint : runs ? SoundCue.MorganStepRun : SoundCue.MorganStepWalk
            };
        }

        private void LateUpdate()
        {
            if (!her || Time.deltaTime <= 0f) return;
            bool tracks = feet.Tracks, down = tracks && feet.Step();
            float pace = her.Pace;
            if (!her.IsPlaced || her.State == CompanionState.Cinematic || pace < MinimumPace)
            {
                stepTimer = 0f;
                return;
            }
            if (!tracks)
            {
                stepTimer += Time.deltaTime;
                down = stepTimer >= (her.IsCrouching ? CrouchInterval : pace >= SprintPace ? SprintInterval : pace >= RunPace ? RunInterval : WalkInterval);
                if (down) stepTimer = 0f;
            }
            if (down && AudioDirector.Instance)
                AudioDirector.Instance.Play(Cue(pace), transform.position + Vector3.up * 0.05f, null);
        }
    }
}
