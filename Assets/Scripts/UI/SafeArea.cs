using UnityEngine;

namespace FirstGame.UI
{
    /// <summary>
    /// Keeps the HUD inside the device safe area (notches, status bars, gesture bars).
    /// Place this on a full-stretch RectTransform directly under the root Canvas.
    /// </summary>
    [ExecuteAlways]
    [DisallowMultipleComponent]
    public sealed class SafeArea : MonoBehaviour
    {
        RectTransform rect;
        Rect lastSafeArea;
        Vector2Int lastScreen = Vector2Int.zero;
        ScreenOrientation lastOrientation;

        void Awake()
        {
            rect = GetComponent<RectTransform>();
            Apply();
        }

        void OnEnable() => Apply();

        void Update()
        {
            if (Screen.safeArea != lastSafeArea ||
                Screen.width != lastScreen.x ||
                Screen.height != lastScreen.y ||
                Screen.orientation != lastOrientation)
            {
                Apply();
            }
        }

        [ContextMenu("Apply Safe Area")]
        public void Apply()
        {
            if (rect == null) rect = GetComponent<RectTransform>();
            if (rect == null || Screen.width <= 0 || Screen.height <= 0) return;

            Rect safe = Screen.safeArea;
            if (safe.width <= 0f || safe.height <= 0f)
                safe = new Rect(0f, 0f, Screen.width, Screen.height);

            Vector2 min = new Vector2(safe.xMin / Screen.width, safe.yMin / Screen.height);
            Vector2 max = new Vector2(safe.xMax / Screen.width, safe.yMax / Screen.height);

            rect.anchorMin = min;
            rect.anchorMax = max;
            rect.offsetMin = Vector2.zero;
            rect.offsetMax = Vector2.zero;

            lastSafeArea = safe;
            lastScreen = new Vector2Int(Screen.width, Screen.height);
            lastOrientation = Screen.orientation;
        }
    }
}
