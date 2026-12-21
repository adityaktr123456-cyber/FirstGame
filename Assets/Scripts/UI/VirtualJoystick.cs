using System;
using UnityEngine;
using UnityEngine.EventSystems;

namespace FirstGame.UI
{
    /// <summary>
    /// Drag-based virtual joystick. The handle stays inside the base and Direction is
    /// normalised to the 0..1 range (or full unit length when NormalizeDirection is on).
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class VirtualJoystick : MonoBehaviour, IDragHandler, IPointerDownHandler, IPointerUpHandler
    {
        [Header("Visuals")]
        [SerializeField] RectTransform baseRect;
        [SerializeField] RectTransform handleRect;
        [SerializeField, Range(0.2f, 1f)] float handleRange = 0.85f;

        [Header("Behaviour")]
        [SerializeField] bool normalizeDirection;
        [SerializeField] bool resetHandleOnRelease = true;

        /// <summary>Current joystick vector. Zero when released.</summary>
        public Vector2 Direction { get; private set; }

        public bool IsDragging { get; private set; }
        public float Magnitude => Direction.magnitude;

        public event Action<Vector2> DirectionChanged;

        float Radius
        {
            get
            {
                if (baseRect == null) return 0f;
                return Mathf.Min(baseRect.rect.width, baseRect.rect.height) * 0.5f * handleRange;
            }
        }

        void Awake()
        {
            if (baseRect == null) baseRect = transform as RectTransform;
            if (handleRect == null)
            {
                for (int i = 0; i < transform.childCount; i++)
                {
                    RectTransform child = transform.GetChild(i) as RectTransform;
                    if (child != null && child != baseRect)
                    {
                        handleRect = child;
                        break;
                    }
                }
            }

            if (handleRect != null) handleRect.anchoredPosition = Vector2.zero;
            Direction = Vector2.zero;
        }

        public void OnPointerDown(PointerEventData eventData)
        {
            IsDragging = true;
            OnDrag(eventData);
        }

        public void OnDrag(PointerEventData eventData)
        {
            if (baseRect == null || eventData == null) return;

            float radius = Radius;
            if (radius <= 0f) return;

            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(
                    baseRect, eventData.position, eventData.pressEventCamera, out Vector2 localPoint))
            {
                return;
            }

            Vector2 clamped = Vector2.ClampMagnitude(localPoint, radius);
            if (handleRect != null) handleRect.anchoredPosition = clamped;

            Vector2 direction = clamped / radius;
            if (normalizeDirection && direction.sqrMagnitude > 0.0001f) direction.Normalize();
            SetDirection(direction);
        }

        public void OnPointerUp(PointerEventData eventData)
        {
            IsDragging = false;
            if (resetHandleOnRelease && handleRect != null) handleRect.anchoredPosition = Vector2.zero;
            SetDirection(Vector2.zero);
        }

        void OnDisable()
        {
            IsDragging = false;
            if (handleRect != null) handleRect.anchoredPosition = Vector2.zero;
            SetDirection(Vector2.zero);
        }

        void SetDirection(Vector2 value)
        {
            if (Direction == value) return;
            Direction = value;
            DirectionChanged?.Invoke(value);
        }
    }
}
