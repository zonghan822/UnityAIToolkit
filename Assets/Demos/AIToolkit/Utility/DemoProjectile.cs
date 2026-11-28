using UnityEngine;

namespace AIToolkit.Demo {

    //A small ball that flies straight, damages the first DemoHealth it touches (never its owner's, and telling it which
    //way the ball was flying), and stops at walls
    public class DemoProjectile : MonoBehaviour {
        private const float Radius = 0.12f;
        private const float Lifetime = 3f;

        private GameObject m_owner;
        private Vector3 m_velocity;
        private int m_damage;
        private float m_dieAt;

        public static void Spawn(GameObject owner, Vector3 position, Vector3 direction, float speed, int damage, Color color) {
            GameObject go = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            go.name = "Projectile";
            Destroy(go.GetComponent<Collider>());
            go.transform.position = position;
            go.transform.localScale = Vector3.one * Radius * 2f;
            Renderer r = go.GetComponent<Renderer>();
            r.material.color = color;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;

            var p = go.AddComponent<DemoProjectile>();
            p.m_owner = owner;
            p.m_velocity = direction.normalized * speed;
            p.m_damage = damage;
            p.m_dieAt = Time.time + Lifetime;
        }

        private void Update() {
            if (Time.time >= m_dieAt) {
                Destroy(gameObject);
                return;
            }

            Vector3 step = m_velocity * Time.deltaTime;
            float distance = step.magnitude;
            RaycastHit? nearest = null;
            foreach (RaycastHit h in Physics.SphereCastAll(transform.position, Radius, step / Mathf.Max(distance, 0.0001f), distance, ~0, QueryTriggerInteraction.Ignore)) {
                if (m_owner != null && h.transform.IsChildOf(m_owner.transform)) continue;
                if (nearest == null || h.distance < nearest.Value.distance) nearest = h;
            }

            if (nearest.HasValue) {
                DemoHealth health = nearest.Value.collider.GetComponentInParent<DemoHealth>();
                if (health != null) health.TakeDamage(m_damage, m_velocity);
                Destroy(gameObject);
                return;
            }
            transform.position += step;
        }
    }
}
