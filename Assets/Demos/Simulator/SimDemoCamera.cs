using UnityEngine;

namespace AIToolkit.Simulation.Demo {

    //Over-the-shoulder camera that follows whichever player the Simulator is watching
    //(F2 to watch the next one). Locks the cursor while you play a character.
    [RequireComponent(typeof(Camera))]
    public class SimDemoCamera : MonoBehaviour {
        public float distance = 4f;
        public float shoulder = 0.7f;
        public float height = 0.35f;
        public LayerMask collisionMask = ~0;

        private Transform m_following;

        private void LateUpdate() {
            SimulatedPlayer watched = Simulator.Watched;
            SimDemoCharacter character = watched != null ? watched.GetComponent<SimDemoCharacter>()
                : Simulator.IsSimulating ? null : PlayedByYou();
            UpdateCursor();
            if (character == null || character.viewPivot == null) return;

            Transform pivot = character.viewPivot;
            Vector3 offset = -pivot.forward * distance + pivot.right * shoulder + Vector3.up * height;
            Vector3 wanted = pivot.position + offset;

            //Don't go through walls
            if (Physics.SphereCast(pivot.position, 0.2f, offset.normalized, out RaycastHit hit, offset.magnitude, collisionMask, QueryTriggerInteraction.Ignore)
                && !hit.collider.transform.IsChildOf(character.transform)) {
                wanted = pivot.position + offset.normalized * Mathf.Max(0.3f, hit.distance - 0.1f);
            }

            bool snap = m_following != pivot;
            m_following = pivot;
            transform.position = snap ? wanted : Vector3.Lerp(transform.position, wanted, 1f - Mathf.Exp(-20f * Time.deltaTime));
            transform.rotation = pivot.rotation;
        }

        //Not simulating: the character your keyboard and mouse ended up paired with
        private static SimDemoCharacter PlayedByYou() {
            foreach (SimDemoCharacter c in SimDemoCharacter.All) {
                var input = c.GetComponent<UnityEngine.InputSystem.PlayerInput>();
                if (input != null && input.user.valid && input.user.pairedDevices.Count > 0) return c;
            }
            return null;
        }

        private static void UpdateCursor() {
            if (Simulator.Active != null && Simulator.Active.FreeCameraOn) return;
            bool playing = !Simulator.IsSimulating || Simulator.HumanControlled != null;
            Cursor.lockState = playing ? CursorLockMode.Locked : CursorLockMode.None;
            Cursor.visible = !playing;
        }

        private void OnGUI() {
            if (Simulator.Active != null && Simulator.Active.FreeCameraOn) return;
            Vector2 c = new Vector2(Screen.width * 0.5f, Screen.height * 0.5f);
            GUI.Label(new Rect(c.x - 6f, c.y - 10f, 20f, 20f), "+");
        }
    }
}
