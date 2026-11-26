using UnityEngine;
using UnityEngine.InputSystem;

namespace AIToolkit.Demo {

    //Minimal top-down player for the AI Toolkit demo scene. Guards hunt this.
    [RequireComponent(typeof(CharacterController))]
    public class DemoPlayer : MonoBehaviour {
        public float walkSpeed = 5f;
        public float sprintSpeed = 7.5f;
        public Renderer body;

        private CharacterController m_controller;
        private Vector3 m_spawn;
        private int m_timesCaught;
        private float m_flashUntil;
        private Color m_baseColor;
        private AIRuntimeOverlay m_overlay;

        private void Start() {
            m_controller = GetComponent<CharacterController>();
            m_spawn = transform.position;
            if (body != null) m_baseColor = body.material.color;
            m_overlay = FindAnyObjectByType<AIRuntimeOverlay>();
        }

        private void Update() {
            Keyboard kb = Keyboard.current;
            if (kb == null) return;

            Vector3 input = Vector3.zero;
            if (kb.wKey.isPressed || kb.upArrowKey.isPressed) input.z += 1f;
            if (kb.sKey.isPressed || kb.downArrowKey.isPressed) input.z -= 1f;
            if (kb.dKey.isPressed || kb.rightArrowKey.isPressed) input.x += 1f;
            if (kb.aKey.isPressed || kb.leftArrowKey.isPressed) input.x -= 1f;
            input = Vector3.ClampMagnitude(input, 1f);

            float speed = kb.leftShiftKey.isPressed ? sprintSpeed : walkSpeed;
            m_controller.SimpleMove(input * speed);
            if (input.sqrMagnitude > 0.01f) transform.rotation = Quaternion.LookRotation(input);

            if (kb.tabKey.wasPressedThisFrame && m_overlay != null) m_overlay.visible = !m_overlay.visible;

            if (body != null) body.material.color = Time.time < m_flashUntil ? Color.red : m_baseColor;
        }

        //Sent by the AttackTarget behaviour tree node
        private void OnAIAttack(AIAgent attacker) {
            m_timesCaught++;
            m_flashUntil = Time.time + 0.4f;
            Debug.Log($"Caught by {attacker.name}! ({m_timesCaught} times)", attacker);

            m_controller.enabled = false;
            transform.position = m_spawn;
            m_controller.enabled = true;
        }

        private void OnGUI() {
            GUI.Box(new Rect(10f, 10f, 300f, 70f),
                "AI Toolkit Demo\n" +
                "WASD / arrows: move   Shift: sprint   Tab: AI labels\n" +
                $"Times caught: {m_timesCaught}");
        }
    }
}
