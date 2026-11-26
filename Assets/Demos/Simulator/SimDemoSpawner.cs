using UnityEngine;
using UnityEngine.InputSystem;

namespace AIToolkit.Simulation.Demo {

    //Press J to spawn a player from a prefab while playing, and J again to remove it. With Simulation Mode on,
    //the Simulator spots it joining and plays it with the setup for its Player Number.
    public class SimDemoSpawner : MonoBehaviour {
        public GameObject prefab;
        public string spawnedName = "Late Joiner";
        public Key key = Key.J;

        private GameObject m_spawned;

        private void Update() {
            Keyboard kb = SimInput.RealKeyboard;
            if (kb == null || prefab == null || key == Key.None || !kb[key].wasPressedThisFrame) return;

            if (m_spawned != null) {
                Destroy(m_spawned);
                m_spawned = null;
                return;
            }
            m_spawned = Instantiate(prefab, transform.position, transform.rotation);
            m_spawned.name = spawnedName;
        }
    }
}
