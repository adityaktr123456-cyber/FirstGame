using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

namespace FirstGame.UI
{
    /// <summary>
    /// Single hub for the mobile HUD. Runtime code and other systems talk to this class;
    /// it never reaches back into gameplay code, so wiring stays loose.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class HUDController : MonoBehaviour
    {
        [Header("Input")]
        [SerializeField] VirtualJoystick joystick;
        [SerializeField] SprintToggle sprintToggle;

        [Header("Buttons")]
        [SerializeField] Button bagButton;
        [SerializeField] Button settingsButton;
        [SerializeField] Button attackButton;
        [SerializeField] Button jumpButton;
        [SerializeField] Button skill1Button;
        [SerializeField] Button skill2Button;

        [Header("Displays")]
        [SerializeField] HealthHud health;
        [SerializeField] MagicBar magicBar;
        [SerializeField] JumpIndicator jumpIndicator;
        [SerializeField] SkillSlot skill1;
        [SerializeField] SkillSlot skill2;

        [Header("Magic")]
        [SerializeField, Min(0f)] float maxMagic = 100f;
        [SerializeField, Min(0f)] float magicRegenPerSecond = 8f;
        [SerializeField, Min(1)] int maxJumps = 2;

        public UnityEvent OnBagPressed = new UnityEvent();
        public UnityEvent OnSettingsPressed = new UnityEvent();
        public UnityEvent OnAttackPressed = new UnityEvent();
        public UnityEvent OnJumpPressed = new UnityEvent();
        public UnityEvent OnSkill1Pressed = new UnityEvent();
        public UnityEvent OnSkill2Pressed = new UnityEvent();

        public Vector2 MoveDirection => joystick != null ? joystick.Direction : Vector2.zero;
        public bool IsSprinting => sprintToggle != null && sprintToggle.IsSprinting;
        public float CurrentMagic { get; private set; }
        public float MaxMagic => maxMagic;
        public int MaxJumps => maxJumps;

        void Awake()
        {
            Bind(bagButton, OnBagPressed);
            Bind(settingsButton, OnSettingsPressed);
            Bind(attackButton, OnAttackPressed);
            Bind(jumpButton, OnJumpPressed);
            Bind(skill1Button, OnSkill1Pressed);
            Bind(skill2Button, OnSkill2Pressed);

            CurrentMagic = maxMagic;
            SetMagic(CurrentMagic, maxMagic);
            SetJumpsRemaining(maxJumps);
        }

        void Update()
        {
            if (magicRegenPerSecond > 0f && CurrentMagic < maxMagic)
                SetMagic(CurrentMagic + magicRegenPerSecond * Time.unscaledDeltaTime, maxMagic);
        }

        static void Bind(Button button, UnityEvent target)
        {
            if (button == null) return;
            button.onClick.AddListener(target.Invoke);
        }

        public void SetHealth(float current, float max)
        {
            if (health != null) health.SetHealth(current, max);
        }

        public void SetMagic(float current, float max)
        {
            if (max <= 0f) max = 1f;
            CurrentMagic = Mathf.Clamp(current, 0f, max);

            if (magicBar != null) magicBar.SetMagic(CurrentMagic, max);
            if (skill1 != null) skill1.SetMagic(CurrentMagic);
            if (skill2 != null) skill2.SetMagic(CurrentMagic);
        }

        public void SetJumpsRemaining(int count)
        {
            if (jumpIndicator != null) jumpIndicator.SetJumpsRemaining(count);
        }

        public bool TrySpendMagic(float amount)
        {
            if (amount <= 0f) return true;
            if (CurrentMagic + 0.0001f < amount) return false;

            SetMagic(CurrentMagic - amount, maxMagic);
            return true;
        }

        public void StartSkillCooldown(int slot, float duration)
        {
            if (slot == 0 && skill1 != null) skill1.TriggerCooldown(duration);
            else if (slot == 1 && skill2 != null) skill2.TriggerCooldown(duration);
        }

        public void SetSkillCosts(float firstCost, float secondCost)
        {
            if (skill1 != null) skill1.SetCost(firstCost);
            if (skill2 != null) skill2.SetCost(secondCost);
        }
    }
}
