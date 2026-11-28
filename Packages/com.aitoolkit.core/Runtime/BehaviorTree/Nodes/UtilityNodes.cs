using System;
using System.Collections.Generic;
using System.Text;
using UnityEngine;

namespace AIToolkit {

    // --------UTILITY AI-------
    //A Utility Selector scores each of its children and runs the one with the highest score (its utility,
    //also called weight or priority). Each child gets its score from a Utility Score node on top of it, which
    //multiplies a Weight by any number of considerations: one input each (distance to target, a blackboard
    //value, ...), turned into a 0-1 score by a response curve.
    //
    //  Utility Selector
    //  ├─ Utility Score "Flee"    weight 1  × low health
    //  ├─ Utility Score "Reload"  weight 1  × empty magazine
    //  └─ Utility Score "Attack"  weight 1  × target visible × in range
    //
    //Any node can be scored by implementing IUtilityScorer.

    public interface IUtilityScorer {
        //The child's current utility. Called when its Utility Selector re-scores, not every tick.
        float Score();
    }

    public enum UtilityInput {
        Constant,           //Value
        DistanceToTarget,   //metres; very far when there is no target
        TargetVisible,      //1 while the agent sees its target, else 0
        HasTarget,          //1 when the agent has a target, else 0
        BlackboardValue,    //a float, int or bool in the blackboard (bool: 1 / 0), 0 if missing
        HasBlackboardKey,   //1 if the key exists, else 0
        Random,             //0-1, rolled every time it's scored
        Custom,             //a value from game code, see UtilityInputs.Register
        LineOfSight,        //1 while nothing blocks the line between the agent and its target, whichever way either faces
                            //(the target could shoot it), else 0. Unlike Target Visible, ignores the agent's vision cone.
        CoverDistance,      //metres to the closest spot the target can't see, searched out to Max; very far when there
                            //is none (or no target). With a falling curve: "cover is a few steps away". Pairs with
                            //Take Cover set to Nearest.
        SecondsSinceHit     //seconds since the agent was last hit (AIAgent.NoticeHitFrom); very large if never, or after
                            //Forget Hit. With a falling curve: "just got shot". Pairs with Face Hit Direction.
    }

    public enum UtilityCombine {
        Multiply,   //every consideration must be high (one 0 vetoes the option)
        Average,
        Lowest,
        Highest
    }

    //One reason for (or against) an option: an input, mapped to 0-1 between Min and Max, through a curve
    [Serializable]
    public class UtilityConsideration {
        [Tooltip("Name shown in the debugger, e.g. Low Health")]
        public string label = "";
        public UtilityInput input = UtilityInput.Constant;
        [Tooltip("Blackboard Value / Has Blackboard Key: the blackboard key. Custom: the name given to UtilityInputs.Register.")]
        [UtilityInputName(onlyWhenCustom = true)]
        public string key = "";
        [Tooltip("Constant: the value")]
        public float value = 1f;
        [Tooltip("Input at or below this is the left end of the curve")]
        public float min = 0f;
        [Tooltip("Input at or above this is the right end of the curve. Min = Max: treated as 0 to 1.")]
        public float max = 1f;
        [Tooltip("Turns the input (left: at Min, right: at Max) into a score from 0 (bottom) to 1 (top). " +
                 "E.g. rising for 'more is better', falling for 'less is better'. Empty: a straight rising line.")]
        public AnimationCurve curve = AnimationCurve.Linear(0f, 0f, 1f, 1f);

        //Last time it was scored, for the debugger
        [NonSerialized] public float lastInput;
        [NonSerialized] public float lastScore;

        public string Name => !string.IsNullOrEmpty(label) ? label
            : input == UtilityInput.BlackboardValue || input == UtilityInput.HasBlackboardKey || input == UtilityInput.Custom ? $"{input} {key}"
            : input.ToString();

        public float Evaluate(AIAgent agent, Blackboard blackboard) {
            float raw = Read(agent, blackboard);
            lastInput = raw;

            float lo = min, hi = max;
            if (Mathf.Approximately(lo, hi)) { lo = 0f; hi = 1f; }
            float t = float.IsNaN(raw) ? 0f : Mathf.InverseLerp(lo, hi, raw);
            float s = curve != null && curve.length > 0 ? curve.Evaluate(t) : t;
            lastScore = float.IsNaN(s) ? 0f : Mathf.Clamp01(s);
            return lastScore;
        }

        private float Read(AIAgent agent, Blackboard blackboard) {
            switch (input) {
                case UtilityInput.Constant: return value;
                case UtilityInput.DistanceToTarget: return agent != null && agent.Target != null ? agent.DistanceToTarget : float.MaxValue;
                case UtilityInput.TargetVisible: return agent != null && agent.TargetVisible ? 1f : 0f;
                case UtilityInput.HasTarget: return agent != null && agent.Target != null ? 1f : 0f;
                case UtilityInput.BlackboardValue: return ToFloat(blackboard != null ? blackboard.GetRaw(key) : null);
                case UtilityInput.HasBlackboardKey: return blackboard != null && blackboard.Has(key) ? 1f : 0f;
                case UtilityInput.Random: return UnityEngine.Random.value;
                case UtilityInput.Custom: return UtilityInputs.Read(key, agent);
                case UtilityInput.LineOfSight: return agent != null && agent.HasClearLineToTarget ? 1f : 0f;
                case UtilityInput.CoverDistance: return TakeCover.NearestCoverDistance(agent, max > min ? max : 10f);
                case UtilityInput.SecondsSinceHit: return agent != null ? agent.SecondsSinceHit : float.PositiveInfinity;
                default: return 0f;
            }
        }

        private static float ToFloat(object o) {
            switch (o) {
                case float f: return f;
                case int i: return i;
                case double d: return (float)d;
                case bool b: return b ? 1f : 0f;
                default: return 0f;
            }
        }
    }

    //Inputs only the game knows (health, ammo, ...) for Custom considerations. Register once, e.g. in Awake:
    //  UtilityInputs.Register("Health", agent => agent.GetComponent<Health>().Fraction);
    //(Writing the value to the agent's blackboard and using Blackboard Value works too.)
    public static class UtilityInputs {
        private static readonly Dictionary<string, Func<AIAgent, float>> s_inputs = new Dictionary<string, Func<AIAgent, float>>();
        private static readonly HashSet<string> s_warned = new HashSet<string>();

        public static void Register(string name, Func<AIAgent, float> read) {
            if (string.IsNullOrEmpty(name) || read == null) return;
            s_inputs[name] = read;
        }

        public static void Unregister(string name) {
            if (name != null) s_inputs.Remove(name);
        }

        public static bool IsRegistered(string name) => name != null && s_inputs.ContainsKey(name);

        //Every registered name, e.g. for the Key dropdown in the Behavior Editor. To have yours listed outside Play
        //Mode too, also mark the method that registers them [UnityEditor.InitializeOnLoadMethod] (inside #if UNITY_EDITOR).
        public static IEnumerable<string> Names => s_inputs.Keys;

        internal static float Read(string name, AIAgent agent) {
            if (name != null && s_inputs.TryGetValue(name, out Func<AIAgent, float> read)) {
                try { return read(agent); }
                catch (Exception e) { Debug.LogException(e); return 0f; }
            }
            if (s_warned.Add(name ?? "")) Debug.LogWarning($"[AI Toolkit] No utility input named \"{name}\". Register it with UtilityInputs.Register.");
            return 0f;
        }
    }


    [Serializable]
    [BTNodeInfo("Utility/Utility Score", "Gives its child a score (utility) for the Utility Selector above it: Weight × its considerations combined. " +
                                          "Each consideration reads one input (distance to target, a blackboard value, ...) and turns it into 0-1 with a curve. " +
                                          "Title it after the option (e.g. Attack). It runs its child unchanged.")]
    public class UtilityScore : DecoratorNode, IUtilityScorer {
        [Tooltip("Multiplies the combined considerations. With no considerations, the score is just this.")]
        public float weight = 1f;
        [Tooltip("How the considerations add up. Multiply: all of them must be high, and any one at 0 rules the option out.")]
        public UtilityCombine combine = UtilityCombine.Multiply;
        public List<UtilityConsideration> considerations = new List<UtilityConsideration>();

        [NonSerialized] private float m_lastScore = -1f;

        public float LastScore => m_lastScore;

        //Named after its option: its own title, else the child's name
        public string OptionName => !string.IsNullOrEmpty(title) ? title : Child != null ? Child.DisplayName : DisplayName;

        public override string Summary {
            get {
                if (runner != null && m_lastScore >= 0f) return $"Score {m_lastScore:0.00}";
                int n = considerations != null ? considerations.Count : 0;
                return n == 0 ? $"Score {weight:0.##}" : $"{weight:0.##} × {n} consideration{(n == 1 ? "" : "s")}";
            }
        }

        public float Score() {
            float combined = 1f;
            int n = considerations != null ? considerations.Count : 0;
            if (n > 0) {
                float sum = 0f, lowest = float.MaxValue, highest = float.MinValue, product = 1f;
                foreach (UtilityConsideration c in considerations) {
                    float s = c != null ? c.Evaluate(Agent, Blackboard) : 0f;
                    sum += s;
                    product *= s;
                    lowest = Mathf.Min(lowest, s);
                    highest = Mathf.Max(highest, s);
                }
                switch (combine) {
                    case UtilityCombine.Average: combined = sum / n; break;
                    case UtilityCombine.Lowest: combined = lowest; break;
                    case UtilityCombine.Highest: combined = highest; break;
                    default: combined = product; break;
                }
            }
            m_lastScore = Mathf.Max(0f, weight * combined);
            return m_lastScore;
        }

        protected override NodeState OnUpdate() => Child != null ? Child.Tick() : NodeState.Failure;

        public override string LiveDetails {
            get {
                if (m_lastScore < 0f) return null;
                var sb = new StringBuilder($"Score {m_lastScore:0.00} = {weight:0.##}");
                if (considerations != null && considerations.Count > 0) sb.Append($" × {combine}");
                foreach (UtilityConsideration c in considerations ?? new List<UtilityConsideration>()) {
                    if (c == null) continue;
                    sb.Append($"\n  {c.Name}: {Format(c.lastInput)} → {c.lastScore:0.00}");
                }
                return sb.ToString();
            }
        }

        private static string Format(float v) => v >= float.MaxValue * 0.5f ? "none" : v.ToString("0.##");
    }


    [Serializable]
    [BTNodeInfo("Utility/Utility Selector", "Scores every child and runs the one with the highest score (utility). Give each child a score with a Utility Score node. " +
                                               "While it runs, it re-scores and switches when another option beats it by more than Commitment. " +
                                               "If the chosen child fails, the next best is tried; it fails when nothing scores at least Minimum Score.")]
    public class UtilitySelector : CompositeNode {
        public enum Pick {
            Highest,        //always the best score
            WeightedRandom  //at random, higher scores more often (re-rolled only when it picks afresh)
        }

        [Tooltip("Highest: always the best score. Weighted Random: picked at random, higher scores more often.")]
        public Pick pick = Pick.Highest;
        [Tooltip("Seconds between re-scoring while a child runs. 0: every tick.")]
        [Min(0f)] public float rescoreInterval = 0.25f;
        [Tooltip("Added to the running child's score when re-scoring, so it doesn't flip back and forth between two close options")]
        [Min(0f)] public float commitment = 0.1f;
        [Tooltip("Children scoring below this are never picked. If no child reaches it, this node fails.")]
        public float minimumScore = 0.01f;

        [NonSerialized] private float[] m_scores;
        [NonSerialized] private bool[] m_failed;
        [NonSerialized] private int m_current = -1;
        [NonSerialized] private float m_nextScoreTime;

        //Running child (-1: none) and the scores from the last time it scored
        public int CurrentIndex => m_current;
        public float ScoreOf(int child) => m_scores != null && child >= 0 && child < m_scores.Length ? m_scores[child] : 0f;

        public override string Summary {
            get {
                if (runner != null && m_current >= 0 && m_current < children.Count) return $"{OptionName(children[m_current])} {m_scores[m_current]:0.00}";
                return pick == Pick.Highest ? "Highest score" : "Weighted random";
            }
        }

        protected override void OnStart() {
            if (m_scores == null || m_scores.Length != children.Count) {
                m_scores = new float[children.Count];
                m_failed = new bool[children.Count];
            }
            for (int i = 0; i < m_failed.Length; i++) m_failed[i] = false;
            m_current = -1;
            m_nextScoreTime = 0f;
        }

        protected override void OnStop() {
            m_current = -1;
        }

        protected override NodeState OnUpdate() {
            if (children.Count == 0) return NodeState.Failure;

            if (m_current < 0 || Time.time >= m_nextScoreTime) {
                ScoreAll();
                m_nextScoreTime = Time.time + rescoreInterval;
                int best = Choose();
                if (best != m_current) SwitchTo(best);
            }

            //A child that fails is skipped until this node finishes; the next best takes its place straight away
            while (m_current >= 0) {
                NodeState s = children[m_current].Tick();
                if (s != NodeState.Failure) return s;
                m_failed[m_current] = true;
                m_current = -1;
                SwitchTo(Choose());
            }
            return NodeState.Failure;
        }

        private void ScoreAll() {
            for (int i = 0; i < children.Count; i++) {
                float s = children[i] is IUtilityScorer scorer ? scorer.Score() : 0f;
                m_scores[i] = float.IsNaN(s) ? 0f : s;
            }
        }

        private bool Eligible(int i) => !m_failed[i] && m_scores[i] >= minimumScore;

        private int Choose() {
            //Weighted random keeps what it's doing while it still qualifies; it only rolls when picking afresh
            if (pick == Pick.WeightedRandom) {
                if (m_current >= 0 && Eligible(m_current)) return m_current;
                float total = 0f;
                for (int i = 0; i < children.Count; i++) {
                    if (Eligible(i)) total += m_scores[i];
                }
                if (total <= 0f) return -1;
                float roll = UnityEngine.Random.value * total;
                for (int i = 0; i < children.Count; i++) {
                    if (!Eligible(i)) continue;
                    roll -= m_scores[i];
                    if (roll <= 0f) return i;
                }
                for (int i = children.Count - 1; i >= 0; i--) {
                    if (Eligible(i)) return i;
                }
                return -1;
            }

            //Highest: ties go to the left-most child, and the running one gets the commitment bonus
            int best = -1;
            float bestScore = float.MinValue;
            for (int i = 0; i < children.Count; i++) {
                if (!Eligible(i)) continue;
                float s = m_scores[i] + (i == m_current ? commitment : 0f);
                if (s > bestScore) {
                    bestScore = s;
                    best = i;
                }
            }
            return best;
        }

        private void SwitchTo(int next) {
            if (next == m_current) return;
            if (m_current >= 0 && children[m_current].IsStarted) children[m_current].Abort();
            m_current = next;
            if (next >= 0) runner.Trace?.AddEvent(AIEventType.Custom, $"Utility: {OptionName(children[next])} ({m_scores[next]:0.00})", children[next].index);
        }

        private static string OptionName(BTNode child) => child is UtilityScore us ? us.OptionName : child.DisplayName;

        public override string LiveDetails {
            get {
                if (m_scores == null) return null;
                var sb = new StringBuilder();
                for (int i = 0; i < children.Count && i < m_scores.Length; i++) {
                    if (sb.Length > 0) sb.Append('\n');
                    sb.Append(i == m_current ? "► " : "   ");
                    sb.Append($"{OptionName(children[i])}: {m_scores[i]:0.00}");
                    if (m_failed[i]) sb.Append("  (failed)");
                    else if (m_scores[i] < minimumScore) sb.Append("  (below minimum)");
                    if (!(children[i] is IUtilityScorer)) sb.Append("  (no Utility Score)");
                }
                return sb.ToString();
            }
        }
    }
}
