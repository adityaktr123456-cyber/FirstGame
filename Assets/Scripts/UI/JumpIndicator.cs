using UnityEngine;
using UnityEngine.UI;

namespace FirstGame.UI
{
    /// <summary>Two-dot / ring indicator for remaining jumps.</summary>
    [DisallowMultipleComponent]
    public sealed class JumpIndicator : MonoBehaviour
    {
        [SerializeField] Image[] dots = System.Array.Empty<Image>();
        [SerializeField] Image ring;
        [SerializeField] Color activeColor = new Color(0.35f, 0.85f, 1f, 1f);
        [SerializeField] Color inactiveColor = new Color(0.20f, 0.24f, 0.30f, 0.70f);

        public void SetJumpsRemaining(int count)
        {
            for (int i = 0; i < dots.Length; i++)
            {
                if (dots[i] == null) continue;
                bool lit = i < count;
                dots[i].color = lit ? activeColor : inactiveColor;
                dots[i].transform.localScale = lit ? Vector3.one : Vector3.one * 0.78f;
            }

            if (ring != null) ring.color = count > 0 ? activeColor : inactiveColor;
        }
    }
}
