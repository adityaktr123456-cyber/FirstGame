using System.Collections;
using UnityEngine;

#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

namespace FirstGame.Player
{
    /// <summary>
    /// Snappy 3-hit sword combo with a procedural swing and Swordigo-style trail arc.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class SwordCombat : MonoBehaviour
    {
        [Header("References")]
        [SerializeField] Transform weaponPivot;
        [SerializeField] Transform swordTip;
        [SerializeField] TrailRenderer trail;

        [Header("Combo")]
        [SerializeField, Min(0.05f)] float comboResetTime = 0.9f;

        [Header("Hitbox")]
        [SerializeField] Vector3 hitboxCenter = new Vector3(0f, 1.0f, 1.0f);
        [SerializeField] Vector3 hitboxHalfExtents = new Vector3(0.75f, 0.7f, 0.9f);
        [SerializeField] LayerMask hitMask = ~0;

        struct Swing
        {
            public float duration;
            public Vector3 startEuler;
            public Vector3 endEuler;
            public float lunge;
            public string label;
        }

        Swing[] swings;
        Coroutine attackRoutine;
        int comboIndex;
        float lastAttackTime = -999f;
        bool hitWindowOpen;
        Quaternion pivotRestLocalRotation;
        Vector3 pivotRestLocalPosition;
        static Material trailMaterial;

        public bool IsAttacking { get; private set; }
        /// <summary>Normalized 0..1 progress through current swing (0 when idle).</summary>
        public float AttackProgress { get; private set; }
        /// <summary>Current combo step 1-3 during attack, else 0.</summary>
        public int CurrentComboStep { get; private set; }

        void Awake()
        {
            EnsureSetup();
            BuildSwings();
        }

        void Update()
        {
            if (AttackPressedThisFrame()) TriggerAttack();
        }

        bool AttackPressedThisFrame()
        {
#if ENABLE_INPUT_SYSTEM
            if (Keyboard.current != null && (Keyboard.current.fKey.wasPressedThisFrame || Keyboard.current.jKey.wasPressedThisFrame))
                return true;
#endif
#if ENABLE_LEGACY_INPUT_MANAGER
            if (Input.GetKeyDown(KeyCode.F) || Input.GetKeyDown(KeyCode.J)) return true;
#endif
            return false;
        }

        public void TriggerAttack()
        {
            if (weaponPivot == null) EnsureSetup();
            if (weaponPivot == null) return;

            if (Time.time - lastAttackTime > comboResetTime) comboIndex = 0;
            lastAttackTime = Time.time;

            Swing swing = swings[Mathf.Clamp(comboIndex, 0, swings.Length - 1)];
            int shownIndex = comboIndex + 1;
            comboIndex = (comboIndex + 1) % swings.Length;

            if (attackRoutine != null) StopCoroutine(attackRoutine);
            attackRoutine = StartCoroutine(SwingRoutine(swing, shownIndex));
        }

        IEnumerator SwingRoutine(Swing swing, int hitNumber)
        {
            IsAttacking = true;
            CurrentComboStep = hitNumber;
            AttackProgress = 0f;
            hitWindowOpen = true;
            EnableTrail(true);
            Debug.Log("ATK Combo Hit " + hitNumber + "/" + swings.Length);

            float elapsed = 0f;
            bool hitboxFired = false;
            while (elapsed < swing.duration)
            {
                elapsed += Time.deltaTime;
                float t = Mathf.Clamp01(elapsed / swing.duration);
                AttackProgress = t;
                // Snappy ease-in/out for a sword feel.
                float eased = Mathf.Sin(t * Mathf.PI * 0.5f);
                float recover = t > 0.75f ? Mathf.InverseLerp(0.75f, 1f, t) : 0f;

                Vector3 euler = Vector3.Lerp(swing.startEuler, swing.endEuler, eased);
                weaponPivot.localRotation = Quaternion.Euler(euler);
                weaponPivot.localPosition = pivotRestLocalPosition + new Vector3(0f, 0f, swing.lunge * Mathf.Sin(t * Mathf.PI)) * (1f - recover);

                // Fire overlap hitbox once around mid-swing.
                if (!hitboxFired && t >= 0.35f)
                {
                    FireHitbox(hitNumber);
                    hitboxFired = true;
                }

                yield return null;
            }

            hitWindowOpen = false;
            EnableTrail(false);
            weaponPivot.localRotation = pivotRestLocalRotation;
            weaponPivot.localPosition = pivotRestLocalPosition;
            IsAttacking = false;
            AttackProgress = 0f;
            CurrentComboStep = 0;
            attackRoutine = null;
        }

        void FireHitbox(int hitNumber)
        {
            Vector3 center = transform.TransformPoint(hitboxCenter);
            Collider[] hits = Physics.OverlapBox(center, hitboxHalfExtents, transform.rotation, hitMask, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < hits.Length; i++)
            {
                Collider hit = hits[i];
                if (hit == null) continue;
                if (hit.transform == transform || hit.transform.IsChildOf(transform)) continue;
                // Ready for enemy damage hookup later.
                hit.SendMessage("TakeDamage", 10 + hitNumber * 5, SendMessageOptions.DontRequireReceiver);
            }
        }

        void EnableTrail(bool enabled)
        {
            if (trail == null) return;
            trail.emitting = enabled;
            if (enabled) trail.Clear();
        }

        void BuildSwings()
        {
            swings = new Swing[]
            {
                new Swing { duration = 0.22f, startEuler = new Vector3(-10f,  70f,  25f), endEuler = new Vector3( 20f, -75f, -35f), lunge = 0.08f, label = "Hit1" },
                new Swing { duration = 0.22f, startEuler = new Vector3( 15f, -70f, -20f), endEuler = new Vector3(-10f,  75f,  35f), lunge = 0.10f, label = "Hit2" },
                new Swing { duration = 0.28f, startEuler = new Vector3(-80f,  20f,  10f), endEuler = new Vector3( 75f, -10f, -10f), lunge = 0.20f, label = "Hit3" },
            };
        }

        public void EnsureSetup()
        {
            if (weaponPivot == null)
            {
                Transform found = transform.Find("CharacterVisual/WeaponPivot");
                if (found == null)
                {
                    // Try to discover by name.
                    foreach (Transform t in GetComponentsInChildren<Transform>(true))
                    {
                        if (t.name == "WeaponPivot") { found = t; break; }
                    }
                }
                weaponPivot = found;
            }

            if (swordTip == null && weaponPivot != null)
            {
                Transform tip = weaponPivot.Find("SwordTip");
                if (tip == null)
                {
                    GameObject tipObj = new GameObject("SwordTip");
                    tipObj.transform.SetParent(weaponPivot, false);
                    tipObj.transform.localPosition = new Vector3(0f, 1.0f, 0f);
                    tip = tipObj.transform;
                }
                swordTip = tip;
            }

            if (trail == null && swordTip != null)
            {
                trail = swordTip.GetComponent<TrailRenderer>();
                if (trail == null) trail = swordTip.gameObject.AddComponent<TrailRenderer>();
                ConfigureTrail(trail);
            }

            if (weaponPivot != null)
            {
                pivotRestLocalRotation = weaponPivot.localRotation;
                pivotRestLocalPosition = weaponPivot.localPosition;
            }
        }

        static void ConfigureTrail(TrailRenderer tr)
        {
            tr.time = 0.18f;
            tr.minVertexDistance = 0.02f;
            tr.emitting = false;
            tr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            tr.receiveShadows = false;
            tr.alignment = LineAlignment.View;
            tr.startWidth = 0.55f;
            tr.endWidth = 0.0f;
            tr.numCornerVertices = 4;
            tr.numCapVertices = 4;

            Gradient gradient = new Gradient();
            gradient.SetKeys(
                new GradientColorKey[]
                {
                    new GradientColorKey(new Color(1f, 0.96f, 0.76f, 1f), 0f),   // #FFF4C2
                    new GradientColorKey(new Color(1f, 0.48f, 0.12f, 1f), 0.65f), // #FF7A1F
                    new GradientColorKey(new Color(1f, 0.35f, 0.08f, 1f), 1f),
                },
                new GradientAlphaKey[]
                {
                    new GradientAlphaKey(0.95f, 0f),
                    new GradientAlphaKey(0.55f, 0.35f),
                    new GradientAlphaKey(0f, 1f),
                }
            );
            tr.colorGradient = gradient;

            tr.material = GetTrailMaterial();
        }

        static Material GetTrailMaterial()
        {
            if (trailMaterial != null) return trailMaterial;
            Shader shader = Shader.Find("Universal Render Pipeline/Particles/Unlit");
            if (shader == null) shader = Shader.Find("Particles/Standard Unlit");
            if (shader == null) shader = Shader.Find("Sprites/Default");
            trailMaterial = new Material(shader);
            trailMaterial.name = "SwordTrail_URP_Unlit_Additive";
            if (trailMaterial.HasProperty("_Surface")) trailMaterial.SetFloat("_Surface", 1f); // transparent
            if (trailMaterial.HasProperty("_Blend")) trailMaterial.SetFloat("_Blend", 1f);   // additive
            if (trailMaterial.HasProperty("_BaseColor")) trailMaterial.SetColor("_BaseColor", Color.white);
            if (trailMaterial.HasProperty("_Color")) trailMaterial.SetColor("_Color", Color.white);
            trailMaterial.renderQueue = 3000;
            return trailMaterial;
        }

        void OnDrawGizmosSelected()
        {
            Gizmos.color = new Color(1f, 0.6f, 0.1f, 0.25f);
            Matrix4x4 matrix = Matrix4x4.TRS(transform.TransformPoint(hitboxCenter), transform.rotation, Vector3.one);
            Gizmos.matrix = matrix;
            Gizmos.DrawCube(Vector3.zero, hitboxHalfExtents * 2f);
            Gizmos.matrix = Matrix4x4.identity;
        }
    }
}
