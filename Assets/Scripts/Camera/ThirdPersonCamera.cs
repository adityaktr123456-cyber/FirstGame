using UnityEngine;
using UnityEngine.EventSystems;

#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;
#endif

namespace FirstGame.Camera
{
    /// <summary>
    /// Smooth follow camera with obstacle pull-in and optional right-half touch yaw.
    /// Designed for landscape combat: the target sits a little below centre.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class ThirdPersonCamera : MonoBehaviour
    {
        [Header("Target")]
        [SerializeField] Transform target;
        [SerializeField] Vector3 offset = new Vector3(0f, 2.2f, -4.5f);
        [SerializeField, Min(0f)] float lookAtHeight = 1.2f;

        [Header("Smoothing")]
        [SerializeField, Min(0.01f)] float followSpeed = 8f;
        [SerializeField, Min(0.01f)] float rotationSpeed = 8f;

        [Header("Collision")]
        [SerializeField, Min(0.05f)] float collisionRadius = 0.35f;
        [SerializeField] LayerMask collisionMask = ~0;
        [SerializeField, Min(0f)] float minCollisionDistance = 1.5f;

        [Header("Optional touch look")]
        [SerializeField] bool allowTouchYaw = true;
        [SerializeField] float touchYawSensitivity = 0.18f;

        [Header("Auto align behind player")]
        [SerializeField] bool autoAlignBehindTarget = true;
        [SerializeField, Min(0.01f)] float alignSpeed = 2.2f;
        [SerializeField, Min(0f)] float manualLookCooldown = 1.5f;

        float yaw;
        float manualLookTimer;
        FirstGame.Player.PlayerController playerController;

        public Transform Target
        {
            get => target;
            set
            {
                target = value;
                playerController = target != null ? target.GetComponent<FirstGame.Player.PlayerController>() : null;
            }
        }

        void Awake()
        {
            if (target == null)
            {
                GameObject player = GameObject.FindWithTag("Player");
                if (player != null) target = player.transform;
            }

            if (target != null)
                playerController = target.GetComponent<FirstGame.Player.PlayerController>();
        }

        void Start()
        {
            if (target != null) SnapToTarget();
        }

        void LateUpdate()
        {
            if (target == null) return;

            manualLookTimer -= Time.deltaTime;
            if (allowTouchYaw) ReadYawInput();
            AutoAlignBehindTarget();

            Vector3 pivot = target.position + Vector3.up * lookAtHeight;
            Vector3 desired = pivot + Quaternion.Euler(0f, yaw, 0f) * offset;

            Vector3 direction = desired - pivot;
            float distance = direction.magnitude;
            if (distance > 0.001f)
            {
                direction /= distance;
                RaycastHit[] hits = Physics.SphereCastAll(
                    pivot, collisionRadius, direction, distance, collisionMask, QueryTriggerInteraction.Ignore);
                System.Array.Sort(hits, (a, b) => a.distance.CompareTo(b.distance));

                float chosenDistance = distance;
                for (int i = 0; i < hits.Length; i++)
                {
                    RaycastHit hit = hits[i];
                    if (IsIgnoredHit(hit)) continue;
                    if (hit.distance < minCollisionDistance) continue; // never shove camera into floor/near clipping
                    chosenDistance = hit.distance;
                    break;
                }

                if (chosenDistance < distance)
                    desired = pivot + direction * Mathf.Max(minCollisionDistance, chosenDistance - collisionRadius);
            }

            transform.position = Vector3.Lerp(
                transform.position,
                desired,
                1f - Mathf.Exp(-followSpeed * Time.deltaTime));

            Vector3 lookDirection = pivot - transform.position;
            if (lookDirection.sqrMagnitude > 0.0001f)
            {
                Quaternion lookRotation = Quaternion.LookRotation(lookDirection, Vector3.up);
                transform.rotation = Quaternion.Slerp(
                    transform.rotation,
                    lookRotation,
                    1f - Mathf.Exp(-rotationSpeed * Time.deltaTime));
            }
        }

        void ReadYawInput()
        {
#if ENABLE_INPUT_SYSTEM
            Touchscreen touchscreen = Touchscreen.current;
            if (touchscreen != null)
            {
                foreach (var touch in touchscreen.touches)
                {
                    if (!touch.press.isPressed) continue;
                    if (!IsRightHalf(touch.position.ReadValue())) continue;
                    if (IsOverUI(touch.touchId.ReadValue())) continue;
                    float dx = touch.delta.ReadValue().x;
                    if (Mathf.Abs(dx) < 0.01f) continue;
                    yaw += dx * touchYawSensitivity;
                    manualLookTimer = manualLookCooldown;
                }
            }

            Mouse mouse = Mouse.current;
            if (mouse != null && mouse.leftButton.isPressed &&
                IsRightHalf(mouse.position.ReadValue()) && !IsOverUI(-1))
            {
                float dx = mouse.delta.ReadValue().x;
                if (Mathf.Abs(dx) > 0.01f)
                {
                    yaw += dx * touchYawSensitivity;
                    manualLookTimer = manualLookCooldown;
                }
            }
#elif ENABLE_LEGACY_INPUT_MANAGER
            if (Input.touchCount > 0)
            {
                for (int i = 0; i < Input.touchCount; i++)
                {
                    Touch touch = Input.GetTouch(i);
                    if (touch.phase != TouchPhase.Began && touch.phase != TouchPhase.Moved) continue;
                    if (!IsRightHalf(touch.position)) continue;
                    if (IsOverUI(touch.fingerId)) continue;
                    if (Mathf.Abs(touch.deltaPosition.x) < 0.01f) continue;
                    yaw += touch.deltaPosition.x * touchYawSensitivity;
                    manualLookTimer = manualLookCooldown;
                }
            }

            if (Input.GetMouseButton(0) && IsRightHalf(Input.mousePosition) && !IsOverUI(-1))
            {
                float dx = Input.GetAxis("Mouse X") * touchYawSensitivity;
                if (Mathf.Abs(dx) > 0.001f)
                {
                    yaw += dx;
                    manualLookTimer = manualLookCooldown;
                }
            }
#endif
        }

        static bool IsRightHalf(Vector2 screenPosition) => screenPosition.x > Screen.width * 0.5f;

        void AutoAlignBehindTarget()
        {
            if (!autoAlignBehindTarget || manualLookTimer > 0f || target == null) return;

            if (playerController == null)
                playerController = target.GetComponent<FirstGame.Player.PlayerController>();

            if (playerController == null || !playerController.IsMoving) return;

            // Stronger when moving forward, weaker sideways/back so pure left/right
            // doesn't create an endless camera spin while the player circles.
            float forwardness = Mathf.Clamp01(playerController.MoveInput.y);
            if (forwardness <= 0.01f) return;

            float targetYaw = target.eulerAngles.y;
            float t = 1f - Mathf.Exp(-alignSpeed * forwardness * Time.deltaTime);
            yaw = Mathf.LerpAngle(yaw, targetYaw, t);
        }

        bool IsIgnoredHit(RaycastHit hit)
        {
            if (hit.collider == null) return true;
            Transform hitTransform = hit.collider.transform;
            if (target != null && (hitTransform == target || hitTransform.IsChildOf(target))) return true;
            if (hit.collider.CompareTag("Player") || hitTransform.root.CompareTag("Player")) return true;
            return false;
        }

        static bool IsOverUI(int pointerId)
        {
            EventSystem eventSystem = EventSystem.current;
            return eventSystem != null && eventSystem.IsPointerOverGameObject(pointerId);
        }

        public void SnapToTarget()
        {
            if (target == null) return;
            Vector3 pivot = target.position + Vector3.up * lookAtHeight;
            transform.position = pivot + Quaternion.Euler(0f, yaw, 0f) * offset;
            transform.LookAt(pivot);
        }
    }
}