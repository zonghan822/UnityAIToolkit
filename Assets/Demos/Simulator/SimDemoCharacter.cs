using System.Collections.Generic;
using AIToolkit;
using UnityEngine;
using UnityEngine.InputSystem;

namespace AIToolkit.Simulation.Demo {

    //An ordinary player character for the demo arena. It knows nothing about the Simulator: it only
    //reads its PlayerInput's actions (Move, Look, Jump, Attack, Sprint), so a bot pressing virtual keys
    //and a person on a real keyboard play it the same way.
    [RequireComponent(typeof(CharacterController), typeof(PlayerInput))]
    public class SimDemoCharacter : MonoBehaviour {
        public static readonly List<SimDemoCharacter> All = new List<SimDemoCharacter>();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics() => All.Clear();

        [Header("Team")]
        public int team;
        public Renderer body;

        [Header("View")]
        [Tooltip("Child at eye height. Looking up/down tilts it; looking left/right turns the whole character.")]
        public Transform viewPivot;
        [Tooltip("Degrees per unit of mouse movement")]
        public float mouseSensitivity = 0.12f;
        [Tooltip("Degrees per second at full stick")]
        public float stickTurnSpeed = 220f;

        [Header("Movement")]
        public float moveSpeed = 4.5f;
        public float sprintSpeed = 7f;
        public float jumpHeight = 1.3f;
        public float gravity = -20f;

        [Header("Shooting")]
        public float fireInterval = 0.2f;
        public float projectileSpeed = 30f;

        public int Hits { get; private set; }

        private PlayerInput m_input;
        private CharacterController m_controller;
        private InputAction m_move, m_look, m_jump, m_attack, m_sprint;
        private float m_pitch, m_verticalSpeed, m_nextFire, m_flashUntil;
        private Vector3 m_spawnPosition;
        private Quaternion m_spawnRotation;
        private Color m_color;

        private void Awake() {
            m_input = GetComponent<PlayerInput>();
            m_controller = GetComponent<CharacterController>();
            m_spawnPosition = transform.position;
            m_spawnRotation = transform.rotation;
            if (body != null) m_color = body.material.color;
        }

        private void OnEnable() => All.Add(this);
        private void OnDisable() => All.Remove(this);

        private void Start() {
            InputActionAsset actions = m_input.actions;
            m_move = actions.FindAction("Move");
            m_look = actions.FindAction("Look");
            m_jump = actions.FindAction("Jump");
            m_attack = actions.FindAction("Attack");
            m_sprint = actions.FindAction("Sprint");
        }

        private void Update() {
            if (m_move == null) return;
            float dt = Time.deltaTime;

            // Look: the mouse moves by a distance per frame, a stick by a speed
            Vector2 look = m_look.ReadValue<Vector2>();
            bool mouse = m_input.currentControlScheme == "KeyboardMouse";
            Vector2 turn = mouse ? look * mouseSensitivity : look * (stickTurnSpeed * dt);
            transform.Rotate(0f, turn.x, 0f);
            m_pitch = Mathf.Clamp(m_pitch - turn.y, -70f, 70f);
            if (viewPivot != null) viewPivot.localRotation = Quaternion.Euler(m_pitch, 0f, 0f);

            // Move, relative to where the character faces
            Vector2 move = Vector2.ClampMagnitude(m_move.ReadValue<Vector2>(), 1f);
            float speed = m_sprint != null && m_sprint.IsPressed() ? sprintSpeed : moveSpeed;
            Vector3 velocity = (transform.right * move.x + transform.forward * move.y) * speed;

            if (m_controller.isGrounded && m_verticalSpeed < 0f) m_verticalSpeed = -2f;
            if (m_jump != null && m_jump.WasPressedThisFrame() && m_controller.isGrounded) m_verticalSpeed = Mathf.Sqrt(jumpHeight * -2f * gravity);
            m_verticalSpeed += gravity * dt;
            velocity.y = m_verticalSpeed;
            m_controller.Move(velocity * dt);

            if (m_attack != null && m_attack.IsPressed() && Time.time >= m_nextFire) Fire();

            if (body != null) body.material.color = Time.time < m_flashUntil ? Color.white : m_color;
        }

        private void Fire() {
            m_nextFire = Time.time + fireInterval;
            Transform from = viewPivot != null ? viewPivot : transform;
            SimDemoProjectile.Spawn(this, from.position + from.forward * 0.6f, from.forward, projectileSpeed);
        }

        //A projectile from the other team hit this character: back to spawn, point to them
        public void Hit(SimDemoCharacter by) {
            Hits++;
            m_flashUntil = Time.time + 0.25f;
            if (by != null) SimDemoArena.AddPoint(by.team);

            m_controller.enabled = false;
            transform.SetPositionAndRotation(m_spawnPosition, m_spawnRotation);
            m_verticalSpeed = 0f;
            m_controller.enabled = true;

            //A fresh start for a bot too: its lap, route and memory begin again from the spawn
            if (TryGetComponent(out AIAgent agent)) agent.RestartTree();
        }
    }
}
