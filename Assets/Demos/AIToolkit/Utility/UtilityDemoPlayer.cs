using UnityEngine;
using UnityEngine.InputSystem;

namespace AIToolkit.Demo {

    //The player in the utility demo: WASD to move, the mouse to aim, left click to shoot. Fights the soldier.
    [RequireComponent(typeof(CharacterController), typeof(DemoHealth))]
    public class UtilityDemoPlayer : MonoBehaviour {
        public float walkSpeed = 5f;
        public float sprintSpeed = 7.5f;
        [Min(0.05f)] public float fireInterval = 0.25f;
        public float projectileSpeed = 26f;
        [Min(1)] public int damage = 1;
        public Renderer body;
        public UtilitySoldier soldier;

        private CharacterController m_controller;
        private DemoHealth m_health;
        private Vector3 m_spawn;
        private float m_nextShot;
        private float m_flashUntil;
        private int m_deaths;
        private Color m_baseColor;

        private void Start() {
            m_controller = GetComponent<CharacterController>();
            m_health = GetComponent<DemoHealth>();
            m_spawn = transform.position;
            if (body != null) m_baseColor = body.material.color;
            m_health.Damaged += () => m_flashUntil = Time.time + 0.2f;
            m_health.Died += () => {
                m_deaths++;
                Respawn();
            };
        }

        private void Update() {
            Keyboard kb = Keyboard.current;
            Mouse mouse = Mouse.current;
            if (kb == null) return;

            Vector3 input = Vector3.zero;
            if (kb.wKey.isPressed) input.z += 1f;
            if (kb.sKey.isPressed) input.z -= 1f;
            if (kb.dKey.isPressed) input.x += 1f;
            if (kb.aKey.isPressed) input.x -= 1f;
            input = Vector3.ClampMagnitude(input, 1f);
            m_controller.SimpleMove(input * (kb.leftShiftKey.isPressed ? sprintSpeed : walkSpeed));

            //Face where the mouse points on the ground
            if (mouse != null && Camera.main != null) {
                Ray ray = Camera.main.ScreenPointToRay(mouse.position.ReadValue());
                var ground = new Plane(Vector3.up, transform.position + Vector3.up * 1.2f);
                if (ground.Raycast(ray, out float enter)) {
                    Vector3 look = ray.GetPoint(enter) - transform.position;
                    look.y = 0f;
                    if (look.sqrMagnitude > 0.01f) transform.rotation = Quaternion.LookRotation(look);
                }
                if (mouse.leftButton.isPressed && Time.time >= m_nextShot) Shoot();
            }

            if (kb.rKey.wasPressedThisFrame) ResetDemo();
            if (body != null) body.material.color = Time.time < m_flashUntil ? Color.red : m_baseColor;
        }

        private void Shoot() {
            m_nextShot = Time.time + fireInterval;
            Vector3 from = transform.position + Vector3.up * 1.2f + transform.forward * 0.6f;
            DemoProjectile.Spawn(gameObject, from, transform.forward, projectileSpeed, damage, new Color(0.3f, 0.8f, 1f));
        }

        private void Respawn() {
            m_health.ResetHealth();
            m_controller.enabled = false;
            transform.position = m_spawn;
            m_controller.enabled = true;
        }

        private void ResetDemo() {
            Respawn();
            if (soldier != null) soldier.ResetSoldier();
            foreach (DemoHealthPack pack in FindObjectsByType<DemoHealthPack>()) pack.ResetPack();
        }

        private void OnGUI() {
            string soldierLine = soldier != null ? $"Soldier downed: {soldier.TimesDowned}" : "";
            GUI.Box(new Rect(10f, 10f, 330f, 92f),
                "Utility AI Demo\n" +
                "WASD: move   Shift: sprint   Mouse: aim   Click: shoot   R: reset\n" +
                $"Your HP: {(m_health != null ? m_health.Current : 0)}/{(m_health != null ? m_health.maxHealth : 0)}   Times down: {m_deaths}\n" +
                soldierLine);
        }
    }
}
