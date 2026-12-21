using UnityEngine;
using UnityEngine.UI;

namespace FirstGame.UI
{
    /// <summary>
    /// Renders hearts with full / half / empty states from a continuous health value.
    /// Each whole heart represents one unit: 2.5 => two full hearts and one half.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class HealthHud : MonoBehaviour
    {
        [SerializeField] Image[] hearts = System.Array.Empty<Image>();
        [SerializeField] Sprite fullSprite;
        [SerializeField] Sprite halfSprite;
        [SerializeField] Sprite emptySprite;
        [SerializeField] Color activeColor = new Color(1f, 0.28f, 0.33f, 1f);
        [SerializeField] Color spentColor = new Color(0.20f, 0.19f, 0.23f, 0.80f);

        public void SetHealth(float current, float max)
        {
            if (max <= 0f) max = 1f;
            current = Mathf.Clamp(current, 0f, max);

            for (int i = 0; i < hearts.Length; i++)
            {
                Image heart = hearts[i];
                if (heart == null) continue;

                float fill = Mathf.Clamp01(current - i);
                if (fill >= 0.999f)
                {
                    heart.sprite = fullSprite;
                    heart.color = activeColor;
                }
                else if (fill >= 0.25f)
                {
                    heart.sprite = halfSprite != null ? halfSprite : fullSprite;
                    heart.color = activeColor;
                }
                else
                {
                    heart.sprite = emptySprite != null ? emptySprite : fullSprite;
                    heart.color = spentColor;
                }
            }
        }
    }
}
