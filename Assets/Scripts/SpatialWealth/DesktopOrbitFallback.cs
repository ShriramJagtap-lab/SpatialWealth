using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.XR;

namespace SpatialWealth
{
    /// <summary>
    /// Automatically activates when no XR headset is connected so presenters can preview and control
    /// the 3D scene on a laptop/desktop using right-drag orbit, scroll zoom, WASD, and mouse clicks.
    /// </summary>
    public class DesktopOrbitFallback : MonoBehaviour
    {
        [SerializeField] private Transform _orbitTarget;
        private Transform _rigRoot;
        private Camera _cam;
        private AssetNodeController _hoveredNode;
        private System.Action _onGuideHotkey;

        private float _yaw = 0f;
        private float _pitch = 10f;
        private float _distance = 3.15f;
        private bool _desktopActive;

        public void Initialize(Transform rigRoot, Transform orbitTarget, System.Action onGuideHotkey = null)
        {
            _rigRoot = rigRoot;
            _orbitTarget = orbitTarget;
            _onGuideHotkey = onGuideHotkey;
            _cam = rigRoot != null ? rigRoot.GetComponentInChildren<Camera>(true) : Camera.main;
            EvaluateMode();
        }

        public void ResetCameraView()
        {
            _yaw = 0f;
            _pitch = 10f;
            _distance = 3.15f;
            if (_desktopActive) ApplyOrbitTransform();
        }

        private void EvaluateMode()
        {
            _desktopActive = !XRSettings.isDeviceActive;
            if (_desktopActive && _rigRoot != null)
            {
                // Disable TrackedPoseDriver on Main Camera in non-VR desktop mode so orbit controls work cleanly
                if (_cam != null)
                {
                    var tpd = _cam.GetComponent<UnityEngine.InputSystem.XR.TrackedPoseDriver>();
                    if (tpd != null) tpd.enabled = false;
                    _cam.transform.localPosition = Vector3.zero;
                    _cam.transform.localRotation = Quaternion.identity;
                }
                ApplyOrbitTransform();
            }
        }

        private void Update()
        {
            if (XRSettings.isDeviceActive)
            {
                if (_desktopActive)
                {
                    _desktopActive = false;
                    if (_cam != null)
                    {
                        var tpd = _cam.GetComponent<UnityEngine.InputSystem.XR.TrackedPoseDriver>();
                        if (tpd != null) tpd.enabled = true;
                    }
                }
                return;
            }

            if (!_desktopActive) EvaluateMode();

            var mouse = Mouse.current;
            var kb = Keyboard.current;
            if (mouse != null)
            {
                if (mouse.rightButton.isPressed)
                {
                    Vector2 delta = mouse.delta.ReadValue();
                    _yaw += delta.x * 0.22f;
                    _pitch = Mathf.Clamp(_pitch - delta.y * 0.22f, -15f, 65f);
                }

                float scroll = mouse.scroll.ReadValue().y;
                if (Mathf.Abs(scroll) > 0.01f)
                {
                    _distance = Mathf.Clamp(_distance - scroll * 0.002f, 1.6f, 6.0f);
                }

                UpdateDesktopRaycast(mouse);
            }

            if (kb != null)
            {
                float h = (kb.dKey.isPressed ? 1f : 0f) - (kb.aKey.isPressed ? 1f : 0f);
                float v = (kb.wKey.isPressed ? 1f : 0f) - (kb.sKey.isPressed ? 1f : 0f);
                _yaw += h * 50f * Time.deltaTime;
                _distance = Mathf.Clamp(_distance - v * 1.8f * Time.deltaTime, 1.6f, 6.0f);
                if (kb.gKey.wasPressedThisFrame) _onGuideHotkey?.Invoke();
            }

            ApplyOrbitTransform();
        }

        private void UpdateDesktopRaycast(Mouse mouse)
        {
            if (_cam == null) return;
            Ray ray = _cam.ScreenPointToRay(mouse.position.ReadValue());
            if (Physics.Raycast(ray, out var hit, 25f))
            {
                var node = hit.collider.GetComponentInParent<AssetNodeController>();
                if (node != _hoveredNode)
                {
                    if (_hoveredNode != null) _hoveredNode.SetDesktopHovered(false);
                    _hoveredNode = node;
                    if (_hoveredNode != null) _hoveredNode.SetDesktopHovered(true);
                }

                if (_hoveredNode != null && mouse.leftButton.wasPressedThisFrame)
                {
                    _hoveredNode.TriggerSelect();
                }
                else if (_hoveredNode == null && mouse.leftButton.wasPressedThisFrame)
                {
                    var core = hit.collider.GetComponentInParent<NetWorthCoreTrigger>();
                    if (core != null) core.TriggerTour();
                }
            }
            else if (_hoveredNode != null)
            {
                _hoveredNode.SetDesktopHovered(false);
                _hoveredNode = null;
            }
        }

        private void ApplyOrbitTransform()
        {
            if (_rigRoot == null || _orbitTarget == null) return;
            Quaternion rot = Quaternion.Euler(_pitch, _yaw, 0f);
            Vector3 offset = rot * new Vector3(0f, 0f, -_distance);
            // Keep rig at eye-height offset cleanly
            Vector3 camWorldPos = _orbitTarget.position + offset;
            _rigRoot.position = camWorldPos - new Vector3(0f, 1.35f, 0f);
            if (_cam != null)
            {
                _cam.transform.position = camWorldPos;
                _cam.transform.LookAt(_orbitTarget.position);
            }
        }
    }
}
