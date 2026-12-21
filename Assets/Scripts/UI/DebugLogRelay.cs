using UnityEngine;

namespace FirstGame.UI
{
    /// <summary>Small helper so UI buttons can emit a debug log via a persistent UnityEvent call.</summary>
    public sealed class DebugLogRelay : MonoBehaviour
    {
        public string message = "[HUD] clicked";
        public void Emit() => Debug.Log(message, this);
    }
}
