using System.Collections.Generic;
using AIToolkit.Common;
using AIToolkit.Common.Editor;
using UnityEditor;
using UnityEngine;

namespace AIToolkit.Editor {

    //Draws agent debug info in the Scene view and/or Game view during Play Mode (DebugDrawViews):
    //vision cones, move targets, "what am I doing" labels, the recorded trail,
    //and a ghost of the agent at the moment being scrubbed in the AI Debugger.
    //Generic drawing (trails, ghosts, paths, labels) comes from AIToolkit.Common.Editor.SceneDraw.
    [InitializeOnLoad]
    public static class AISceneOverlay {
        private const string PrefPrefix = "AIToolkit.";

        private static readonly Color WalkPathColor = new Color(0.4f, 0.8f, 1f);
        private static readonly Color RunPathColor = new Color(1f, 0.5f, 0.2f);
        private static readonly Color RangeColor = new Color(0.3f, 0.95f, 0.6f);
        private static readonly List<float> s_drawnRanges = new List<float>();
        private static readonly Vector3[] s_corners = new Vector3[64];

        private static readonly EditorPrefToggle s_labels = new EditorPrefToggle(PrefPrefix + "Labels");
        private static readonly EditorPrefToggle s_vision = new EditorPrefToggle(PrefPrefix + "Vision");
        private static readonly EditorPrefToggle s_paths = new EditorPrefToggle(PrefPrefix + "Paths");
        private static readonly EditorPrefToggle s_trail = new EditorPrefToggle(PrefPrefix + "Trail");
        private static readonly EditorPrefToggle s_ranges = new EditorPrefToggle(PrefPrefix + "Ranges");
        private static readonly EditorPrefToggle s_scores = new EditorPrefToggle(PrefPrefix + "Scores");
        private static readonly System.Text.StringBuilder s_text = new System.Text.StringBuilder();
        private static readonly Dictionary<UtilitySelector, int> s_lastChosen = new Dictionary<UtilitySelector, int>();

        static AISceneOverlay() {
            DebugDrawViews.Register(Draw);
        }

        public static bool ShowLabels { get => s_labels.Value; set => s_labels.Value = value; }
        public static bool ShowVision { get => s_vision.Value; set => s_vision.Value = value; }
        public static bool ShowPaths { get => s_paths.Value; set => s_paths.Value = value; }
        public static bool ShowTrail { get => s_trail.Value; set => s_trail.Value = value; }
        public static bool ShowRanges { get => s_ranges.Value; set => s_ranges.Value = value; }
        public static bool ShowScores { get => s_scores.Value; set => s_scores.Value = value; }

        private static void Draw() {
            if (!Application.isPlaying) return;

            AIAgent selected = AIDebugContext.SelectedAgent;
            AITraceFrame scrub = AIDebugContext.CurrentFrame;

            foreach (AIAgent agent in AIAgent.All) {
                if (agent == null) continue;
                bool isSelected = agent == selected;
                bool dim = scrub != null && isSelected;

                if (ShowVision && !dim) DrawVision(agent, agent.transform.position, agent.transform.forward, agent.TargetVisible, isSelected ? 1f : 0.5f);

                if (ShowRanges && !dim) DrawRanges(agent, agent.transform.position, agent.transform.right, agent.DistanceToTarget, isSelected ? 1f : 0.5f, isSelected);

                if (ShowPaths && !dim && agent.HasDestination) DrawPath(agent);

                if ((ShowLabels || ShowScores) && !dim) {
                    string label = AgentLabel(agent);
                    if (label.Length > 0) SceneDraw.Label(agent.transform.position, label, isSelected);
                }
            }

            if (selected != null && selected.Trace != null) {
                if (ShowTrail) DrawTrail(selected);
                if (scrub != null) DrawGhost(selected, scrub);
            }
        }

        //The view cone on the floor, by the Through Walls setting:
        //  Hidden: cut short wherever something on the agent's Obstacle Mask blocks its sight (cast from eye
        //          height, like its own line-of-sight check)
        //  Shown:  the whole cone
        //It lies on the floor, so walls in front always hide it (it's never painted onto a wall).
        private static void DrawVision(AIAgent agent, Vector3 pos, Vector3 forward, bool seesTarget, float alpha) {
            bool cut = GameViewDebugDraw.Occlusion == DebugDrawOcclusion.Hidden;

            Vector3 origin = pos + Vector3.up * 0.05f;
            Vector3 eye = pos + Vector3.up * agent.eyeHeight;
            Color fill = seesTarget ? new Color(1f, 0.2f, 0.2f, 0.18f * alpha) : new Color(1f, 0.85f, 0.2f, 0.1f * alpha);
            Color edge = new Color(fill.r, fill.g, fill.b, 0.6f * alpha);

            bool wasDepthTested = DebugDraw.depthTested;
            DebugDraw.depthTested = true;

            float angle = Mathf.Clamp(agent.viewAngle, 1f, 360f);
            int rays = Mathf.Clamp(Mathf.CeilToInt(angle / 3f), 4, 120);
            bool full = angle >= 359.9f;
            Vector3 prev = Vector3.zero;
            for (int i = 0; i <= rays; i++) {
                Vector3 dir = Quaternion.AngleAxis(-angle * 0.5f + angle * i / rays, Vector3.up) * forward;
                dir.y = 0f;
                dir.Normalize();
                Vector3 point = origin + dir * (cut ? SightDistance(agent, eye, dir) : agent.viewDistance);

                if (i > 0) {
                    DebugDraw.color = fill;
                    DebugDraw.Triangle(origin, prev, point);
                    DebugDraw.color = edge;
                    DebugDraw.Line(prev, point);

                }
                else if (!full) {
                    DebugDraw.color = edge;
                    DebugDraw.Line(origin, point);
                }
                prev = point;
            }
            if (!full) {
                DebugDraw.color = edge;
                DebugDraw.Line(origin, prev);
            }
            DebugDraw.color = edge;
            DebugDraw.WireDisc(origin, Vector3.up, agent.proximityRadius);
            DebugDraw.depthTested = wasDepthTested;

            if (seesTarget && agent.Target != null) {
                DebugDraw.color = AIStyles.Failure;
                DebugDraw.Line(pos + Vector3.up * agent.eyeHeight, agent.Target.position + Vector3.up * agent.eyeHeight, 2f);
            }
        }

        private static readonly RaycastHit[] s_hits = new RaycastHit[32];

        //How far the agent can see along a direction: to the first obstacle, ignoring itself and its target
        private static float SightDistance(AIAgent agent, Vector3 eye, Vector3 dir) {
            float best = agent.viewDistance;
            int count = Physics.RaycastNonAlloc(eye, dir, s_hits, agent.viewDistance, agent.obstacleMask, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++) {
                Transform t = s_hits[i].transform;
                if (t.IsChildOf(agent.transform) || (agent.Target != null && t.IsChildOf(agent.Target))) continue;
                if (s_hits[i].distance < best) best = s_hits[i].distance;
            }
            return best;
        }

        //The actual NavMesh route when there is one, otherwise a straight line to the destination
        private static void DrawPath(AIAgent agent) {
            Color color = agent.IsRunning ? RunPathColor : WalkPathColor;
            int count = agent.GetPathCorners(s_corners);
            if (count >= 2) SceneDraw.Path(s_corners, count, color);
            else SceneDraw.PathTo(agent.transform.position, agent.Destination, color);
        }

        //A ring for every distance the agent's tree checks (IRangeNode, e.g. Is Target In Range).
        //A ring lights up while the target is inside it.
        private static void DrawRanges(AIAgent agent, Vector3 pos, Vector3 right, float targetDistance, float alpha, bool labels) {
            BehaviorTreeRunner runner = agent.Runner;
            if (runner == null) return;

            s_drawnRanges.Clear();
            Vector3 centre = pos + Vector3.up * 0.05f;
            foreach (BTNode node in runner.Nodes) {
                if (!(node is IRangeNode rangeNode)) continue;
                float range = rangeNode.Range;
                if (range <= 0f || s_drawnRanges.Contains(range)) continue;
                s_drawnRanges.Add(range);

                bool inside = targetDistance <= range;
                Color c = inside ? AIStyles.Failure : RangeColor;
                if (inside) {
                    DebugDraw.color = new Color(c.r, c.g, c.b, 0.07f * alpha);
                    DebugDraw.SolidDisc(centre, Vector3.up, range);
                }
                DebugDraw.color = new Color(c.r, c.g, c.b, (inside ? 0.95f : 0.6f) * alpha);
                DebugDraw.WireDisc(centre, Vector3.up, range, inside ? 2.5f : 1.5f);

                if (labels) DebugDraw.Label(centre + right * range, $"{node.DisplayName} · {range:0.#} m", true, small: true);
            }
        }

        //What's shown above an agent: its branch and action (Labels), then its utility scores (Scores)
        private static string AgentLabel(AIAgent agent) {
            s_text.Clear();
            if (ShowLabels) s_text.Append(LiveLabel(agent));
            if (ShowScores) AppendScores(agent, s_text);
            return s_text.ToString();
        }

        //Every Utility Selector in the agent's tree with each option's last score. The running option is marked and
        //coloured; options scoring 0 (ruled out) are greyed. A selector that isn't running right now is shown dimmed.
        private static void AppendScores(AIAgent agent, System.Text.StringBuilder text) {
            BehaviorTreeRunner r = agent.Runner;
            if (r == null) return;

            foreach (BTNode node in r.Nodes) {
                if (!(node is UtilitySelector selector) || selector.children.Count == 0) continue;

                //A selector whose option just finished (e.g. one shot) ends that tick and starts again the next, which
                //forgets the running option: keep marking the last one so the label doesn't flicker
                bool active = selector.state != NodeState.Inactive && selector.lastTick >= r.TickCount - 1;
                int current = selector.CurrentIndex;
                if (selector.state == NodeState.Running && current >= 0) s_lastChosen[selector] = current;
                else if (active) s_lastChosen.TryGetValue(selector, out current);
                if (s_lastChosen.Count > 256) s_lastChosen.Clear();   //clones from past Play sessions

                if (text.Length > 0) text.Append('\n');
                if (!active) text.Append("<color=#888888>");
                text.Append("<b>").Append(selector.DisplayName).Append("</b>");

                for (int i = 0; i < selector.children.Count; i++) {
                    BTNode child = selector.children[i];
                    string option = child is UtilityScore score ? score.OptionName : child.DisplayName;
                    float value = selector.ScoreOf(i);
                    bool chosen = active && current == i;

                    text.Append('\n');
                    if (chosen) text.Append("<color=#7CFC00><b>▶ ").Append(option).Append("  ").Append(value.ToString("0.00")).Append("</b></color>");
                    else if (active && value <= 0f) text.Append("<color=#888888>   ").Append(option).Append("  0.00</color>");
                    else text.Append("   ").Append(option).Append("  ").Append(value.ToString("0.00"));
                }
                if (!active) text.Append("</color>");
            }
        }

        private static string LiveLabel(AIAgent agent) {
            BehaviorTreeRunner r = agent.Runner;
            if (r == null) return $"<b>{agent.name}</b>\nno tree";
            string branch = r.ActiveBranch != null ? r.ActiveBranch.DisplayName : "-";
            string action = r.ActiveAction != null ? r.ActiveAction.DisplayName : "-";
            string colour = ColorUtility.ToHtmlStringRGB(AIStyles.BranchColor(AIDebugContext.BranchSlot(r, r.ActiveBranch != null ? r.ActiveBranch.index : -1)));
            return $"<b>{agent.name}</b>\n<color=#{colour}>{branch}</color> › {action}";
        }

        private static void DrawTrail(AIAgent agent) {
            List<AITraceFrame> frames = agent.Trace.Frames;
            if (frames.Count < 2) return;

            //Trail colour follows what the agent was doing at the time
            int end = AIDebugContext.IsScrubbing ? AIDebugContext.ScrubFrame : frames.Count - 1;
            SceneDraw.Trail(frames.Count, i => frames[i].position,
                i => AIStyles.BranchColor(AIDebugContext.BranchSlot(agent.Runner, frames[i].activeBranch)), end);
        }

        private static void DrawGhost(AIAgent agent, AITraceFrame frame) {
            DrawVision(agent, frame.position, frame.rotation * Vector3.forward, frame.targetVisible, 1f);
            if (ShowRanges) DrawRanges(agent, frame.position, frame.rotation * Vector3.right, float.PositiveInfinity, 0.8f, false);
            SceneDraw.GhostOutline(frame.position, frame.rotation, Color.white);
            if (frame.hasDestination) SceneDraw.PathTo(frame.position, frame.destination, WalkPathColor);

            BehaviorTreeRunner r = agent.Runner;
            string action = r != null && frame.activeAction >= 0 && frame.activeAction < r.Nodes.Count ? r.Nodes[frame.activeAction].DisplayName : "-";
            string branch = r != null && frame.activeBranch >= 0 && frame.activeBranch < r.Nodes.Count ? r.Nodes[frame.activeBranch].DisplayName : "-";
            SceneDraw.Label(frame.position, $"<b>REPLAY t={frame.time:0.00}s</b>\n{branch} › {action}", true);
        }
    }
}
