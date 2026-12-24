using UnityEngine;

namespace FirstGame.Player
{
    /// <summary>
    /// Procedural idle / walk / run / jump / attack poses for a humanoid visual.
    /// Every rest rotation is stored relative to characterRoot, so turning around is safe,
    /// and each limb follows its parent's rotation.
    /// </summary>
    [DisallowMultipleComponent]
    [DefaultExecutionOrder(100)]
    public sealed class ProceduralCharacterAnimator : MonoBehaviour
    {
        [Header("References")]
        [SerializeField] PlayerController player;
        [SerializeField] SwordCombat combat;
        [SerializeField] Transform characterRoot;
        [SerializeField] Transform hips;
        [SerializeField] Transform spine;
        [SerializeField] Transform head;
        [SerializeField] Transform leftUpperLeg;
        [SerializeField] Transform rightUpperLeg;
        [SerializeField] Transform leftLowerLeg;
        [SerializeField] Transform rightLowerLeg;
        [SerializeField] Transform leftFoot;
        [SerializeField] Transform rightFoot;
        [SerializeField] Transform leftUpperArm;
        [SerializeField] Transform rightUpperArm;
        [SerializeField] Transform leftLowerArm;
        [SerializeField] Transform rightLowerArm;
        [SerializeField] Transform leftHand;
        [SerializeField] Transform rightHand;

        [Header("Tuning")]
        [SerializeField] float walkSpeedForFullStride = 2.2f;
        [SerializeField] float runSpeedForFullStride = 5.5f;
        [SerializeField] float walkStrideDeg = 28f;
        [SerializeField] float runStrideDeg = 45f;
        [SerializeField] float armSwingDeg = 25f;
        [SerializeField] float idleBobAmount = 0.012f;
        [SerializeField] float idleBobSpeed = 2.2f;
        [SerializeField] float attackLeanDeg = 14f;
        [SerializeField] float armOutward = 0.25f; // how far arms sit from the body

        // A bone plus its rest rotation relative to the character root.
        struct Bone
        {
            public Transform t;
            public Quaternion rest;
        }

        Bone bSpine, bHead, lThigh, rThigh, lShin, rShin, lFoot, rFoot, lArm, rArm, lFore, rFore;
        Quaternion lArmDown, rArmDown, lForeDown, rForeDown;
        Quaternion lHandRest, rHandRest;
        Vector3 hipsRestPosition;
        float walkPhase, idlePhase;
        bool initialized;

        public Transform CharacterRoot { get { return characterRoot != null ? characterRoot : transform; } }
        public Transform RightShoulder { get { return rightUpperArm; } }
        public Transform RightHand { get { return rightHand; } }

        void Awake()
        {
            AutoBind();
            CaptureRestPose(); // once only, so re-enabling never captures an animated pose
        }

        void LateUpdate()
        {
            if (!initialized) CaptureRestPose();

            float dt = Time.deltaTime;
            idlePhase += dt * idleBobSpeed;

            bool grounded = player == null || player.IsGrounded;
            bool moving = player != null && player.IsMoving;
            bool sprinting = player != null && player.IsSprinting;
            float speed = player != null ? player.PlanarSpeed : 0f;

            float full = sprinting ? runSpeedForFullStride : walkSpeedForFullStride;
            float speed01 = Mathf.Clamp01(speed / Mathf.Max(0.1f, full));
            if (moving && grounded) walkPhase += dt * Mathf.Lerp(5f, sprinting ? 13f : 9f, speed01);

            float breathe = Mathf.Sin(idlePhase);
            float lThighDeg = 0f, rThighDeg = 0f, lKnee = 0f, rKnee = 0f;
            float lSwing = 5f + breathe * 2f, rSwing = 25f + breathe * 2f;
            float lElbow = 15f, rElbow = 35f;
            float lean = breathe * 1.2f;
            float bob = breathe * idleBobAmount;

            if (!grounded)
            {
                lThighDeg = 45f; rThighDeg = -15f; lKnee = 60f; rKnee = 35f;
                lSwing = -35f; rSwing = 30f; lElbow = 30f;
                lean = 6f; bob = 0f;
            }
            else if (moving)
            {
                float stride = Mathf.Lerp(8f, sprinting ? runStrideDeg : walkStrideDeg, speed01);
                float wave = Mathf.Sin(walkPhase);
                lThighDeg = wave * stride;
                rThighDeg = -lThighDeg;
                // Knee bends while that leg travels forward (off the ground).
                lKnee = 5f + Mathf.Max(0f, Mathf.Cos(walkPhase)) * stride * 1.2f;
                rKnee = 5f + Mathf.Max(0f, -Mathf.Cos(walkPhase)) * stride * 1.2f;
                lSwing = -wave * armSwingDeg * (sprinting ? 1.6f : 1f);
                rSwing = 30f + wave * armSwingDeg * 0.5f; // sword arm stays ready
                lElbow = sprinting ? 60f : 25f;
                lean = Mathf.Lerp(3f, sprinting ? 16f : 7f, speed01);
                bob = Mathf.Abs(Mathf.Cos(walkPhase)) * 0.025f * speed01;
            }

            // Attack overrides the sword arm and leans the body into the cut.
            float w = combat != null ? combat.AttackWeight : 0f;
            if (w > 0f)
            {
                rSwing = Mathf.Lerp(rSwing, combat.ArmAngle, w);
                rElbow = Mathf.Lerp(rElbow, 10f, w);
                lSwing = Mathf.Lerp(lSwing, -30f, w);
                lean = Mathf.Lerp(lean, attackLeanDeg, w * combat.AttackProgress);
            }

            if (hips != null) hips.localPosition = hipsRestPosition + hips.parent.InverseTransformVector(CharacterRoot.up * bob);

            // Parents first. Positive X = pitch forward for the torso, backward for limbs.
            Pose(bSpine, Pitch(lean));
            Pose(bHead, Pitch(lean * 0.3f));

            Pose(lThigh, Pitch(-lThighDeg));
            Pose(rThigh, Pitch(-rThighDeg));
            Pose(lShin, Pitch(-lThighDeg) * Pitch(lKnee));   // knees bend back
            Pose(rShin, Pitch(-rThighDeg) * Pitch(rKnee));
            Pose(lFoot, Pitch(-lThighDeg * 0.3f));
            Pose(rFoot, Pitch(-rThighDeg * 0.3f));

            Pose(lArm, Pitch(-lSwing) * lArmDown);
            Pose(rArm, Pitch(-rSwing) * rArmDown);
            Pose(lFore, Pitch(-lSwing) * Pitch(-lElbow) * lForeDown); // elbows bend forward
            Pose(rFore, Pitch(-rSwing) * Pitch(-rElbow) * rForeDown);
            if (leftHand != null) leftHand.localRotation = lHandRest;
            if (rightHand != null) rightHand.localRotation = rHandRest;
        }

        static Quaternion Pitch(float degrees) { return Quaternion.AngleAxis(degrees, Vector3.right); }

        void Pose(Bone bone, Quaternion delta)
        {
            if (bone.t != null) bone.t.rotation = CharacterRoot.rotation * delta * bone.rest;
        }

        Bone Capture(Transform t)
        {
            var bone = new Bone { t = t, rest = Quaternion.identity };
            if (t != null) bone.rest = Quaternion.Inverse(CharacterRoot.rotation) * t.rotation;
            return bone;
        }

        // Rotation that brings a limb segment from its rest direction to hanging down.
        // Works for both T-pose and A-pose rigs.
        Quaternion AlignDown(Transform from, Transform to, float side)
        {
            if (from == null || to == null) return Quaternion.identity;
            Vector3 dir = Quaternion.Inverse(CharacterRoot.rotation) * (to.position - from.position);
            if (dir.sqrMagnitude < 0.000001f) return Quaternion.identity;
            return Quaternion.FromToRotation(dir.normalized, new Vector3(side * armOutward, -1f, 0f).normalized);
        }

        void CaptureRestPose()
        {
            bSpine = Capture(spine); bHead = Capture(head);
            lThigh = Capture(leftUpperLeg); rThigh = Capture(rightUpperLeg);
            lShin = Capture(leftLowerLeg); rShin = Capture(rightLowerLeg);
            lFoot = Capture(leftFoot); rFoot = Capture(rightFoot);
            lArm = Capture(leftUpperArm); rArm = Capture(rightUpperArm);
            lFore = Capture(leftLowerArm); rFore = Capture(rightLowerArm);

            lArmDown = AlignDown(leftUpperArm, leftLowerArm, -1f);
            rArmDown = AlignDown(rightUpperArm, rightLowerArm, 1f);
            lForeDown = AlignDown(leftLowerArm, leftHand, -1f);
            rForeDown = AlignDown(rightLowerArm, rightHand, 1f);

            if (leftHand != null) lHandRest = leftHand.localRotation;
            if (rightHand != null) rHandRest = rightHand.localRotation;
            if (hips != null) hipsRestPosition = hips.localPosition;
            initialized = true;
        }

        public void AutoBind()
        {
            if (player == null) player = GetComponentInParent<PlayerController>();
            if (combat == null) combat = GetComponentInParent<SwordCombat>();
            if (characterRoot == null) characterRoot = transform;

            Transform[] all = GetComponentsInChildren<Transform>(true);
            if (hips == null) hips = FindBest(all, new[] { "hips", "hip", "pelvis" }, new[] { "mesh" });
            if (spine == null) spine = FindBest(all, new[] { "spine2", "spine1", "spine", "chest", "body2", "body1", "body" }, new[] { "mesh" });
            if (head == null) head = FindBest(all, new[] { "head" }, new[] { "mesh" });

            if (leftUpperLeg == null) leftUpperLeg = FindLeg(all, true, true);
            if (rightUpperLeg == null) rightUpperLeg = FindLeg(all, false, true);
            if (leftLowerLeg == null) leftLowerLeg = FindLeg(all, true, false);
            if (rightLowerLeg == null) rightLowerLeg = FindLeg(all, false, false);
            if (leftFoot == null) leftFoot = FindFoot(all, true);
            if (rightFoot == null) rightFoot = FindFoot(all, false);

            if (leftUpperArm == null) leftUpperArm = FindArm(all, true, true);
            if (rightUpperArm == null) rightUpperArm = FindArm(all, false, true);
            if (leftLowerArm == null) leftLowerArm = FindArm(all, true, false);
            if (rightLowerArm == null) rightLowerArm = FindArm(all, false, false);
            if (leftHand == null) leftHand = FindHand(all, true);
            if (rightHand == null) rightHand = FindHand(all, false);

            Debug.Log("[ProceduralCharacterAnimator] Right arm: upper=" + N(rightUpperArm) +
                      " lower=" + N(rightLowerArm) + " hand=" + N(rightHand));
        }

        static string N(Transform t) { return t != null ? t.name : "null"; }

        static string Norm(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            return s.ToLowerInvariant().Replace("_", "").Replace(" ", "").Replace(":", "").Replace("-", "").Replace(".", "");
        }

        static bool IsLeft(string n)
        {
            return n.Contains("left") || (n.StartsWith("l") && !n.StartsWith("lo"));
        }

        static bool IsRight(string n)
        {
            return n.Contains("right") || n.StartsWith("r");
        }

        static Transform FindBest(Transform[] all, string[] containsAny, string[] reject)
        {
            Transform best = null;
            int bestScore = 0;
            foreach (Transform t in all)
            {
                string n = Norm(t.name);
                bool rejected = false;
                foreach (string r in reject) if (n.Contains(r)) { rejected = true; break; }
                if (rejected) continue;
                int score = 0;
                for (int k = 0; k < containsAny.Length; k++) if (n.Contains(containsAny[k])) score += 100 - k * 5;
                if (score > bestScore) { bestScore = score; best = t; }
            }
            return best;
        }

        static Transform FindLeg(Transform[] all, bool left, bool upper)
        {
            Transform best = null; int bestScore = int.MinValue;
            foreach (Transform t in all)
            {
                string n = Norm(t.name);
                if (!(left ? IsLeft(n) : IsRight(n))) continue;
                if (n.Contains("arm") || n.Contains("hand") || n.Contains("shoulder") || n.Contains("weapon")) continue;
                int score = 0;
                if (upper)
                {
                    if (n.Contains("upleg") || n.Contains("upperleg") || n.Contains("thigh") || n.Contains("leg1")) score += 100;
                    if (n.Contains("leg") && !n.Contains("lower") && !n.Contains("shin") && !n.Contains("calf") && !n.Contains("foot")) score += 60;
                    if (n.Contains("knee") || n.Contains("lower") || n.Contains("shin") || n.Contains("calf") || n.Contains("foot")) score -= 100;
                }
                else
                {
                    if (n.Contains("lowerleg") || n.Contains("leg2") || n.Contains("shin") || n.Contains("calf") || n.Contains("knee")) score += 100;
                    if (n.Contains("leg") && !n.Contains("upper") && !n.Contains("thigh") && !n.Contains("foot")) score += 40;
                    if (n.Contains("thigh") || n.Contains("upper") || n.Contains("foot") || n.Contains("toe")) score -= 100;
                }
                if (score > bestScore) { bestScore = score; best = t; }
            }
            return bestScore >= 40 ? best : null;
        }

        static Transform FindFoot(Transform[] all, bool left)
        {
            Transform best = null; int bestScore = int.MinValue;
            foreach (Transform t in all)
            {
                string n = Norm(t.name);
                if (!(left ? IsLeft(n) : IsRight(n))) continue;
                int score = 0;
                if (n.Contains("foot")) score += 100;
                if (n.Contains("ankle")) score += 80;
                if (n.Contains("toe")) score -= 30;
                if (score > bestScore) { bestScore = score; best = t; }
            }
            return bestScore >= 50 ? best : null;
        }

        static Transform FindArm(Transform[] all, bool left, bool upper)
        {
            Transform best = null; int bestScore = int.MinValue;
            foreach (Transform t in all)
            {
                string n = Norm(t.name);
                if (!(left ? IsLeft(n) : IsRight(n))) continue;
                if (n.Contains("leg") || n.Contains("foot") || n.Contains("thigh") || n.Contains("shin") || n.Contains("calf")) continue;
                int score = 0;
                if (upper)
                {
                    if (n.Contains("upperarm") || n.Contains("arm1") || n.Contains("uparm")) score += 100;
                    if (n.Contains("shoulder")) score += 70;
                    if (n.Contains("arm") && !n.Contains("lower") && !n.Contains("fore") && !n.Contains("hand")) score += 60;
                    if (n.Contains("fore") || n.Contains("lower") || n.Contains("hand") || n.Contains("wrist")) score -= 100;
                }
                else
                {
                    if (n.Contains("lowerarm") || n.Contains("forearm") || n.Contains("arm2") || n.Contains("loarm")) score += 100;
                    if (n.Contains("arm") && !n.Contains("upper") && !n.Contains("shoulder")) score += 40;
                    if (n.Contains("hand") || n.Contains("wrist") || n.Contains("finger")) score -= 30;
                    if (n.Contains("upper") || n.Contains("shoulder")) score -= 100;
                }
                if (score > bestScore) { bestScore = score; best = t; }
            }
            return bestScore >= 40 ? best : null;
        }

        static Transform FindHand(Transform[] all, bool left)
        {
            Transform best = null; int bestScore = int.MinValue;
            foreach (Transform t in all)
            {
                string n = Norm(t.name);
                if (!(left ? IsLeft(n) : IsRight(n))) continue;
                if (n.Contains("leg") || n.Contains("foot") || n.Contains("thigh")) continue;
                int score = 0;
                if (n.Contains("hand")) score += 120;
                if (n.Contains("wrist")) score += 100;
                // 3DS rigs name the end hand bone r_arm4 / l_arm4.
                bool isArmChain = n.StartsWith("rarm") || n.StartsWith("larm");
                bool hasFurtherArm = false;
                foreach (Transform child in t)
                {
                    string cn = Norm(child.name);
                    if (cn.StartsWith("rarm") || cn.StartsWith("larm")) { hasFurtherArm = true; break; }
                }
                bool terminalArm = isArmChain && !hasFurtherArm;
                if (terminalArm) score += 140;
                if (isArmChain && n.Length > 4 && char.IsDigit(n[4])) score += (n[4] - '0') * 5;
                if (n.Contains("finger") || n.Contains("thumb")) score -= 40;
                if (n.Contains("arm") && !terminalArm) score -= 20;
                if (score > bestScore) { bestScore = score; best = t; }
            }
            return bestScore >= 60 ? best : null;
        }

        /// <summary>Public helper for editor tools.</summary>
        public static Transform FindRightHandBone(Transform root)
        {
            if (root == null) return null;
            Transform[] all = root.GetComponentsInChildren<Transform>(true);
            Transform hand = FindHand(all, false);
            return hand != null ? hand : FindArm(all, false, false);
        }
    }
}
