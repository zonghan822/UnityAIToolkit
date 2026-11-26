using UnityEngine;

namespace AIToolkit.Demo {

    //Heals whoever is hurt and walks over it (soldier or player), then comes back after a while
    public class DemoHealthPack : MonoBehaviour {
        [Min(0.1f)] public float pickupRadius = 1.3f;
        [Min(0f)] public float respawnTime = 12f;
        public Renderer visual;

        public bool Ready { get; private set; } = true;

        private float m_readyAt;

        private void Update() {
            if (visual != null) visual.transform.Rotate(0f, 90f * Time.deltaTime, 0f, Space.World);

            if (!Ready) {
                if (Time.time < m_readyAt) return;
                SetReady(true);
            }

            foreach (DemoHealth health in FindObjectsByType<DemoHealth>()) {
                if (health.IsDead || health.IsFull) continue;
                Vector3 d = health.transform.position - transform.position;
                d.y = 0f;
                if (d.magnitude > pickupRadius) continue;

                health.ResetHealth();
                m_readyAt = Time.time + respawnTime;
                SetReady(false);
                return;
            }
        }

        public void ResetPack() => SetReady(true);

        private void SetReady(bool ready) {
            Ready = ready;
            if (visual != null) visual.enabled = ready;
        }
    }
}
