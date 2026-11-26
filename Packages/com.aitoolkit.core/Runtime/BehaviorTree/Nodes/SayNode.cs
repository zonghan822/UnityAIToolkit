using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using UnityEngine;

namespace AIToolkit {

    //Shows a message in a speech bubble above the agent (AISpeechBubble, added by itself if missing), e.g. "Over there!"
    //when it spots the player or "Reloading!" before a reload. One of Message / Alternatives is picked at random each
    //time. {Key} in the text is replaced by that blackboard value: {Target} the target's name, {LastKnownPosition} a
    //position; {Agent} is the agent's own name.
    [Serializable]
    [BTNodeInfo("Action/Say", "Shows a message in a speech bubble above the agent for a few seconds. " +
                              "Picks one of its lines at random; {Key} is replaced by that blackboard value. " +
                              "Succeeds straight away, or once the bubble is gone with Wait Until Done.")]
    public class Say : ActionNode {
        [TextArea(1, 3)] public string message = "Hey!";
        [Tooltip("Optional. Other lines it may say instead: one of Message and these is picked at random each time.")]
        public List<string> alternatives = new List<string>();
        [Tooltip("Seconds the bubble stays up")]
        [Min(0.1f)] public float duration = 2f;
        [Tooltip("Wait until the bubble is gone before succeeding. Off: succeeds straight away and the bubble stays up while the tree carries on.")]
        public bool waitUntilDone = false;
        [Tooltip("Seconds before this node says anything again. Ticked again sooner, it just succeeds without a bubble, " +
                 "so a Say in a fast loop (e.g. before every shot) doesn't chatter. 0: every time.")]
        [Min(0f)] public float repeatDelay = 0f;

        [NonSerialized] private float m_nextAllowed = float.NegativeInfinity;
        [NonSerialized] private float m_shownUntil;
        [NonSerialized] private bool m_said;
        [NonSerialized] private string m_lastLine;

        private static readonly Regex s_placeholder = new Regex(@"\{([^{}]+)\}");

        public override string Summary {
            get {
                string line = string.IsNullOrEmpty(message) ? "(nothing)" : message.Length > 24 ? message.Substring(0, 22) + "…" : message;
                string more = alternatives != null && alternatives.Count > 0 ? $" +{alternatives.Count} more" : "";
                string wait = waitUntilDone ? ", waits" : "";
                string delay = repeatDelay > 0f ? $", every {repeatDelay:0.#}s at most" : "";
                return $"\"{line}\"{more}, {duration:0.#}s{wait}{delay}";
            }
        }

        public override string LiveDetails => m_lastLine != null ? $"Said \"{m_lastLine}\"" : null;

        protected override void OnStart() {
            m_said = false;
            if (Time.time < m_nextAllowed) return;

            string line = Fill(PickLine());
            if (string.IsNullOrEmpty(line)) return;

            AISpeechBubble.For(Agent.gameObject).Show(line, duration);
            m_lastLine = line;
            m_said = true;
            m_shownUntil = Time.time + duration;
            m_nextAllowed = Time.time + repeatDelay;
        }

        protected override NodeState OnUpdate() {
            if (!waitUntilDone || !m_said) return NodeState.Success;
            return Time.time >= m_shownUntil ? NodeState.Success : NodeState.Running;
        }

        private string PickLine() {
            int extra = alternatives != null ? alternatives.Count : 0;
            int pick = extra > 0 ? UnityEngine.Random.Range(0, extra + 1) : 0;
            return pick == 0 ? message : alternatives[pick - 1];
        }

        //{Key} -> the blackboard value ({Agent}: the agent's name). Unknown keys are left as they are.
        private string Fill(string line) {
            if (string.IsNullOrEmpty(line) || line.IndexOf('{') < 0) return line;
            return s_placeholder.Replace(line, m => {
                string key = m.Groups[1].Value;
                if (key == "Agent") return Agent.name;
                if (!Blackboard.Has(key)) return m.Value;
                switch (Blackboard.GetRaw(key)) {
                    case null: return "";
                    case Component c: return c != null ? c.name : "";
                    case GameObject go: return go != null ? go.name : "";
                    case Vector3 v: return $"({v.x:0.#}, {v.y:0.#}, {v.z:0.#})";
                    case float f: return f.ToString("0.##");
                    case object o: return o.ToString();
                }
            });
        }
    }
}
