using TheLastSignal.AI;
using TheLastSignal.Player;
using UnityEngine;

namespace TheLastSignal.Combat
{
    /// <summary>Visuals only. One world-space particle pool and two reusable light pulses per player.</summary>
    // After PlayerAimPose has laid the barrel on the view, so that a flash that waited for it starts at its end.
    [DisallowMultipleComponent, DefaultExecutionOrder(100)]
    public sealed class WeaponFeedback : MonoBehaviour
    {
        private Weapon weapon;
        private AxeMelee axe;
        private PlayerCamera view;
        private Inventory inventory;
        private WeaponSocketRig sockets;
        private BottleThrower thrower;
        private Transform axePivot, standIn, medkitPivot, bottlePivot;
        private float swungAt = -1f, healedAt = -1f, thrownAt = -1f;
        private ParticleSystem bursts;
        private Material burstMaterial, metal, kitWhite, kitRed;
        private Light muzzleLight, hitLight;
        private float firedAt = -1f, flashedAt = -1f, hitAt = -1f;
        // A shot from the hip leaves before the hand has come up, and sometimes while the body still faces elsewhere. Its flash
        // waits these few frames for the barrel, so it never points away from the shot. The shot itself, its sound and the
        // kick of the camera wait for nothing.
        private const float FlashWithin = 25f, FlashPatience = 0.16f;
        private bool flashDue;
        private readonly System.Random variation = new(412);
        public Transform WeaponPivot { get; private set; }

        private Transform pistolGrip, medkitGrip;
        private Vector3 pistolGripOffset;

        private void Awake()
        {
            weapon = GetComponent<Weapon>();
            axe = GetComponent<AxeMelee>();
            view = GetComponent<PlayerCamera>();
            inventory = GetComponent<Inventory>();
            thrower = GetComponent<BottleThrower>();
            if (!view || !view.CameraTarget || !weapon || !inventory)
            {
                enabled = false;
                return;
            }
            // The pivot stays on for good: shot effects start there. Only the stand-in body under it comes and goes.
            WeaponPivot = Child("WeaponPivot", view.CameraTarget);
            standIn = Child("Stand-in pistol", WeaponPivot);
            BuildSidearm();
            standIn.gameObject.SetActive(false);
            BuildAxe();
            BuildMedkit();
            BuildBottle();
            muzzleLight = Pulse("Muzzle light", new Color(1f, 0.55f, 0.18f), 2.6f);
            hitLight = Pulse("Hit light", new Color(1f, 0.26f, 0.12f), 1.1f);
            BuildPool();
        }

        private static Transform Child(string label, Transform parent)
        {
            Transform child = new GameObject(label).transform;
            child.SetParent(parent, false);
            return child;
        }

        // A collider-free stand-in on the capsule. A future mesh can use the same pivot without touching the rig.
        private void BuildSidearm()
        {
            metal = Paint(new Color(0.24f, 0.25f, 0.27f), 0.35f, 0.47f);
            void Part(string label, Vector3 position, Vector3 scale, float tilt = 0f) =>
                Box(label, standIn, position, scale, metal, tilt);
            Part("Slide", new Vector3(0, 0, 0.09f), new Vector3(0.056f, 0.064f, 0.27f));
            Part("Frame", new Vector3(0, -0.044f, 0.072f), new Vector3(0.05f, 0.028f, 0.225f));
            Part("Grip", new Vector3(0, -0.10f, 0), new Vector3(0.054f, 0.14f, 0.076f), 14f);
            Part("Rear left", new Vector3(-0.019f, 0.039f, -0.02f), new Vector3(0.015f, 0.014f, 0.022f));
            Part("Rear right", new Vector3(0.019f, 0.039f, -0.02f), new Vector3(0.015f, 0.014f, 0.022f));
            Part("Sight", new Vector3(0, 0.04f, 0.19f), new Vector3(0.012f, 0.016f, 0.024f));
        }

        private static Material Paint(Color color, float metallic, float smoothness)
        {
            Shader lit = Shader.Find("Universal Render Pipeline/Lit");
            if (!lit) return null;
            var material = new Material(lit);
            material.SetColor("_BaseColor", color);
            material.SetFloat("_Metallic", metallic);
            material.SetFloat("_Smoothness", smoothness);
            return material;
        }

        private static void Box(string label, Transform parent, Vector3 position, Vector3 scale, Material material, float tilt = 0f)
        {
            var cube = Resources.GetBuiltinResource<Mesh>("Cube.fbx");
            if (!cube || !material) return;
            Transform part = Child(label, parent);
            part.localPosition = position;
            part.localRotation = Quaternion.Euler(tilt, 0f, 0f);
            part.localScale = scale;
            part.gameObject.AddComponent<MeshFilter>().sharedMesh = cube;
            part.gameObject.AddComponent<MeshRenderer>().sharedMaterial = material;
        }

        // Stand-in first aid box, until WeaponSocketRig has a real one: grip at the origin, front towards +Z.
        private void BuildMedkit()
        {
            medkitPivot = Child("MedkitPivot", view.CameraTarget);
            kitWhite = Paint(new Color(0.83f, 0.84f, 0.82f), 0f, 0.35f);
            kitRed = Paint(new Color(0.72f, 0.05f, 0.05f), 0f, 0.35f);
            Box("Case", medkitPivot, new Vector3(0f, -0.09f, 0f), new Vector3(0.25f, 0.17f, 0.1f), kitWhite);
            Box("Handle", medkitPivot, new Vector3(0f, 0.01f, 0f), new Vector3(0.1f, 0.025f, 0.03f), kitRed);
            foreach (float side in new[] { -0.052f, 0.052f }) // the follow camera sees the back
            {
                Box("Cross", medkitPivot, new Vector3(0f, -0.09f, side), new Vector3(0.1f, 0.034f, 0.006f), kitRed);
                Box("Cross", medkitPivot, new Vector3(0f, -0.09f, side), new Vector3(0.034f, 0.1f, 0.006f), kitRed);
            }
            medkitPivot.gameObject.SetActive(false);
        }

        // Only the meshes of the thrown prefab. Its body, collider and script stay out of the hand.
        private void BuildBottle()
        {
            GameObject model = thrower ? thrower.BottleModel : null;
            if (!model) return;
            bottlePivot = Child("BottlePivot", view.CameraTarget);
            foreach (MeshFilter source in model.GetComponentsInChildren<MeshFilter>())
            {
                if (!source.TryGetComponent(out MeshRenderer look) || !look.enabled) continue;
                Transform part = Child(source.name, bottlePivot);
                part.localPosition = Quaternion.Inverse(model.transform.rotation) * (source.transform.position - model.transform.position);
                part.localRotation = Quaternion.Inverse(model.transform.rotation) * source.transform.rotation;
                part.localScale = source.transform.lossyScale;
                part.gameObject.AddComponent<MeshFilter>().sharedMesh = source.sharedMesh;
                part.gameObject.AddComponent<MeshRenderer>().sharedMaterials = look.sharedMaterials;
            }
            bottlePivot.gameObject.SetActive(false);
        }

        // The same swappable prefab as the pickup. It hangs on its own pivot, so a swing never moves the sidearm.
        private void BuildAxe()
        {
            if (!axe || !axe.HandVisual) return;
            axePivot = Child("AxePivot", view.CameraTarget);
            Instantiate(axe.HandVisual, axePivot, false);
            axePivot.gameObject.SetActive(false);
        }

        private Light Pulse(string label, Color color, float range)
        {
            var light = Child(label, transform).gameObject.AddComponent<Light>();
            light.type = LightType.Point;
            light.shadows = LightShadows.None;
            light.color = color;
            light.range = range;
            light.enabled = false;
            return light;
        }

        private void BuildPool()
        {
            var shader = Resources.Load<Shader>("CombatBurst");
            if (!shader)
            {
                Debug.LogError("Missing CombatBurst shader.", this);
                return;
            }
            burstMaterial = new Material(shader);
            bursts = Child("Combat bursts", transform).gameObject.AddComponent<ParticleSystem>();
            bursts.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = bursts.main;
            main.playOnAwake = false;
            main.maxParticles = 64;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.cullingMode = ParticleSystemCullingMode.AlwaysSimulate;
            main.gravityModifier = 0.52f;
            var shape = bursts.shape;
            shape.enabled = false;
            var emission = bursts.emission;
            emission.enabled = false;
            var fade = bursts.colorOverLifetime;
            fade.enabled = true;
            var gradient = new Gradient();
            gradient.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(0.9f, 0.28f), new GradientAlphaKey(0f, 1f) });
            fade.color = gradient;
            bursts.GetComponent<ParticleSystemRenderer>().sharedMaterial = burstMaterial;
            bursts.Play();
        }

        private void OnEnable()
        {
            weapon.OnFired += Fire;
            weapon.Impact += Impact;
            inventory.OnKitUsed += HandleHealed;
            if (thrower) thrower.OnThrown += HandleThrown;
            if (axe)
            {
                axe.Impact += HandleMeleeImpact;
                axe.SwingStarted += HandleSwing;
                axe.SwingCancelled += HandleSwingCancelled;
            }
        }

        private void OnDisable()
        {
            if (axe)
            {
                axe.Impact -= HandleMeleeImpact;
                axe.SwingStarted -= HandleSwing;
                axe.SwingCancelled -= HandleSwingCancelled;
            }
            if (weapon)
            {
                weapon.OnFired -= Fire;
                weapon.Impact -= Impact;
            }
            if (inventory) inventory.OnKitUsed -= HandleHealed;
            if (thrower) thrower.OnThrown -= HandleThrown;
            if (!WeaponPivot) return;
            if (bursts) bursts.Clear();
            muzzleLight.enabled = hitLight.enabled = false;
            standIn.gameObject.SetActive(false);
            if (axePivot) axePivot.gameObject.SetActive(false);
            if (medkitPivot) medkitPivot.gameObject.SetActive(false);
            if (bottlePivot) bottlePivot.gameObject.SetActive(false);
            firedAt = flashedAt = hitAt = swungAt = healedAt = thrownAt = -1f;
            flashDue = false;
        }

        private void OnDestroy()
        {
            if (burstMaterial) Destroy(burstMaterial);
            if (metal) Destroy(metal);
            if (kitWhite) Destroy(kitWhite);
            if (kitRed) Destroy(kitRed);
        }

        private void LateUpdate()
        {
            if (!sockets) FindGrips(); // the rig may arrive together with the character model
            Show(standIn, WeaponSlot.Pistol, weapon.isActiveAndEnabled);
            Show(axePivot, WeaponSlot.Axe, axe && axe.isActiveAndEnabled);
            Show(medkitPivot, WeaponSlot.Medkit, true);
            Show(bottlePivot, WeaponSlot.Bottle, thrower && thrower.isActiveAndEnabled);
            Pose();
            PoseAxe();
            PoseItems();
            if (flashDue && (!BarrelAstray || Time.time - firedAt + Time.deltaTime * 0.5f >= FlashPatience)) Flash();
            float flash = Mathf.Clamp01(1f - (Time.time - flashedAt) / 0.065f);
            muzzleLight.enabled = flash > 0f;
            muzzleLight.intensity = 3.1f * flash * flash;
            float hit = Mathf.Clamp01(1f - (Time.time - hitAt) / 0.105f);
            hitLight.enabled = hit > 0f;
            hitLight.intensity = 0.35f * hit;
        }

        // Without a character the real models hang on two grips beside the camera target. No hand moves those, so they
        // take the motion of the stand-ins: kick, reload and healing. A socket on an animated hand is never touched.
        private void FindGrips()
        {
            sockets = GetComponent<WeaponSocketRig>();
            if (!sockets) return;
            pistolGrip = Fixed(sockets.HandSocketOf(WeaponSlot.Pistol));
            medkitGrip = Fixed(sockets.HandSocketOf(WeaponSlot.Medkit));
            if (pistolGrip) pistolGripOffset = pistolGrip.localPosition - PistolRest;

            Transform Fixed(Transform grip) => grip && grip.IsChildOf(view.CameraTarget) ? grip : null;
        }

        // A rigged model carries its own weapons on sockets. Never draw the stand-in next to it.
        private void Show(Transform pivot, WeaponSlot slot, bool usable)
        {
            if (!pivot) return;
            WeaponSlot held = sockets ? sockets.Equipped : inventory.Equipped;
            bool visible = usable && held == slot && !(sockets && sockets.ShowsInHand(slot));
            if (pivot.gameObject.activeSelf != visible) pivot.gameObject.SetActive(visible);
        }

        private void HandleSwing() => swungAt = Time.time;
        private void HandleSwingCancelled() => swungAt = -1f;
        private void HandleHealed() => healedAt = Time.time;
        private void HandleThrown(ThrownProjectile projectile) => thrownAt = Time.time;

        // Held low beside the body. Healing brings the box to the chest, and the next bottle comes up after a throw.
        private void PoseItems()
        {
            float heal = healedAt < 0f ? 0f : Mathf.Sin(Mathf.PI * Mathf.Clamp01((Time.time - healedAt) / 0.5f));
            medkitPivot.SetLocalPositionAndRotation(new Vector3(0.44f - 0.12f * heal, -0.34f + 0.16f * heal, 0.24f),
                Quaternion.Euler(6f - 24f * heal, -12f, 0f));
            if (medkitGrip) medkitGrip.SetPositionAndRotation(medkitPivot.position, medkitPivot.rotation);
            if (!bottlePivot) return;
            float draw = thrownAt < 0f ? 1f : Mathf.SmoothStep(0f, 1f, (Time.time - thrownAt) / 0.45f);
            // Aiming lifts it beside the head, leaning back. A stand-in for the arm that a rigged character will move.
            float raise = view.AimWeight * draw;
            bottlePivot.SetLocalPositionAndRotation(new Vector3(0.44f - 0.02f * raise, -0.62f + 0.34f * draw + 0.1f * raise, 0.22f - 0.14f * raise),
                Quaternion.Euler(14f - 48f * raise, 0f, -10f));
        }

        private readonly struct AxePose
        {
            public readonly Vector3 Position;
            public readonly Quaternion Rotation;

            public AxePose(Vector3 position, Vector3 euler) : this(position, Quaternion.Euler(euler)) { }

            public AxePose(Vector3 position, Quaternion rotation)
            {
                Position = position;
                Rotation = rotation;
            }
        }

        // Kept clear of the body's right side: seen from the follow camera a straight chop hides behind the player.
        private static readonly AxePose AxeRest = new(new Vector3(0.52f, -0.5f, 0.2f), new Vector3(20f, 0f, -32f));
        private static readonly AxePose AxeRaised = new(new Vector3(0.52f, 0.05f, 0.05f), new Vector3(-20f, 0f, -12f));

        private static readonly Vector3 Shoulder = new(0.4f, -0.12f, -0.05f);
        private const float AxeLength = 0.55f, ArmLength = 0.5f;

        // At the damage frame the head lies on what the crosshair covers. The hand reaches out from the shoulder as far
        // as the target allows, so a close target is not already behind the grip. The edge leads, down from the right.
        private AxePose Struck()
        {
            Vector3 handle = axePivot.parent.InverseTransformPoint(axe.Contact) - Shoulder;
            float distance = handle.magnitude;
            handle = distance < 0.1f || handle.z < 0.05f ? Vector3.forward : handle / distance;
            Vector3 grip = Shoulder + handle * Mathf.Clamp(distance - AxeLength, 0f, ArmLength);
            Vector3 edge = Vector3.ProjectOnPlane(new Vector3(-0.55f, -1f, 0f), handle);
            return new AxePose(grip, Quaternion.LookRotation(edge, handle));
        }

        // Raise, chop so the edge arrives with the damage frame, then return before the next swing is allowed.
        private void PoseAxe()
        {
            if (!axePivot) return;
            float windup = Mathf.Max(0.05f, axe.Windup), raise = windup * 0.65f;
            float t = swungAt < 0f ? float.PositiveInfinity : Time.time - swungAt;
            AxePose struck = t < axe.Cooldown ? Struck() : AxeRest;
            if (t < raise)
                Blend(AxeRest, AxeRaised, Mathf.SmoothStep(0f, 1f, t / raise));
            else if (t < windup)
            {
                float chop = (t - raise) / (windup - raise);
                Blend(AxeRaised, struck, chop * chop);
            }
            else if (t < axe.Cooldown)
                Blend(struck, AxeRest, Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(windup + 0.08f, axe.Cooldown, t)));
            else
                Blend(AxeRest, AxeRest, 0f);

            void Blend(in AxePose from, in AxePose to, float k) => axePivot.SetLocalPositionAndRotation(
                Vector3.Lerp(from.Position, to.Position, k), Quaternion.Slerp(from.Rotation, to.Rotation, k));
        }

        private static readonly Vector3 PistolRest = new(0.405f, -0.24f, 0.18f);

        private void Pose()
        {
            float kick = Mathf.Exp(-Mathf.Max(0f, Time.time - firedAt) * 19f);
            float lower = Mathf.Sin(Mathf.PI * weapon.ReloadProgress);
            WeaponPivot.localPosition = PistolRest + new Vector3(0f, 0.12f * view.AimWeight - 0.17f * lower, -0.07f * kick);
            WeaponPivot.localRotation = Quaternion.Euler(28f * lower - 9f * kick, 0f, -18f * lower);
            if (pistolGrip) pistolGrip.SetPositionAndRotation(WeaponPivot.TransformPoint(pistolGripOffset), WeaponPivot.rotation);
        }

        private void Fire()
        {
            Pose();
            firedAt = Time.time;
            flashDue = true; // LateUpdate of this same frame: only then is the hand where the picture shows it
        }

        private bool BarrelAstray => sockets && sockets.MuzzleInHand is { } barrel && barrel &&
            Vector3.Angle(barrel.forward, view.CameraTarget.forward) > FlashWithin;

        private void Flash()
        {
            flashDue = false;
            // The barrel that is drawn in the hand flashes: the real model's when it has one, else the stand-in's.
            Transform barrel = sockets ? sockets.MuzzleInHand : null;
            Vector3 muzzle = barrel ? barrel.position : WeaponPivot.TransformPoint(Vector3.forward * 0.24f);
            Vector3 forward = barrel ? barrel.forward : WeaponPivot.forward;
            flashedAt = Time.time;
            muzzleLight.transform.position = muzzle;
            Emit(muzzle, forward * 0.9f, 0.21f, 0.055f, new Color(1f, 0.78f, 0.31f));
            for (int i = 0; i < 5; i++)
            {
                Vector3 direction = forward + Scatter() * 0.48f;
                Emit(muzzle + direction * 0.07f, direction * 2.2f, 0.145f, 0.067f, new Color(1f, 0.37f, 0.06f));
            }
            // The smoke is gone 0.31 s after the shot, also when the flash had to wait.
            float smoke = Mathf.Max(0.1f, 0.31f - (Time.time - firedAt) - Time.deltaTime);
            Emit(muzzle, forward * 0.8f + Vector3.up, 0.26f, smoke, new Color(0.56f, 0.54f, 0.5f, 0.34f));
        }

        private void HandleMeleeImpact(RaycastHit hit, bool lethal) => Impact(hit, true);

        private void Impact(RaycastHit hit, bool damaged)
        {
            bool npc = damaged && hit.collider && hit.collider.GetComponentInParent<NpcBrain>();
            Vector3 point = hit.point + hit.normal * 0.025f;
            if (npc)
            {
                hitAt = Time.time;
                hitLight.transform.position = point + hit.normal * 0.42f;
            }
            Color cloud = npc ? new Color(0.43f, 0.035f, 0.02f, 0.83f) : new Color(0.63f, 0.6f, 0.54f, 0.67f);
            Color fleck = npc ? new Color(0.56f, 0.065f, 0.035f) : new Color(0.93f, 0.65f, 0.31f);
            Emit(point, hit.normal * 0.48f + Vector3.up * 0.65f, 0.4f, 0.26f, cloud);
            for (int i = 0; i < 9; i++)
            {
                Vector3 direction = hit.normal + Scatter() * 0.86f;
                Emit(point, direction * (npc ? 1.45f : 2.4f), npc ? 0.075f : 0.04f, 0.12f + 0.014f * i, fleck);
            }
        }

        private float Signed() => (float)variation.NextDouble() * 2f - 1f;
        private Vector3 Scatter() => new Vector3(Signed(), Signed(), Signed()).normalized;

        private void Emit(Vector3 point, Vector3 velocity, float size, float life, Color color)
        {
            if (!bursts) return;
            bursts.Emit(new ParticleSystem.EmitParams
            {
                position = point, velocity = velocity, startSize = size, startColor = color,
                startLifetime = life, rotation = Signed() * 180f
            }, 1);
        }
    }
}
