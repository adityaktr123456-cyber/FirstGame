using UnityEngine;
using UnityEngine.UI;

namespace FirstGame.UI
{
    /// <summary>
    /// One skill button: radial cooldown sweep plus dimming when magic is below cost.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class SkillSlot : MonoBehaviour
    {
        [SerializeField] Image icon;
        [SerializeField] Image cooldownOverlay;
        [SerializeField] Image border;
        [SerializeField] float cost = 20f;
        [SerializeField] Color readyColor = Color.white;
        [SerializeField] Color dimColor = new Color(0.35f, 0.38f, 0.45f, 0.65f);
        [SerializeField] Color readyBorder = new Color(0.35f, 0.85f, 1f, 1f);
        [SerializeField] Color dimBorder = new Color(0.20f, 0.22f, 0.28f, 0.70f);

        float cooldownRemaining;
        float cooldownDuration = 1f;
        float currentMagic;

        public float Cost => cost;
        public bool IsReady => cooldownRemaining <= 0f && currentMagic >= cost;

        public void SetCost(float value) => cost = Mathf.Max(0f, value);

        public void SetMagic(float current)
        {
            currentMagic = current;
            Refresh();
        }

        public void TriggerCooldown(float duration)
        {
            cooldownDuration = Mathf.Max(0.01f, duration);
            cooldownRemaining = cooldownDuration;
            Refresh();
        }

        void Update()
        {
            if (cooldownRemaining <= 0f) return;
            cooldownRemaining = Mathf.Max(0f, cooldownRemaining - Time.unscaledDeltaTime);
            Refresh();
        }

        void Refresh()
        {
            if (cooldownOverlay != null)
            {
                if (cooldownOverlay.type != Image.Type.Filled ||
                    cooldownOverlay.fillMethod != Image.FillMethod.Radial360)
                {
                    cooldownOverlay.type = Image.Type.Filled;
                    cooldownOverlay.fillMethod = Image.FillMethod.Radial360;
                    cooldownOverlay.fillOrigin = (int)Image.Origin360.Top;
                    cooldownOverlay.fillClockwise = false;
                }

                float remaining = cooldownRemaining <= 0f
                    ? 0f
                    : Mathf.Clamp01(cooldownRemaining / cooldownDuration);
                cooldownOverlay.fillAmount = remaining;
                cooldownOverlay.enabled = remaining > 0f;
            }

            bool ready = IsReady;
            if (icon != null) icon.color = ready ? readyColor : dimColor;
            if (border != null) border.color = ready ? readyBorder : dimBorder;
        }
    }
}
