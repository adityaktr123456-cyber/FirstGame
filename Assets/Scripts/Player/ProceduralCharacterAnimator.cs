using UnityEngine;

namespace FirstGame.Player
{
    /// <summary>
    /// Lightweight procedural locomotion/idle animation for a humanoid character visual.
    /// Auto-finds bones by name and layers on top of SwordCombat (which animates the weapon pivot).
    /// Uses world-axis rotations so mirrored 3DS rigs swing legs/arms in opposite directions correctly.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class ProceduralCharacterAnimator : MonoBehaviour
    {
        [Header("References")]
        [SerializeField] PlayerController player;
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
        [SerializeField] Transform weaponPivot; // optional: for subtle ready sway only

        [Header("Tuning")]
        [SerializeField] float walkSpeedForFullStride = 2.2f;
        [SerializeField] float runSpeedForFullStride = 5.5f;
        [SerializeField] float walkStrideDeg = 22f;
        [SerializeField] float runStrideDeg = 34f;
        [SerializeField] float armSwingDeg = 18f;
        [SerializeField] float idleBobAmount = 0.012f;
        [SerializeField] float idleBobSpeed = 2.2f;
        [SerializeField] float idleSwayDeg = 2.5f;

        // Rest local rotations/positions (for hips/spine bob and fallback).
        Quaternion hipsRestLocal;
        Quaternion spineRestLocal;
        Quaternion headRestLocal;
        Vector3 hipsLocalPosRest;

        // Rest WORLD rotations for limbs (critical for mirrored 3DS rigs).
        Quaternion lUpperLegRestWorld;
        Quaternion rUpperLegRestWorld;
        Quaternion lLowerLegRestWorld;
        Quaternion rLowerLegRestWorld;
        Quaternion lFootRestWorld;
        Quaternion rFootRestWorld;
        Quaternion lUpperArmRestWorld;
        Quaternion rUpperArmRestWorld;
        Quaternion lLowerArmRestWorld;
        Quaternion rLowerArmRestWorld;
        Quaternion lHandRestWorld;
        Quaternion rHandRestWorld;

        float walkPhase;
        float idlePhase;
        bool initialized;

        void Awake()
        {
            AutoBind();
            CaptureRestPose();
        }

        void OnEnable()
        {
            AutoBind();
            CaptureRestPose();
        }

        void LateUpdate()
        {
            if (player == null) player = GetComponentInParent<PlayerController>();
            if (!initialized) CaptureRestPose();
            if (characterRoot == null) characterRoot = transform;

            float dt = Time.deltaTime;
            idlePhase += dt * idleBobSpeed;

            bool grounded = player == null ? true : player.IsGrounded;
            bool moving = player == null ? false : player.IsMoving;
            bool sprinting = player == null ? false : player.IsSprinting;
            float speed = player == null ? 0f : player.PlanarSpeed;

            // Smoothly advance walk phase based on actual movement speed.
            float speedForFull = sprinting ? runSpeedForFullStride : walkSpeedForFullStride;
            float speed01 = Mathf.Clamp01(speed / Mathf.Max(0.1f, speedForFull));
            float phaseRate = Mathf.Lerp(4f, sprinting ? 11f : 7.5f, speed01);
            if (moving && grounded) walkPhase += dt * phaseRate;
            else walkPhase = Mathf.Lerp(walkPhase, Mathf.Round(walkPhase / Mathf.PI) * Mathf.PI, dt * 4f); // settle

            ApplyIdleBob(moving);
            if (!grounded)
                ApplyAirborne();
            else if (moving)
                ApplyLocomotion(speed01, sprinting);
            else
                ApplyIdlePoseOnly();
        }

        void ApplyIdleBob(bool moving)
        {
            // Subtle breathing bob on hips.
            if (hips != null)
            {
                hips.localPosition = hipsLocalPosRest + new Vector3(0f, Mathf.Sin(idlePhase) * idleBobAmount * (moving ? 0.35f : 1f), 0f);
            }
        }

        void ApplyIdlePoseOnly()
        {
            float breathe = Mathf.Sin(idlePhase);
            float sway = Mathf.Sin(idlePhase * 0.8f) * idleSwayDeg;

            if (spine != null) spine.localRotation = spineRestLocal * Quaternion.Euler(breathe * 1.2f, sway * 0.4f, 0f);
            if (head != null) head.localRotation = headRestLocal * Quaternion.Euler(-breathe * 0.8f, 0f, 0f);

            SetLegPose(0f, 0f, 0f, 0f);
            SetArmPose(0f, 0f, 0f, true);
        }

        void ApplyLocomotion(float speed01, bool sprinting)
        {
            float stride = Mathf.Lerp(6f, sprinting ? runStrideDeg : walkStrideDeg, speed01);
            float arm = Mathf.Lerp(4f, sprinting ? armSwingDeg + 8f : armSwingDeg, speed01);

            // EXACT alternating phase as requested: right is the opposite of left.
            float leftAngle = Mathf.Sin(walkPhase) * stride;
            float rightAngle = -leftAngle; // exact opposite phase (180 degrees apart)

            // Knee bend follows its own leg phase (bend when leg is back).
            float leftKnee = Mathf.Max(0f, -Mathf.Sin(walkPhase)) * stride * 0.45f + 6f * speed01;
            float rightKnee = Mathf.Max(0f, -Mathf.Sin(walkPhase + Mathf.PI)) * stride * 0.45f + 6f * speed01;
            float leftFoot = Mathf.Sin(walkPhase + 0.4f) * 6f * speed01;
            float rightFoot = Mathf.Sin(walkPhase + Mathf.PI + 0.4f) * 6f * speed01;
            SetLegPose(leftAngle, rightAngle, leftKnee, rightKnee, leftFoot, rightFoot);

            // Arms opposite to matching legs: LeftArm moves with RightLeg, RightArm with LeftLeg.
            float leftArmSwing = rightAngle * (arm / Mathf.Max(1f, stride)); // follows right leg phase
            float rightArmSwing = leftAngle * (arm / Mathf.Max(1f, stride)); // follows left leg phase
            SetArmPose(leftArmSwing, rightArmSwing, sprinting ? 8f : 3f, false);

            // Forward lean when sprinting / moving.
            float lean = Mathf.Lerp(2f, sprinting ? 9f : 5f, speed01);
            float bob = Mathf.Sin(walkPhase * 2f) * 0.01f * speed01;
            if (hips != null) hips.localPosition = hipsLocalPosRest + new Vector3(0f, bob, 0f);
            if (spine != null) spine.localRotation = spineRestLocal * Quaternion.Euler(lean, 0f, Mathf.Sin(walkPhase) * 1.5f * speed01);
        }

        void ApplyAirborne()
        {
            // Jump pose: tuck legs slightly, hold arms ready.
            if (spine != null) spine.localRotation = spineRestLocal * Quaternion.Euler(-3f, 0f, 0f);
            SetLegPose(18f, 10f, 18f, 10f, -8f, -4f);
            SetArmPose(-8f, -18f, 6f, false, airborne: true); // keep right arm (weapon) ready/raised
        }

        void SetLegPose(float leftUpperDeg, float rightUpperDeg, float leftLowerDeg, float rightLowerDeg, float leftFootDeg = 0f, float rightFootDeg = 0f)
        {
            // Rotate around the CHARACTER's right axis so mirrored 3DS bones still swing in world forward/back.
            Vector3 swingAxis = characterRoot != null ? characterRoot.right : transform.right;

            if (leftUpperLeg != null)
                leftUpperLeg.rotation = Quaternion.AngleAxis(-leftUpperDeg, swingAxis) * lUpperLegRestWorld; // negative => forward (+Z)
            if (rightUpperLeg != null)
                rightUpperLeg.rotation = Quaternion.AngleAxis(-rightUpperDeg, swingAxis) * rUpperLegRestWorld;

            // Knees bend back (positive around right axis bends backward/down for a hanging leg).
            if (leftLowerLeg != null)
                leftLowerLeg.rotation = Quaternion.AngleAxis(Mathf.Abs(leftLowerDeg), swingAxis) * lLowerLegRestWorld;
            if (rightLowerLeg != null)
                rightLowerLeg.rotation = Quaternion.AngleAxis(Mathf.Abs(rightLowerDeg), swingAxis) * rLowerLegRestWorld;

            if (leftFoot != null)
                leftFoot.rotation = Quaternion.AngleAxis(leftFootDeg, swingAxis) * lFootRestWorld;
            if (rightFoot != null)
                rightFoot.rotation = Quaternion.AngleAxis(rightFootDeg, swingAxis) * rFootRestWorld;
        }

        void SetArmPose(float leftSwingDeg, float rightSwingDeg, float lowerBendDeg, bool idle, bool airborne = false)
        {
            Vector3 swingAxis = characterRoot != null ? characterRoot.right : transform.right;
            Vector3 forwardAxis = characterRoot != null ? characterRoot.forward : transform.forward;

            // Drop arms down from A-pose toward sides. Left arm rotates + around forward to go down? depends; use both signs via axis.
            float drop = idle ? 28f : 22f;
            float rightDrop = idle ? 18f : 14f; // keep sword arm slightly raised/ready

            if (leftUpperArm != null)
            {
                Quaternion dropped = Quaternion.AngleAxis(drop, forwardAxis) * lUpperArmRestWorld;
                leftUpperArm.rotation = Quaternion.AngleAxis(-leftSwingDeg, swingAxis) * dropped;
            }

            if (rightUpperArm != null)
            {
                // Right arm holds weapon: smaller swing, slightly raised ready stance.
                float readyRaise = airborne ? -10f : -6f;
                Quaternion dropped = Quaternion.AngleAxis(-rightDrop, forwardAxis) * rUpperArmRestWorld;
                Quaternion ready = Quaternion.AngleAxis(readyRaise, swingAxis) * dropped;
                rightUpperArm.rotation = Quaternion.AngleAxis(-rightSwingDeg * 0.55f, swingAxis) * ready;
            }

            if (leftLowerArm != null)
                leftLowerArm.rotation = Quaternion.AngleAxis(Mathf.Abs(lowerBendDeg) * 0.3f, swingAxis) * lLowerArmRestWorld;
            if (rightLowerArm != null)
                rightLowerArm.rotation = Quaternion.AngleAxis(Mathf.Abs(lowerBendDeg) * 0.2f + 6f, swingAxis) * rLowerArmRestWorld; // keep sword hand a bit tucked
        }

        void CaptureRestPose()
        {
            if (characterRoot == null) characterRoot = transform;

            if (hips != null) { hipsRestLocal = hips.localRotation; hipsLocalPosRest = hips.localPosition; }
            if (spine != null) spineRestLocal = spine.localRotation;
            if (head != null) headRestLocal = head.localRotation;

            if (leftUpperLeg != null) lUpperLegRestWorld = leftUpperLeg.rotation;
            if (rightUpperLeg != null) rUpperLegRestWorld = rightUpperLeg.rotation;
            if (leftLowerLeg != null) lLowerLegRestWorld = leftLowerLeg.rotation;
            if (rightLowerLeg != null) rLowerLegRestWorld = rightLowerLeg.rotation;
            if (leftFoot != null) lFootRestWorld = leftFoot.rotation;
            if (rightFoot != null) rFootRestWorld = rightFoot.rotation;
            if (leftUpperArm != null) lUpperArmRestWorld = leftUpperArm.rotation;
            if (rightUpperArm != null) rUpperArmRestWorld = rightUpperArm.rotation;
            if (leftLowerArm != null) lLowerArmRestWorld = leftLowerArm.rotation;
            if (rightLowerArm != null) rLowerArmRestWorld = rightLowerArm.rotation;
            if (leftHand != null) lHandRestWorld = leftHand.rotation;
            if (rightHand != null) rHandRestWorld = rightHand.rotation;

            initialized = true;
        }

        public void AutoBind()
        {
            if (player == null) player = GetComponentInParent<PlayerController>();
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

            if (weaponPivot == null)
            {
                Transform t = transform.Find("WeaponPivot");
                if (t == null)
                {
                    foreach (Transform x in all) { if (x.name == "WeaponPivot") { t = x; break; } }
                }
                weaponPivot = t;
            }

            Debug.Log("[ProceduralCharacterAnimator] Bones bound on " + name +
                      " | hips=" + N(hips) + " spine=" + N(spine) + " head=" + N(head) +
                      " | LUpperLeg(thigh)=" + N(leftUpperLeg) + " RUpperLeg(thigh)=" + N(rightUpperLeg) +
                      " | LLowerLeg(knee/shin)=" + N(leftLowerLeg) + " RLowerLeg(knee/shin)=" + N(rightLowerLeg) +
                      " | LFoot=" + N(leftFoot) + " RFoot=" + N(rightFoot) +
                      " | LUpperArm=" + N(leftUpperArm) + " RUpperArm=" + N(rightUpperArm) +
                      " | LLowerArm=" + N(leftLowerArm) + " RLowerArm=" + N(rightLowerArm) +
                      " | LHand=" + N(leftHand) + " RHand=" + N(rightHand) +
                      " | weaponPivot=" + N(weaponPivot));

            // Extra diagnostic for hand/wrist discovery (helps sword parenting).
            System.Text.StringBuilder handDump = new System.Text.StringBuilder();
            for (int i = 0; i < all.Length; i++)
            {
                string n = Norm(all[i].name);
                if (n.Contains("hand") || n.Contains("wrist") || n.Contains("arm") || n.Contains("r_") || n.StartsWith("r"))
                {
                    // keep it focused: only likely right-arm chain names
                    if (n.Contains("right") || n.StartsWith("r") || n.Contains("hand") || n.Contains("wrist") || n.Contains("arm"))
                        handDump.Append(all[i].name).Append(" [").Append(GetPath(all[i])).Append("] | ");
                }
            }
            if (handDump.Length > 0)
                Debug.Log("[ProceduralCharacterAnimator] Right/arm/hand bone candidates: " + handDump.ToString());
        }

        static string N(Transform t) { return t != null ? t.name : "null"; }

        static string GetPath(Transform t)
        {
            if (t == null) return "null";
            string p = t.name;
            while (t.parent != null) { t = t.parent; p = t.name + "/" + p; }
            return p;
        }

        static string Norm(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            return s.ToLowerInvariant().Replace("_", "").Replace(" ", "").Replace(":", "").Replace("-", "").Replace(".", "");
        }

        static bool IsLeft(string n)
        {
            return n.Contains("left") || (n.StartsWith("l") && !n.StartsWith("lo")); // avoid "lower" false positives
        }
        static bool IsRight(string n)
        {
            return n.Contains("right") || n.StartsWith("r");
        }

        static Transform FindBest(Transform[] all, string[] containsAny, string[] reject)
        {
            Transform best = null;
            int bestScore = int.MinValue;
            for (int i = 0; i < all.Length; i++)
            {
                string n = Norm(all[i].name);
                bool rejected = false;
                for (int r = 0; r < reject.Length; r++) if (n.Contains(reject[r])) { rejected = true; break; }
                if (rejected) continue;
                int score = 0;
                for (int k = 0; k < containsAny.Length; k++) if (n.Contains(containsAny[k])) score += 100 - k * 5;
                if (score > bestScore) { bestScore = score; best = all[i]; }
            }
            return bestScore > 0 ? best : null;
        }

        static Transform FindLeg(Transform[] all, bool left, bool upper)
        {
            Transform best = null; int bestScore = int.MinValue;
            for (int i = 0; i < all.Length; i++)
            {
                string n = Norm(all[i].name);
                bool sideOk = left ? IsLeft(n) : IsRight(n);
                if (!sideOk) continue;
                // exclude arms/hands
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
                if (score > bestScore) { bestScore = score; best = all[i]; }
            }
            return bestScore >= 40 ? best : null;
        }

        static Transform FindFoot(Transform[] all, bool left)
        {
            Transform best = null; int bestScore = int.MinValue;
            for (int i = 0; i < all.Length; i++)
            {
                string n = Norm(all[i].name);
                bool sideOk = left ? IsLeft(n) : IsRight(n);
                if (!sideOk) continue;
                int score = 0;
                if (n.Contains("foot")) score += 100;
                if (n.Contains("ankle")) score += 80;
                if (n.Contains("toe")) score -= 30;
                if (score > bestScore) { bestScore = score; best = all[i]; }
            }
            return bestScore >= 50 ? best : null;
        }

        static Transform FindArm(Transform[] all, bool left, bool upper)
        {
            Transform best = null; int bestScore = int.MinValue;
            for (int i = 0; i < all.Length; i++)
            {
                string n = Norm(all[i].name);
                bool sideOk = left ? IsLeft(n) : IsRight(n);
                if (!sideOk) continue;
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
                if (score > bestScore) { bestScore = score; best = all[i]; }
            }
            return bestScore >= 40 ? best : null;
        }

        static Transform FindHand(Transform[] all, bool left)
        {
            Transform best = null; int bestScore = int.MinValue;
            for (int i = 0; i < all.Length; i++)
            {
                string n = Norm(all[i].name);
                bool sideOk = left ? IsLeft(n) : IsRight(n);
                if (!sideOk) continue;
                if (n.Contains("leg") || n.Contains("foot") || n.Contains("thigh")) continue;
                int score = 0;
                if (n.Contains("hand")) score += 120;
                if (n.Contains("wrist")) score += 100;
                // Laslow's 3DS rig names the end hand bone r_arm4 / l_arm4. Its child is a
                // weapon-grip node (buki_r_1), so check for further ARM bones, not any child.
                bool isArmChain = n.StartsWith("rarm") || n.StartsWith("larm");
                bool hasFurtherArm = false;
                foreach (Transform child in all[i])
                {
                    string cn = Norm(child.name);
                    if (cn.StartsWith("rarm") || cn.StartsWith("larm")) { hasFurtherArm = true; break; }
                }
                bool terminalArm = isArmChain && !hasFurtherArm;
                if (terminalArm) score += 140;
                if (isArmChain && n.Length > 4 && char.IsDigit(n[4])) score += (n[4] - '0') * 5;
                if (n.Contains("finger") || n.Contains("thumb")) score -= 40;
                if (n.Contains("arm") && !terminalArm) score -= 20; // prefer actual hand over forearm
                if (score > bestScore) { bestScore = score; best = all[i]; }
            }
            return bestScore >= 60 ? best : null;
        }

        /// <summary>Public helper for editor tools: finds the most likely right-hand/wrist bone.</summary>
        public static Transform FindRightHandBone(Transform root)
        {
            if (root == null) return null;
            Transform[] all = root.GetComponentsInChildren<Transform>(true);
            Transform hand = FindHand(all, false);
            if (hand != null) return hand;
            // Fallback to lower/right arm bone.
            return FindArm(all, false, false);
        }
    }
}
