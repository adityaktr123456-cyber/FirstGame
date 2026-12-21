using System;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace FirstGame.UI
{
    /// <summary>Self-contained sprint toggle with a visual highlight.</summary>
    [DisallowMultipleComponent]
    public sealed class SprintToggle : MonoBehaviour, IPointerClickHandler
    {
        [SerializeField] Image background;
        [SerializeField] Color normalColor = new Color(0.16f, 0.18f, 0.24f, 0.85f);
        [SerializeField] Color activeColor = new Color(1f, 0.72f, 0.18f, 1f);

        public bool IsSprinting { get; private set; }

        public event Action<bool> SprintChanged;

        void Awake() => ApplyVisual();

        public void OnPointerClick(PointerEventData eventData)
        {
            SetSprinting(!IsSprinting);
        }

        public void SetSprinting(bool value)
        {
            if (IsSprinting == value) return;
            IsSprinting = value;
            ApplyVisual();
            SprintChanged?.Invoke(value);
        }

        void ApplyVisual()
        {
            if (background != null) background.color = IsSprinting ? activeColor : normalColor;
            transform.localScale = IsSprinting ? Vector3.one * 1.06f : Vector3.one;
        }
    }
}
