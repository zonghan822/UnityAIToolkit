using UnityEngine;
using UnityEngine.InputSystem;

namespace AIToolkit.Simulation {

    //A camera you fly around the scene while the simulation plays, like the Scene view camera.
    //Hold the right mouse button to look, WASD to move, Q / E down / up, Shift to go faster,
    //mouse wheel to change speed. Created and switched by the Simulator.
    [AddComponentMenu("")]
    public class SimFreeCamera : MonoBehaviour {
        public float speed = 10f;
        public float lookSensitivity = 0.15f;

        private Camera m_camera;
        private float m_yaw, m_pitch;
        private CursorLockMode m_oldLock;
        private bool m_oldVisible;

        private void Awake() {
            m_camera = gameObject.AddComponent<Camera>();
            m_camera.depth = 100f;     //drawn over every game camera
            m_camera.enabled = false;
        }

        private void OnEnable() {
            if (m_camera == null) return;

            //Start where the game camera is
            Camera from = Camera.main;
            if (from != null && from != m_camera) {
                transform.SetPositionAndRotation(from.transform.position, from.transform.rotation);
                m_camera.fieldOfView = from.fieldOfView;
            }
            Vector3 e = transform.eulerAngles;
            m_yaw = e.y;
            m_pitch = e.x > 180f ? e.x - 360f : e.x;

            m_oldLock = Cursor.lockState;
            m_oldVisible = Cursor.visible;
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
            m_camera.enabled = true;
        }

        private void OnDisable() {
            if (m_camera != null) m_camera.enabled = false;
            Cursor.lockState = m_oldLock;
            Cursor.visible = m_oldVisible;
        }

        private void Update() {
            Keyboard kb = SimInput.RealKeyboard;
            Mouse mouse = SimInput.RealMouse;
            if (kb == null || mouse == null) return;

            float scroll = mouse.scroll.ReadValue().y;
            if (Mathf.Abs(scroll) > 0.01f) speed = Mathf.Clamp(speed * (scroll > 0f ? 1.2f : 1f / 1.2f), 0.5f, 200f);

            if (!mouse.rightButton.isPressed) return;

            Vector2 look = mouse.delta.ReadValue() * lookSensitivity;
            m_yaw += look.x;
            m_pitch = Mathf.Clamp(m_pitch - look.y, -89f, 89f);
            transform.rotation = Quaternion.Euler(m_pitch, m_yaw, 0f);

            Vector3 move = Vector3.zero;
            if (kb.wKey.isPressed) move += Vector3.forward;
            if (kb.sKey.isPressed) move += Vector3.back;
            if (kb.dKey.isPressed) move += Vector3.right;
            if (kb.aKey.isPressed) move += Vector3.left;
            if (kb.eKey.isPressed) move += Vector3.up;
            if (kb.qKey.isPressed) move += Vector3.down;
            float fast = kb.leftShiftKey.isPressed ? 3f : 1f;

            //Unscaled time: still flies with the game paused or slowed down
            transform.position += transform.rotation * move.normalized * (speed * fast * Time.unscaledDeltaTime);
        }
    }
}
