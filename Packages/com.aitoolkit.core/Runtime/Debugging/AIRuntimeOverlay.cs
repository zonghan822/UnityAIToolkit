using UnityEngine;

namespace AIToolkit {

    //Draws each agent's current behaviour above its head in the Game view.
    //Works in builds too, so QA can report "the guard was stuck in Investigate".
    [AddComponentMenu("AI Toolkit/AI Runtime Overlay")]
    public class AIRuntimeOverlay : MonoBehaviour {
        public bool visible = true;
        public float heightOffset = 2.3f;

        private GUIStyle m_style;

        private void OnGUI() {
            if (!visible) return;
            Camera cam = Camera.main;
            if (cam == null) return;

            if (m_style == null) {
                m_style = new GUIStyle(GUI.skin.box) {
                    fontSize = 12,
                    alignment = TextAnchor.MiddleCenter,
                    richText = true
                };
            }

            foreach (AIAgent agent in AIAgent.All) {
                if (agent == null || agent.Runner == null) continue;

                Vector3 screen = cam.WorldToScreenPoint(agent.transform.position + Vector3.up * heightOffset);
                if (screen.z <= 0f) continue;

                BehaviorTreeRunner r = agent.Runner;
                string branch = r.ActiveBranch != null ? r.ActiveBranch.DisplayName : "-";
                string action = r.ActiveAction != null ? r.ActiveAction.DisplayName : "-";
                string eye = agent.TargetVisible ? " <color=#ff5050>●</color>" : "";
                string text = $"<b>{branch}</b>{eye}\n<size=10>{action}</size>";

                Vector2 size = m_style.CalcSize(new GUIContent(text));
                size.x = Mathf.Max(size.x + 8f, 90f);
                var rect = new Rect(screen.x - size.x * 0.5f, Screen.height - screen.y - size.y, size.x, size.y);
                GUI.Box(rect, text, m_style);
            }
        }
    }
}
