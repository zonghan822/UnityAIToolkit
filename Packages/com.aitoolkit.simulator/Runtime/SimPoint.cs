using System.Collections.Generic;
using UnityEngine;

namespace AIToolkit.Simulation {

    //A named spot in the scene that simulated players can be told to go to (Move To Point node).
    [AddComponentMenu("AI Toolkit/Simulator/Sim Point")]
    public class SimPoint : MonoBehaviour {
        private static readonly List<SimPoint> s_all = new List<SimPoint>();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics() => s_all.Clear();

        [Tooltip("Name used by Move To Point. Empty: the object's name.")]
        public string pointName = "";
        public Color color = new Color(0.4f, 0.9f, 1f);

        public string PointName => string.IsNullOrEmpty(pointName) ? name : pointName;
        public static IReadOnlyList<SimPoint> All => s_all;

        private void OnEnable() {
            if (!s_all.Contains(this)) s_all.Add(this);
        }

        private void OnDisable() => s_all.Remove(this);

        public static SimPoint Find(string pointName) {
            if (string.IsNullOrEmpty(pointName)) return null;
            foreach (SimPoint p in s_all) {
                if (p != null && p.PointName == pointName) return p;
            }
            return null;
        }

        private void OnDrawGizmos() {
            Gizmos.color = color;
            Gizmos.DrawWireSphere(transform.position + Vector3.up * 0.1f, 0.35f);
            Gizmos.DrawLine(transform.position, transform.position + Vector3.up * 1.5f);
        }
    }
}
