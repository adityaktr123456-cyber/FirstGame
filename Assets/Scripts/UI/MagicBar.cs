using UnityEngine;
using UnityEngine.UI;

namespace FirstGame.UI
{
    /// <summary>Horizontal filled magic meter.</summary>
    [DisallowMultipleComponent]
    public sealed class MagicBar : MonoBehaviour
    {
        [SerializeField] Image fill;
        [SerializeField] Color fullColor = new Color(0.20f, 0.62f, 1f, 1f);
        [SerializeField] Color lowColor = new Color(0.10f, 0.30f, 0.75f, 1f);

        public void SetMagic(float current, float max)
        {
            if (fill == null) return;
            if (max <= 0f) max = 1f;

            float ratio = Mathf.Clamp01(current / max);
            fill.type = Image.Type.Filled;
            fill.fillMethod = Image.FillMethod.Horizontal;
            fill.fillOrigin = (int)Image.OriginHorizontal.Left;
            fill.fillAmount = ratio;
            fill.color = Color.Lerp(lowColor, fullColor, ratio);
        }
    }
}
