using System.Collections.Generic;
using System.Linq;
using AIToolkit.Common.Editor;
using UnityEditor;
using UnityEngine;

namespace AIToolkit.Editor {

    //Live + time-travel debugger for every AIAgent in the scene.
    public class AIDebuggerWindow : EditorWindow {
        // --------VARIABLES AND DECLARATIONS---------

        private const float AgentListWidth = 240f;
        private const float TimelineHeight = 96f;

        private enum Tab { State, Events }

        [SerializeField] private Tab m_tab;
        [SerializeField] private string m_search = "";
        [SerializeField] private bool m_showActions = true;
        [SerializeField] private bool m_showConditions = true;
        [SerializeField] private bool m_showBlackboard = true;
        [SerializeField] private bool m_showBranches = true;

        private Vector2 m_listScroll, m_stateScroll, m_eventScroll;
        private PlayModeRepaintTimer m_repaintTimer;
        private readonly TimelineView m_timeline = new TimelineView();

        private static GUIStyle s_nameStyle, s_subStyle, s_chipStyle, s_bigStyle, s_eventStyle;


        // --------OPENING-------

        [MenuItem("Tools/AI Toolkit/AI Debugger", priority = 1)]
        public static AIDebuggerWindow Open() {
            var window = GetWindow<AIDebuggerWindow>();
            window.titleContent = new GUIContent("AI Debugger");
            window.minSize = new Vector2(640f, 360f);
            window.Show();
            return window;
        }

        private void OnEnable() {
            titleContent = new GUIContent("AI Debugger");
            EditorApplication.update += OnEditorUpdate;
            AIDebugContext.Changed += Repaint;
        }

        private void OnDisable() {
            EditorApplication.update -= OnEditorUpdate;
            AIDebugContext.Changed -= Repaint;
        }

        private void OnEditorUpdate() {
            //Unpausing the game drops you back into live view
            if (AIDebugContext.IsScrubbing && Application.isPlaying && !EditorApplication.isPaused) AIDebugContext.StopScrubbing();

            if (m_repaintTimer.Tick(0.1)) Repaint();
        }


        // --------GUI-------

        private void OnGUI() {
            InitStyles();
            DrawToolbar();

            if (!Application.isPlaying) {
                DrawEditModeView();
                return;
            }

            List<AIAgent> agents = AIAgent.All.Where(a => a != null).OrderBy(a => a.name).ToList();
            AIAgent agent = AIDebugContext.SelectedAgent;
            if ((agent == null || !agents.Contains(agent)) && agents.Count > 0) {
                agent = agents[0];
                AIDebugContext.SelectedAgent = agent;
            }

            float top = EditorStyles.toolbar.fixedHeight;
            Rect listRect = new Rect(0f, top, AgentListWidth, position.height - top - TimelineHeight);
            Rect detailRect = new Rect(AgentListWidth, top, position.width - AgentListWidth, position.height - top - TimelineHeight);
            Rect timelineRect = new Rect(0f, position.height - TimelineHeight, position.width, TimelineHeight);

            DrawAgentList(listRect, agents, agent);

            if (agent == null) {
                GUI.Label(detailRect, "No AI agents in the scene.", EditorStyles.centeredGreyMiniLabel);
                return;
            }

            DrawDetails(detailRect, agent);
            DrawTimeline(timelineRect, agent);
        }

        private void DrawToolbar() {
            GUILayout.BeginHorizontal(EditorStyles.toolbar);

            using (new EditorGUI.DisabledScope(!Application.isPlaying)) {
                bool paused = GUILayout.Toggle(EditorApplication.isPaused, "Pause", EditorStyles.toolbarButton, GUILayout.Width(50f));
                if (paused != EditorApplication.isPaused) EditorApplication.isPaused = paused;
                if (GUILayout.Button("Step", EditorStyles.toolbarButton, GUILayout.Width(40f))) EditorApplication.Step();
            }

            GUILayout.FlexibleSpace();

            AIAgent agent = AIDebugContext.SelectedAgent;
            BehaviorTreeAsset tree = agent != null ? agent.behaviorTree : null;
            using (new EditorGUI.DisabledScope(tree == null)) {
                if (GUILayout.Button("Open in Behavior Editor", EditorStyles.toolbarButton)) BehaviorEditorWindow.Open(tree);
            }

            GUILayout.EndHorizontal();
        }

        private void DrawEditModeView() {
            GUILayout.Space(10f);
            EditorGUILayout.HelpBox("Enter Play Mode to watch agents think.\n\n" +
                "• Live: current behaviour, active node path, perception and editable blackboard\n" +
                "• Events: a searchable log of every decision the agent made\n" +
                "• Timeline: pause and scrub back through the last minute to see why it did something", MessageType.Info);

            using (new GUILayout.HorizontalScope()) {
                using (new GUILayout.VerticalScope(GUILayout.Width(AgentListWidth - 16f))) DrawDebugDrawing();
                GUILayout.FlexibleSpace();
            }

            AIAgent[] inScene = FindObjectsByType<AIAgent>();
            GUILayout.Space(6f);
            EditorGUILayout.LabelField($"Agents in scene: {inScene.Length}", EditorStyles.boldLabel);

            m_listScroll = GUILayout.BeginScrollView(m_listScroll);
            foreach (AIAgent a in inScene.OrderBy(a => a.name)) {
                using (new GUILayout.HorizontalScope(EditorStyles.helpBox)) {
                    if (GUILayout.Button(a.name, EditorStyles.label, GUILayout.Width(180f))) Selection.activeGameObject = a.gameObject;
                    GUILayout.Label(a.behaviorTree != null ? a.behaviorTree.name : "(no tree)", EditorStyles.miniLabel);
                    GUILayout.FlexibleSpace();
                    using (new EditorGUI.DisabledScope(a.behaviorTree == null)) {
                        if (GUILayout.Button("Edit Tree", EditorStyles.miniButton, GUILayout.Width(70f))) BehaviorEditorWindow.Open(a.behaviorTree);
                    }
                }
            }
            GUILayout.EndScrollView();
        }


        // --------AGENT LIST-------

        private void DrawAgentList(Rect rect, List<AIAgent> agents, AIAgent selected) {
            EditorGUI.DrawRect(rect, new Color(0.17f, 0.17f, 0.17f));
            EditorGUI.DrawRect(new Rect(rect.xMax - 1f, rect.y, 1f, rect.height), new Color(0f, 0f, 0f, 0.5f));

            GUILayout.BeginArea(rect);
            GUILayout.Label($"  Agents ({agents.Count})", EditorStyles.boldLabel);
            m_listScroll = GUILayout.BeginScrollView(m_listScroll);

            foreach (AIAgent a in agents) {
                Rect row = GUILayoutUtility.GetRect(rect.width - 16f, 40f);
                if (a == selected) EditorGUI.DrawRect(row, new Color(0.24f, 0.37f, 0.58f, 0.6f));
                else if (row.Contains(Event.current.mousePosition)) EditorGUI.DrawRect(row, new Color(1f, 1f, 1f, 0.04f));

                BehaviorTreeRunner r = a.Runner;
                int slot = r != null && r.ActiveBranch != null ? AIDebugContext.BranchSlot(r, r.ActiveBranch.index) : -1;
                EditorGUI.DrawRect(new Rect(row.x + 6f, row.y + 8f, 4f, 24f), AIStyles.BranchColor(slot));

                GUI.Label(new Rect(row.x + 16f, row.y + 3f, row.width - 60f, 18f), a.name, s_nameStyle);
                string branch = r != null && r.ActiveBranch != null ? r.ActiveBranch.DisplayName : "-";
                string action = r != null && r.ActiveAction != null ? r.ActiveAction.DisplayName : "-";
                GUI.Label(new Rect(row.x + 16f, row.y + 20f, row.width - 20f, 16f), $"{branch}  ›  {action}", s_subStyle);

                if (a.TargetVisible) {
                    Color prev = GUI.color;
                    GUI.color = AIStyles.Failure;
                    GUI.Label(new Rect(row.xMax - 46f, row.y + 3f, 44f, 16f), "SEES", EditorStyles.miniBoldLabel);
                    GUI.color = prev;
                }

                if (Event.current.type == EventType.MouseDown && row.Contains(Event.current.mousePosition)) {
                    AIDebugContext.SelectedAgent = a;
                    Selection.activeGameObject = a.gameObject;
                    if (Event.current.clickCount == 2 && SceneView.lastActiveSceneView != null) SceneView.lastActiveSceneView.FrameSelected();
                    Event.current.Use();
                }
            }

            GUILayout.EndScrollView();
            using (new GUILayout.VerticalScope()) {
                GUILayout.Space(-4f);
                using (new GUILayout.HorizontalScope()) {
                    GUILayout.Space(6f);
                    using (new GUILayout.VerticalScope()) DrawDebugDrawing();
                    GUILayout.Space(6f);
                }
            }
            GUILayout.EndArea();
        }

        //Where the debug overlay draws, and what it shows
        private static void DrawDebugDrawing() {
            ToolGUI.Section("Debug Drawing");
            DebugDrawViews.ViewControls();
            GUILayout.Label("Show", EditorStyles.miniLabel);
            using (new GUILayout.HorizontalScope()) {
                AISceneOverlay.ShowLabels = DebugDrawViews.ToggleButton(AISceneOverlay.ShowLabels, new GUIContent("Labels", "What each agent is doing"));
                AISceneOverlay.ShowVision = DebugDrawViews.ToggleButton(AISceneOverlay.ShowVision, new GUIContent("Vision", "View cone and proximity ring"));
                AISceneOverlay.ShowRanges = DebugDrawViews.ToggleButton(AISceneOverlay.ShowRanges, new GUIContent("Ranges", "Rings for the distances the tree checks (Is Target In Range). Red while the target is inside."));
            }
            using (new GUILayout.HorizontalScope()) {
                AISceneOverlay.ShowPaths = DebugDrawViews.ToggleButton(AISceneOverlay.ShowPaths, new GUIContent("Paths", "Where each agent is heading"));
                AISceneOverlay.ShowTrail = DebugDrawViews.ToggleButton(AISceneOverlay.ShowTrail, new GUIContent("Trail", "Where the selected agent has been, coloured by what it was doing"));
                AISceneOverlay.ShowScores = DebugDrawViews.ToggleButton(AISceneOverlay.ShowScores, new GUIContent("Scores", "Every Utility Selector option's live score above the agent, the running one marked"));
            }
            GUILayout.Space(6f);
        }


        // --------DETAILS-------

        private void DrawDetails(Rect rect, AIAgent agent) {
            GUILayout.BeginArea(new Rect(rect.x + 8f, rect.y + 4f, rect.width - 14f, rect.height - 6f));

            using (new GUILayout.HorizontalScope()) {
                GUILayout.Label(agent.name, s_bigStyle);
                GUILayout.FlexibleSpace();
                m_tab = (Tab)GUILayout.Toolbar((int)m_tab, new[] { "State", $"Events ({agent.Trace.Events.Count})" }, GUILayout.Width(200f));
            }

            AITraceFrame frame = agent == AIDebugContext.SelectedAgent ? AIDebugContext.CurrentFrame : null;
            if (frame != null) {
                float ago = Time.time - frame.time;
                Rect bar = GUILayoutUtility.GetRect(10f, 22f);
                EditorGUI.DrawRect(bar, new Color(0.55f, 0.42f, 0.08f));
                GUI.Label(new Rect(bar.x + 6f, bar.y + 3f, bar.width - 120f, 18f), $"REPLAY: viewing t = {frame.time:0.00}s ({ago:0.0}s ago). Unpause or press Live to return.", EditorStyles.whiteMiniLabel);
                if (GUI.Button(new Rect(bar.xMax - 64f, bar.y + 2f, 60f, 18f), "Live", EditorStyles.miniButton)) AIDebugContext.StopScrubbing();
            }

            if (m_tab == Tab.State) DrawStateTab(agent, frame);
            else DrawEventsTab(agent);

            GUILayout.EndArea();
        }

        private void DrawStateTab(AIAgent agent, AITraceFrame frame) {
            BehaviorTreeRunner runner = agent.Runner;
            m_stateScroll = GUILayout.BeginScrollView(m_stateScroll);

            if (runner == null) {
                EditorGUILayout.HelpBox("This agent has no Behavior Tree assigned.", MessageType.Warning);
                GUILayout.EndScrollView();
                return;
            }

            // Active path
            Section("Decision path");
            BTNode action = frame != null
                ? (frame.activeAction >= 0 && frame.activeAction < runner.Nodes.Count ? runner.Nodes[frame.activeAction] : null)
                : runner.ActiveAction;
            DrawBreadcrumbs(runner, action);

            if (frame == null && action != null && action.IsStarted)
                EditorGUILayout.LabelField("Time in action", $"{Time.time - action.startTime:0.0}s");

            // Perception
            Section("Perception");
            bool visible = frame != null ? frame.targetVisible : agent.TargetVisible;
            EditorGUILayout.LabelField("Target", agent.Target != null ? agent.Target.name : "none");
            Color prev = GUI.color;
            GUI.color = visible ? AIStyles.Failure : AIStyles.Idle;
            EditorGUILayout.LabelField("Can see target", visible ? "YES" : "no", EditorStyles.boldLabel);
            GUI.color = prev;
            if (frame == null) {
                EditorGUILayout.LabelField("Distance", float.IsInfinity(agent.DistanceToTarget) ? "-" : $"{agent.DistanceToTarget:0.0} m");
                EditorGUILayout.LabelField("Vision", $"{agent.viewAngle:0}° / {agent.viewDistance:0.#} m");
            }

            // Movement
            Section("Movement");
            bool hasDest = frame != null ? frame.hasDestination : agent.HasDestination;
            Vector3 dest = frame != null ? frame.destination : agent.Destination;
            if (frame == null) EditorGUILayout.LabelField("Speed", $"{agent.CurrentSpeed:0.0} m/s {(agent.IsRunning ? "(running)" : "")}");
            EditorGUILayout.LabelField("Destination", hasDest ? Blackboard.Format(dest) : "none");
            if (frame == null && agent.waypoints != null && agent.waypoints.Length > 0)
                EditorGUILayout.LabelField("Patrol waypoint", $"{agent.WaypointIndex + 1} / {agent.waypoints.Length}");

            // Blackboard
            Section(frame != null ? "Blackboard (snapshot)" : "Blackboard (editable)");
            if (frame != null) {
                foreach (string line in frame.blackboard) EditorGUILayout.LabelField(line, EditorStyles.miniLabel);
            }
            else {
                DrawEditableBlackboard(agent.Blackboard);
            }

            GUILayout.EndScrollView();
        }

        private void DrawBreadcrumbs(BehaviorTreeRunner runner, BTNode leaf) {
            if (leaf == null) {
                GUILayout.Label("(nothing running)", EditorStyles.miniLabel);
                return;
            }

            var path = new List<BTNode>();
            for (BTNode n = leaf; n != null; n = n.parent) path.Insert(0, n);

            using (new GUILayout.HorizontalScope()) {
                for (int i = 0; i < path.Count; i++) {
                    BTNode n = path[i];
                    GUIContent c = new GUIContent(n.DisplayName, n.Kind.ToString());
                    Rect r = GUILayoutUtility.GetRect(c, s_chipStyle);
                    EditorGUI.DrawRect(r, AIStyles.KindColor(n.Kind) * 0.8f);
                    if (GUI.Button(r, c, s_chipStyle)) {
                        BehaviorEditorWindow.Open(runner.Source).SelectNode(n.guid);
                    }
                    if (i < path.Count - 1) GUILayout.Label("›", GUILayout.Width(10f));
                }
                GUILayout.FlexibleSpace();
            }
            GUILayout.Label("Click a step to jump to it in the Behavior Editor", EditorStyles.miniLabel);
        }

        private static void DrawEditableBlackboard(Blackboard bb) {
            if (bb.Count == 0) {
                GUILayout.Label("(empty)", EditorStyles.miniLabel);
                return;
            }

            EditorGUIUtility.labelWidth = 140f;
            foreach (string key in bb.Keys.OrderBy(k => k).ToList()) {
                object value = bb.GetRaw(key);
                using (new GUILayout.HorizontalScope()) {
                    switch (value) {
                        case bool b: {
                            bool nb = EditorGUILayout.Toggle(key, b);
                            if (nb != b) bb.Set(key, nb);
                            break;
                        }
                        case float f: {
                            float nf = EditorGUILayout.FloatField(key, f);
                            if (!Mathf.Approximately(nf, f)) bb.Set(key, nf);
                            break;
                        }
                        case int i: {
                            int ni = EditorGUILayout.IntField(key, i);
                            if (ni != i) bb.Set(key, ni);
                            break;
                        }
                        case string s: {
                            string ns = EditorGUILayout.TextField(key, s);
                            if (ns != s) bb.Set(key, ns);
                            break;
                        }
                        case Vector3 v: {
                            Vector3 nv = EditorGUILayout.Vector3Field(key, v);
                            if (nv != v) bb.Set(key, nv);
                            break;
                        }
                        case Object o: {
                            using (new EditorGUI.DisabledScope(true)) EditorGUILayout.ObjectField(key, o, typeof(Object), true);
                            break;
                        }
                        default:
                            EditorGUILayout.LabelField(key, Blackboard.Format(value));
                            break;
                    }
                    if (GUILayout.Button("x", EditorStyles.miniButton, GUILayout.Width(20f))) bb.Remove(key);
                }
            }
            EditorGUIUtility.labelWidth = 0f;
            GUILayout.Label("Tip: change values here to test how the agent reacts.", EditorStyles.miniLabel);
        }

        private void DrawEventsTab(AIAgent agent) {
            using (new GUILayout.HorizontalScope(EditorStyles.toolbar)) {
                m_search = GUILayout.TextField(m_search, EditorStyles.toolbarSearchField, GUILayout.MinWidth(120f));
                m_showActions = GUILayout.Toggle(m_showActions, "Actions", EditorStyles.toolbarButton);
                m_showConditions = GUILayout.Toggle(m_showConditions, "Conditions", EditorStyles.toolbarButton);
                m_showBranches = GUILayout.Toggle(m_showBranches, "Behaviour", EditorStyles.toolbarButton);
                m_showBlackboard = GUILayout.Toggle(m_showBlackboard, "Blackboard", EditorStyles.toolbarButton);
                GUILayout.FlexibleSpace();
                if (GUILayout.Button("Clear", EditorStyles.toolbarButton)) agent.Trace.Events.Clear();
            }

            List<AIEvent> events = agent.Trace.Events;
            m_eventScroll = GUILayout.BeginScrollView(m_eventScroll);
            for (int i = events.Count - 1; i >= 0; i--) {
                AIEvent ev = events[i];
                if (!PassesFilter(ev)) continue;

                Rect row = GUILayoutUtility.GetRect(10f, 18f);
                if (row.Contains(Event.current.mousePosition)) EditorGUI.DrawRect(row, new Color(1f, 1f, 1f, 0.05f));
                EditorGUI.DrawRect(new Rect(row.x, row.y + 2f, 3f, row.height - 4f), AIStyles.EventColor(ev.type));
                GUI.Label(new Rect(row.x + 8f, row.y, 64f, row.height), $"{ev.time:0.00}s", EditorStyles.miniLabel);
                GUI.Label(new Rect(row.x + 70f, row.y, 76f, row.height), ev.type.ToString(), EditorStyles.miniBoldLabel);
                GUI.Label(new Rect(row.x + 150f, row.y, row.width - 150f, row.height), ev.message, s_eventStyle);

                //Click an event to rewind to that moment
                if (Event.current.type == EventType.MouseDown && row.Contains(Event.current.mousePosition)) {
                    int frame = agent.Trace.FrameIndexAtTime(ev.time);
                    if (frame >= 0) {
                        EditorApplication.isPaused = true;
                        AIDebugContext.ScrubFrame = frame;
                    }
                    if (ev.nodeIndex >= 0 && agent.Runner != null && ev.nodeIndex < agent.Runner.Nodes.Count && HasOpenInstances<BehaviorEditorWindow>())
                    {
                        //Opens the asset the node was authored in: the tree, or the subtree it came from
                        BTNode evNode = agent.Runner.Nodes[ev.nodeIndex];
                        BehaviorEditorWindow.Open(evNode.sourceAsset != null ? evNode.sourceAsset : agent.Runner.Source)
                                            .SelectNode(evNode.sourceGuid ?? evNode.guid);
                    }
                    Event.current.Use();
                }
            }
            GUILayout.EndScrollView();
            GUILayout.Label("Click an event to rewind the debugger to that moment.", EditorStyles.miniLabel);
        }

        private bool PassesFilter(AIEvent ev) {
            switch (ev.type) {
                case AIEventType.Action:
                case AIEventType.Abort:
                    if (!m_showActions) return false;
                    break;
                case AIEventType.Condition:
                    if (!m_showConditions) return false;
                    break;
                case AIEventType.Blackboard:
                    if (!m_showBlackboard) return false;
                    break;
                case AIEventType.Branch:
                    if (!m_showBranches) return false;
                    break;
            }
            return string.IsNullOrEmpty(m_search) || ev.message.IndexOf(m_search, System.StringComparison.OrdinalIgnoreCase) >= 0;
        }


        // --------TIMELINE-------

        private void DrawTimeline(Rect rect, AIAgent agent) {
            EditorGUI.DrawRect(rect, new Color(0.15f, 0.15f, 0.15f));
            EditorGUI.DrawRect(new Rect(rect.x, rect.y, rect.width, 1f), new Color(0f, 0f, 0f, 0.6f));

            List<AITraceFrame> frames = agent.Trace.Frames;
            BehaviorTreeRunner runner = agent.Runner;

            GUI.Label(new Rect(rect.x + 8f, rect.y + 4f, 300f, 16f), "Timeline - drag to rewind (pauses the game)", EditorStyles.miniBoldLabel);

            //Frame step buttons
            Rect buttons = new Rect(rect.xMax - 150f, rect.y + 3f, 142f, 18f);
            using (new EditorGUI.DisabledScope(frames.Count == 0)) {
                if (GUI.Button(new Rect(buttons.x, buttons.y, 30f, 18f), "<", EditorStyles.miniButtonLeft)) StepScrub(agent, -1);
                if (GUI.Button(new Rect(buttons.x + 30f, buttons.y, 30f, 18f), ">", EditorStyles.miniButtonMid)) StepScrub(agent, 1);
                if (GUI.Button(new Rect(buttons.x + 60f, buttons.y, 82f, 18f), AIDebugContext.IsScrubbing ? "Back to Live" : "● Live", EditorStyles.miniButtonRight)) AIDebugContext.StopScrubbing();
            }

            if (frames.Count < 2 || runner == null) {
                GUI.Label(new Rect(rect.x + 8f, rect.y + 30f, 300f, 16f), "Recording...", EditorStyles.miniLabel);
                return;
            }

            Rect strip = new Rect(rect.x + 8f, rect.y + 24f, rect.width - 16f, 22f);
            Rect sight = new Rect(strip.x, strip.yMax + 2f, strip.width, 5f);
            m_timeline.Start = frames[0].time;
            m_timeline.End = frames[frames.Count - 1].time;

            //Behaviour bands (one colour per root branch), and a strip for when the target was in view
            m_timeline.DrawTrack(strip, frames.Count, i => frames[i].time,
                i => AIStyles.BranchColor(AIDebugContext.BranchSlot(runner, frames[i].activeBranch)));
            m_timeline.DrawTrack(sight, frames.Count, i => frames[i].time,
                i => frames[i].targetVisible ? AIStyles.Failure : (Color?)null);

            //Breakpoint / behaviour change markers
            foreach (AIEvent ev in agent.Trace.Events) {
                if (ev.type != AIEventType.Branch && ev.type != AIEventType.Breakpoint) continue;
                m_timeline.DrawMarker(strip, ev.time, ev.type == AIEventType.Breakpoint ? AIStyles.Failure : new Color(0f, 0f, 0f, 0.5f));
            }

            int cursor = AIDebugContext.IsScrubbing && agent == AIDebugContext.SelectedAgent ? AIDebugContext.ScrubFrame : frames.Count - 1;
            m_timeline.DrawCursor(strip, frames[cursor].time);

            GUI.Label(new Rect(strip.x, sight.yMax + 1f, 120f, 14f), $"-{m_timeline.End - m_timeline.Start:0.0}s", EditorStyles.miniLabel);
            GUI.Label(new Rect(strip.xMax - 40f, sight.yMax + 1f, 40f, 14f), "now", EditorStyles.miniLabel);

            //Legend
            float lx = strip.x + 60f;
            float ly = sight.yMax + 14f;
            if (runner.Root != null) {
                for (int i = 0; i < runner.Root.children.Count; i++)
                    lx = TimelineView.DrawLegendItem(lx, ly, runner.Root.children[i].DisplayName, AIStyles.BranchColor(i));
            }
            TimelineView.DrawLegendItem(lx, ly, "sees target", AIStyles.Failure, TimelineView.LegendShape.Line);

            Rect hit = new Rect(strip.x, strip.y - 4f, strip.width, strip.height + 14f);
            if (m_timeline.HandleScrub(hit, strip, out float time)) ScrubTo(agent, time);
        }

        private static void ScrubTo(AIAgent agent, float t) {
            EditorApplication.isPaused = true;
            AIDebugContext.SelectedAgent = agent;
            AIDebugContext.ScrubFrame = agent.Trace.FrameIndexAtTime(t);
        }

        private static void StepScrub(AIAgent agent, int delta) {
            int count = agent.Trace.Frames.Count;
            if (count == 0) return;
            int current = AIDebugContext.IsScrubbing ? AIDebugContext.ScrubFrame : count - 1;
            EditorApplication.isPaused = true;
            AIDebugContext.ScrubFrame = Mathf.Clamp(current + delta, 0, count - 1);
        }


        // --------HELPERS-------

        private static void Section(string title) => ToolGUI.Section(title);

        private static void InitStyles() {
            if (s_nameStyle != null) return;
            s_nameStyle = new GUIStyle(EditorStyles.boldLabel);
            s_subStyle = new GUIStyle(EditorStyles.miniLabel) { clipping = TextClipping.Clip };
            s_bigStyle = new GUIStyle(EditorStyles.boldLabel) { fontSize = 15 };
            s_chipStyle = new GUIStyle(EditorStyles.miniBoldLabel) {
                normal = { textColor = Color.white },
                hover = { textColor = new Color(1f, 1f, 0.7f) },
                padding = new RectOffset(6, 6, 2, 2),
                margin = new RectOffset(2, 2, 4, 4)
            };
            s_eventStyle = new GUIStyle(EditorStyles.label) { fontSize = 11, clipping = TextClipping.Clip };
        }
    }
}
