using AIToolkit;
using UnityEngine;

namespace AIToolkit.Simulation.Demo {

    //Demo game rules: two teams, a point for every tag. Also points each character's AIAgent at the
    //nearest opponent, so the same behavior trees work for either team.
    public class SimDemoArena : MonoBehaviour {
        private static readonly string[] TeamNames = { "Red", "Blue" };
        private static readonly int[] s_scores = new int[2];

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics() {
            s_scores[0] = 0;
            s_scores[1] = 0;
        }

        private float m_nextPick;
        private GUIStyle m_style;

        public static void AddPoint(int team) {
            if (team >= 0 && team < s_scores.Length) s_scores[team]++;
        }

        private void Update() {
            if (Time.time < m_nextPick) return;
            m_nextPick = Time.time + 0.25f;

            foreach (SimDemoCharacter c in SimDemoCharacter.All) {
                AIAgent agent = c.GetComponent<AIAgent>();
                if (agent == null) continue;

                SimDemoCharacter best = null;
                float bestDistance = float.PositiveInfinity;
                foreach (SimDemoCharacter other in SimDemoCharacter.All) {
                    if (other.team == c.team) continue;
                    float d = (other.transform.position - c.transform.position).sqrMagnitude;
                    if (d < bestDistance) {
                        bestDistance = d;
                        best = other;
                    }
                }
                agent.target = best != null ? best.transform : null;
            }
        }

        private void OnGUI() {
            if (m_style == null) m_style = new GUIStyle(GUI.skin.box) { richText = true, fontSize = 14, alignment = TextAnchor.MiddleCenter };

            string score = $"<color=#ff6b6b><b>{TeamNames[0]} {s_scores[0]}</b></color>   –   <color=#6bb5ff><b>{s_scores[1]} {TeamNames[1]}</b></color>";
            GUI.Box(new Rect(Screen.width - 230f, 10f, 220f, 32f), score, m_style);

            const string help = "When you play: WASD move · mouse look · Space jump · left click shoot · Shift sprint     J: spawn / remove a late joiner";
            GUI.Label(new Rect(10f, Screen.height - 26f, Screen.width - 20f, 20f), help);
        }
    }
}
