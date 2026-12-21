using System.Collections.Generic;
using FirstGame.UI;
using UnityEngine;

#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

namespace FirstGame.Player
{
    /// <summary>
    /// CharacterController movement with camera-relative input, sprint, and a double jump.
    /// The HUD is only read from / pushed to; gameplay never depends on UI internals.
    /// </summary>
    [RequireComponent(typeof(CharacterController))]
    [DisallowMultipleComponent]
    public sealed class PlayerController : MonoBehaviour
    {
        [Header("References")]
        [SerializeField] HUDController hud;
        [SerializeField] Transform cameraTransform;
        [SerializeField] Animator animator;

        [Header("Movement")]
        [SerializeField, Min(0f)] float walkSpeed = 5f;
        [SerializeField, Min(0.1f)] float sprintMultiplier = 1.6f;
        [SerializeField, Min(0f)] float acceleration = 16f;
        [SerializeField, Min(0f)] float turnSpeed = 10f;

        [Header("Jump")]
        [SerializeField, Min(1)] int maxJumps = 2;
        [SerializeField] float jumpHeight = 2.0f;
        [SerializeField] float doubleJumpHeight = 2.2f;
        [SerializeField] float gravity = -22f;
        [SerializeField, Min(0f)] float coyoteTime = 0.12f;

        [Header("Skills")]
        [SerializeField, Min(0f)] float skill1Cost = 20f;
        [SerializeField, Min(0f)] float skill2Cost = 35f;
        [SerializeField] float skill1Cooldown = 3f;
        [SerializeField] float skill2Cooldown = 6f;

        CharacterController controller;
        readonly HashSet<string> animatorParameters = new HashSet<string>();
        Vector3 planarVelocity;
        float verticalVelocity;
        float lastGroundedTime = -999f;
        int jumpsRemaining;
        bool hudInitialized;
        bool animatorParametersCached;

        /// <summary>True while the player is actively steering movement.</summary>
        public bool IsMoving { get; private set; }

        /// <summary>Last camera-relative movement input (x=right, y=forward), clamped to 1.</summary>
        public Vector2 MoveInput { get; private set; }

        /// <summary>True while grounded on the CharacterController.</summary>
        public bool IsGrounded { get; private set; }

        /// <summary>True while sprint toggle is active.</summary>
        public bool IsSprinting => hud != null && hud.IsSprinting;

        /// <summary>Current planar speed in world units/sec.</summary>
        public float PlanarSpeed => planarVelocity.magnitude;

        /// <summary>Current vertical speed (positive up).</summary>
        public float VerticalVelocity => verticalVelocity;

        void Awake()
        {
            controller = GetComponent<CharacterController>();
            jumpsRemaining = maxJumps;
            ResolveReferences();
        }

        void Start()
        {
            ResolveReferences();
        }

        void ResolveReferences()
        {
            if (hud == null)
                hud = FindAnyObjectByType<HUDController>();

            if (hud != null && !hudInitialized)
            {
                hud.SetJumpsRemaining(jumpsRemaining);
                hud.SetSkillCosts(skill1Cost, skill2Cost);
                hudInitialized = true;
            }

            if (cameraTransform == null)
            {
                UnityEngine.Camera mainCamera = UnityEngine.Camera.main;
                if (mainCamera != null)
                    cameraTransform = mainCamera.transform;
            }

            if (animator == null)
                animator = GetComponentInChildren<Animator>();

            if (animator != null && !animatorParametersCached)
            {
                animatorParameters.Clear();
                if (animator.runtimeAnimatorController != null)
                {
                    foreach (AnimatorControllerParameter parameter in animator.parameters)
                        animatorParameters.Add(parameter.name);
                    animatorParametersCached = true;
                }
            }
        }

        void Update()
        {
            if (controller == null) return;

            Vector2 input = ReadMoveInput();
            MoveInput = input;
            IsMoving = input.magnitude > 0.1f;
            if (KeyboardJumpPressed()) OnJumpPressed();

            bool sprinting = hud != null && hud.IsSprinting;
            float speed = walkSpeed * (sprinting ? sprintMultiplier : 1f);
            Vector3 desired = CameraRelativeDirection(input);
            Vector3 targetPlanar = desired * speed;
            planarVelocity = Vector3.MoveTowards(planarVelocity, targetPlanar, acceleration * Time.deltaTime);

            if (IsMoving && desired.sqrMagnitude > 0.0001f)
            {
                Quaternion targetRotation = Quaternion.LookRotation(desired, Vector3.up);
                transform.rotation = Quaternion.Slerp(
                    transform.rotation,
                    targetRotation,
                    1f - Mathf.Exp(-turnSpeed * Time.deltaTime));
            }

            bool grounded = controller.isGrounded;
            if (grounded)
            {
                lastGroundedTime = Time.time;
                if (verticalVelocity < 0f) verticalVelocity = -2f;

                if (jumpsRemaining != maxJumps)
                {
                    jumpsRemaining = maxJumps;
                    if (hud != null) hud.SetJumpsRemaining(jumpsRemaining);
                }
            }
            else
            {
                verticalVelocity += gravity * Time.deltaTime;
            }

            IsGrounded = grounded;
            controller.Move((planarVelocity + Vector3.up * verticalVelocity) * Time.deltaTime);
            UpdateAnimator(grounded, sprinting);
        }

        Vector2 ReadMoveInput()
        {
            Vector2 input = hud != null ? hud.MoveDirection : Vector2.zero;

#if ENABLE_INPUT_SYSTEM
            if (Keyboard.current != null)
            {
                Vector2 keys = Vector2.zero;
                if (Keyboard.current.aKey.isPressed || Keyboard.current.leftArrowKey.isPressed) keys.x -= 1f;
                if (Keyboard.current.dKey.isPressed || Keyboard.current.rightArrowKey.isPressed) keys.x += 1f;
                if (Keyboard.current.wKey.isPressed || Keyboard.current.upArrowKey.isPressed) keys.y += 1f;
                if (Keyboard.current.sKey.isPressed || Keyboard.current.downArrowKey.isPressed) keys.y -= 1f;
                if (keys.sqrMagnitude > 0f) input += keys;
            }
#elif ENABLE_LEGACY_INPUT_MANAGER
            Vector2 keys = new Vector2(Input.GetAxisRaw("Horizontal"), Input.GetAxisRaw("Vertical"));
            if (keys.sqrMagnitude > 0f) input += keys;
#endif

            return Vector2.ClampMagnitude(input, 1f);
        }

        bool KeyboardJumpPressed()
        {
#if ENABLE_INPUT_SYSTEM
            return Keyboard.current != null && Keyboard.current.spaceKey.wasPressedThisFrame;
#elif ENABLE_LEGACY_INPUT_MANAGER
            return Input.GetKeyDown(KeyCode.Space);
#else
            return false;
#endif
        }

        Vector3 CameraRelativeDirection(Vector2 input)
        {
            if (input.sqrMagnitude < 0.0001f) return Vector3.zero;

            Transform cam = cameraTransform;
            if (cam == null && UnityEngine.Camera.main != null) cam = UnityEngine.Camera.main.transform;

            Vector3 forward = cam != null ? cam.forward : Vector3.forward;
            forward.y = 0f;
            if (forward.sqrMagnitude < 0.0001f) forward = Vector3.forward;
            forward.Normalize();

            Vector3 right = Vector3.Cross(Vector3.up, forward).normalized;
            Vector3 direction = forward * input.y + right * input.x;
            return direction.sqrMagnitude > 1f ? direction.normalized : direction;
        }

        /// <summary>Jump button / Space hook. Ground (or coyote) first, otherwise double jump.</summary>
        public void OnJumpPressed()
        {
            if (controller == null) return;

            bool groundedJump = controller.isGrounded && jumpsRemaining == maxJumps;
            bool coyote = jumpsRemaining == maxJumps && Time.time - lastGroundedTime <= coyoteTime;

            if (groundedJump || coyote)
            {
                verticalVelocity = JumpVelocity(jumpHeight);
                jumpsRemaining = Mathf.Max(0, maxJumps - 1);
                lastGroundedTime = -999f;
                SetTrigger("TriggerJump");
            }
            else if (jumpsRemaining > 0)
            {
                verticalVelocity = JumpVelocity(doubleJumpHeight);
                jumpsRemaining--;
                SetTrigger("TriggerDoubleJump");
            }
            else
            {
                return;
            }

            if (hud != null) hud.SetJumpsRemaining(jumpsRemaining);
        }

        float JumpVelocity(float height)
        {
            float g = Mathf.Max(0.01f, -gravity);
            return Mathf.Sqrt(2f * g * Mathf.Max(0.01f, height));
        }

        public void OnAttackPressed()
        {
            SetTrigger("Attack");
        }

        public void OnSkill1Pressed()
        {
            if (hud == null || !hud.TrySpendMagic(skill1Cost)) return;
            hud.StartSkillCooldown(0, skill1Cooldown);
            SetTrigger("Skill1");
        }

        public void OnSkill2Pressed()
        {
            if (hud == null || !hud.TrySpendMagic(skill2Cost)) return;
            hud.StartSkillCooldown(1, skill2Cooldown);
            SetTrigger("Skill2");
        }

        bool CanAnimate => animator != null && animator.isActiveAndEnabled && animator.runtimeAnimatorController != null;

        void UpdateAnimator(bool grounded, bool sprinting)
        {
            if (!CanAnimate) return;
            SetFloat("Speed", planarVelocity.magnitude / Mathf.Max(0.01f, walkSpeed));
            SetBool("IsGrounded", grounded);
            SetBool("IsSprinting", sprinting);
        }

        void SetTrigger(string name)
        {
            if (CanAnimate && animatorParameters.Contains(name)) animator.SetTrigger(name);
        }

        void SetBool(string name, bool value)
        {
            if (CanAnimate && animatorParameters.Contains(name)) animator.SetBool(name, value);
        }

        void SetFloat(string name, float value)
        {
            if (CanAnimate && animatorParameters.Contains(name)) animator.SetFloat(name, value);
        }
    }
}
