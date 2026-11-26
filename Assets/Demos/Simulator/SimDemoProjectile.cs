using UnityEngine;

namespace AIToolkit.Simulation.Demo {

    //A ball that flies straight and tags the first character of the other team it touches
    public class SimDemoProjectile : MonoBehaviour {
        private const float Radius = 0.12f;
        private const float Lifetime = 3f;

        private SimDemoCharacter m_owner;
        private Vector3 m_velocity;
        private float m_dieAt;

        public static void Spawn(SimDemoCharacter owner, Vector3 position, Vector3 direction, float speed) {
            GameObject go = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            go.name = "Projectile";
            Destroy(go.GetComponent<Collider>());
            go.transform.position = position;
            go.transform.localScale = Vector3.one * (Radius * 2f);
            if (owner.body != null) go.GetComponent<Renderer>().sharedMaterial = owner.body.sharedMaterial;

            var p = go.AddComponent<SimDemoProjectile>();
            p.m_owner = owner;
            p.m_velocity = direction.normalized * speed;
            p.m_dieAt = Time.time + Lifetime;
        }

        private void Update() {
            if (Time.time >= m_dieAt) {
                Destroy(gameObject);
                return;
            }

            Vector3 step = m_velocity * Time.deltaTime;
            float distance = step.magnitude;
            RaycastHit[] hits = Physics.SphereCastAll(transform.position, Radius, step / Mathf.Max(distance, 0.0001f), distance, ~0, QueryTriggerInteraction.Ignore);

            RaycastHit? nearest = null;
            foreach (RaycastHit h in hits) {
                if (m_owner != null && h.collider.transform.IsChildOf(m_owner.transform)) continue;
                if (nearest == null || h.distance < nearest.Value.distance) nearest = h;
            }

            if (nearest != null) {
                SimDemoCharacter victim = nearest.Value.collider.GetComponentInParent<SimDemoCharacter>();
                if (victim != null && m_owner != null && victim.team != m_owner.team) victim.Hit(m_owner);
                Destroy(gameObject);
                return;
            }

            transform.position += step;
        }
    }
}
