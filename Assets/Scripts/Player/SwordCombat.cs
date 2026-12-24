using UnityEngine;

#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

namespace FirstGame.Player
{
    /// <summary>
    /// 3-hit side-view sword combo. Owns the attack angles, places the sword in the hand
    /// and draws a Swordigo-style slash arc.
    /// Angles (side plane): 0 = down, 90 = forward, 180 = up, 270 = behind.
    /// </summary>
    [DisallowMultipleComponent]
    [DefaultExecutionOrder(200)] // runs after ProceduralCharacterAnimator has posed the arm
    public sealed class SwordCombat : MonoBehaviour
    {
        [Header("References")]
        [SerializeField] Transform weaponPivot;
        [SerializeField] Transform swordTip;
        [SerializeField] ProceduralCharacterAnimator animator;

        [Header("Combo")]
        [SerializeField, Min(0.05f)] float comboResetTime = 0.9f;
        [SerializeField] float idleBladeAngle = 70f;   // held forward and slightly down
        [SerializeField] float wristAngle = 15f;       // blade leads the arm a little

        [Header("Slash arc")]
        [SerializeField] Material arcMaterial;         // optional, must use vertex colours
        [SerializeField, Range(30f, 250f)] float arcLength = 170f;
        [SerializeField, Range(0f, 0.9f)] float arcInner = 0.45f;
        [SerializeField] float arcFadeTime = 0.12f;
        [SerializeField] Color arcHead = new Color(1f, 0.96f, 0.76f, 0.9f);
        [SerializeField] Color arcTail = new Color(1f, 0.55f, 0.15f, 0f);

        [Header("Hitbox")]
        [SerializeField] Vector3 hitboxCenter = new Vector3(0f, 1.0f, 1.0f);
        [SerializeField] Vector3 hitboxHalfExtents = new Vector3(0.75f, 0.7f, 0.9f);
        [SerializeField] LayerMask hitMask = ~0;

        struct Swing
        {
            public float duration, start, end;
            public Swing(float d, float s, float e) { duration = d; start = s; end = e; }
        }

        static readonly Swing[] Swings =
        {
            new Swing(0.22f, 200f, 35f),   // overhead slash down
            new Swing(0.22f, 35f, 195f),   // rising slash
            new Swing(0.30f, 240f, 25f),   // heavy chop
        };

        const int Segments = 32;

        Swing swing;
        int comboIndex;
        float elapsed, lastAttackTime = -999f, fade;
        bool hitFired, queued;
        Quaternion pivotRestRotation;

        Mesh arcMesh;
        GameObject arcObject;
        Material ownedMaterial;
        readonly Vector3[] verts = new Vector3[(Segments + 1) * 2];
        readonly Color[] colors = new Color[(Segments + 1) * 2];

        public bool IsAttacking { get; private set; }
        public float AttackProgress { get; private set; }
        public int CurrentComboStep { get; private set; }
        /// <summary>Arm angle of the current (or just finished) swing.</summary>
        public float ArmAngle { get; private set; }
        /// <summary>1 while attacking, fades to 0 afterwards.</summary>
        public float AttackWeight { get; private set; }

        void Awake()
        {
            EnsureSetup();
            BuildArc();
        }

        void OnDisable()
        {
            IsAttacking = queued = false;
            AttackWeight = fade = AttackProgress = 0f;
            CurrentComboStep = 0;
            if (arcMesh != null) arcMesh.Clear();
        }

        void OnDestroy()
        {
            if (arcObject != null) Destroy(arcObject);
            if (arcMesh != null) Destroy(arcMesh);
            if (ownedMaterial != null) Destroy(ownedMaterial);
        }

        void Update()
        {
            if (AttackPressed()) TriggerAttack();

            if (!IsAttacking)
            {
                AttackWeight = Mathf.MoveTowards(AttackWeight, 0f, Time.deltaTime / 0.15f);
                fade = Mathf.MoveTowards(fade, 0f, Time.deltaTime / Mathf.Max(0.01f, arcFadeTime));
                return;
            }

            elapsed += Time.deltaTime;
            float t = Mathf.Clamp01(elapsed / swing.duration);
            AttackProgress = t;
            // Fast start, soft finish.
            ArmAngle = Mathf.Lerp(swing.start, swing.end, 1f - Mathf.Pow(1f - t, 3f));

            if (!hitFired && t >= 0.35f) { hitFired = true; FireHitbox(CurrentComboStep); }

            if (t >= 1f)
            {
                IsAttacking = false;
                AttackProgress = 0f;
                CurrentComboStep = 0;
                if (queued) { queued = false; StartSwing(); }
            }
        }

        bool AttackPressed()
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

        /// <summary>Also call this from an on-screen attack button.</summary>
        public void TriggerAttack()
        {
            if (IsAttacking) { if (AttackProgress > 0.4f) queued = true; return; }
            StartSwing();
        }

        void StartSwing()
        {
            if (Time.time - lastAttackTime > comboResetTime) comboIndex = 0;
            lastAttackTime = Time.time;

            swing = Swings[comboIndex];
            CurrentComboStep = comboIndex + 1;
            comboIndex = (comboIndex + 1) % Swings.Length;

            elapsed = AttackProgress = 0f;
            ArmAngle = swing.start;
            AttackWeight = fade = 1f;
            IsAttacking = true;
            hitFired = false;
        }

        void LateUpdate()
        {
            if (weaponPivot == null || swordTip == null || animator == null) return;
            Transform root = animator.CharacterRoot;

            // Keep the sword in the hand and point it along the blade angle.
            if (animator.RightHand != null) weaponPivot.position = animator.RightHand.position;
            float angle = Mathf.Lerp(idleBladeAngle, ArmAngle + wristAngle * Mathf.Sign(swing.end - swing.start), AttackWeight);
            weaponPivot.localRotation = pivotRestRotation;
            Vector3 blade = swordTip.position - weaponPivot.position;
            if (blade.sqrMagnitude > 0.0001f)
                weaponPivot.rotation = Quaternion.FromToRotation(blade, Direction(root, angle)) * weaponPivot.rotation;

            DrawArc(root, angle);
        }

        static Vector3 Direction(Transform root, float degrees)
        {
            float r = degrees * Mathf.Deg2Rad;
            return root.rotation * new Vector3(0f, -Mathf.Cos(r), Mathf.Sin(r));
        }

        void BuildArc()
        {
            arcObject = new GameObject("SlashArc");
            arcMesh = new Mesh();
            arcMesh.MarkDynamic();
            arcObject.AddComponent<MeshFilter>().sharedMesh = arcMesh;

            var renderer = arcObject.AddComponent<MeshRenderer>();
            Material material = arcMaterial;
            if (material == null) material = ownedMaterial = new Material(Shader.Find("Sprites/Default"));
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.receiveShadows = false;
        }

        void DrawArc(Transform root, float bladeAngle)
        {
            if (arcMesh == null) return;
            if (fade <= 0f) { arcMesh.Clear(); return; }

            Transform shoulder = animator.RightShoulder;
            Vector3 center = shoulder != null ? shoulder.position : weaponPivot.position;
            float radius = Vector3.Distance(center, swordTip.position);

            float wrist = wristAngle * Mathf.Sign(swing.end - swing.start);
            float head = IsAttacking ? bladeAngle : swing.end + wrist;
            float from = swing.start + wrist;
            float tail = head - Mathf.Clamp(head - from, -arcLength, arcLength);

            for (int i = 0; i <= Segments; i++)
            {
                float k = i / (float)Segments; // 0 = tail, 1 = blade
                Vector3 dir = Direction(root, Mathf.Lerp(tail, head, k));
                Color c = Color.Lerp(arcTail, arcHead, k);
                c.a *= fade;
                verts[i * 2] = center + dir * radius * Mathf.Lerp(0.95f, arcInner, k);
                verts[i * 2 + 1] = center + dir * radius;
                colors[i * 2] = new Color(c.r, c.g, c.b, c.a * 0.15f);
                colors[i * 2 + 1] = c;
            }

            arcMesh.Clear();
            arcMesh.vertices = verts;
            arcMesh.colors = colors;
            var tris = new int[Segments * 6];
            for (int i = 0; i < Segments; i++)
            {
                int v = i * 2, n = i * 6;
                tris[n] = v; tris[n + 1] = v + 1; tris[n + 2] = v + 2;
                tris[n + 3] = v + 2; tris[n + 4] = v + 1; tris[n + 5] = v + 3;
            }
            arcMesh.triangles = tris;
            arcMesh.RecalculateBounds();
        }

        void FireHitbox(int hitNumber)
        {
            // Follows the facing direction of the visual.
            Transform root = animator != null ? animator.CharacterRoot : transform;
            Vector3 center = transform.position + root.rotation * hitboxCenter;
            Collider[] hits = Physics.OverlapBox(center, hitboxHalfExtents, root.rotation, hitMask, QueryTriggerInteraction.Ignore);
            foreach (Collider hit in hits)
            {
                if (hit.transform == transform || hit.transform.IsChildOf(transform)) continue;
                hit.SendMessage("TakeDamage", 10 + hitNumber * 5, SendMessageOptions.DontRequireReceiver);
            }
        }

        public void EnsureSetup()
        {
            if (animator == null) animator = GetComponentInChildren<ProceduralCharacterAnimator>(true);

            if (weaponPivot == null)
            {
                foreach (Transform t in GetComponentsInChildren<Transform>(true))
                    if (t.name == "WeaponPivot") { weaponPivot = t; break; }
            }
            if (weaponPivot == null) { Debug.LogWarning("[SwordCombat] WeaponPivot not found."); return; }

            if (swordTip == null) swordTip = weaponPivot.Find("SwordTip");
            if (swordTip == null)
            {
                swordTip = new GameObject("SwordTip").transform;
                swordTip.SetParent(weaponPivot, false);
                swordTip.localPosition = Vector3.up;
            }

            var oldTrail = swordTip.GetComponent<TrailRenderer>();
            if (oldTrail != null) oldTrail.enabled = false;

            pivotRestRotation = weaponPivot.localRotation;
        }

        void OnDrawGizmosSelected()
        {
            Gizmos.color = new Color(1f, 0.6f, 0.1f, 0.25f);
            Transform root = animator != null ? animator.CharacterRoot : transform;
            Gizmos.matrix = Matrix4x4.TRS(transform.position + root.rotation * hitboxCenter, root.rotation, Vector3.one);
            Gizmos.DrawCube(Vector3.zero, hitboxHalfExtents * 2f);
            Gizmos.matrix = Matrix4x4.identity;
        }
    }
}
