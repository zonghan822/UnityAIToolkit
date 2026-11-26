using System.Collections.Generic;
using AIToolkit.Common.Editor;
using UnityEditor;
using UnityEngine;

namespace AIToolkit.Editor {

    [CustomEditor(typeof(BehaviorTreeAsset))]
    public class BehaviorTreeAssetInspector : UnityEditor.Editor {
        public override void OnInspectorGUI() {
            var tree = (BehaviorTreeAsset)target;

            if (GUILayout.Button("Open in Behavior Editor", GUILayout.Height(30f))) BehaviorEditorWindow.Open(tree);

            EditorGUILayout.Space();
            EditorGUILayout.LabelField("Nodes", tree.nodes.Count.ToString());
            EditorGUILayout.LabelField("Root", tree.Root != null ? tree.Root.DisplayName : "(none)");
            serializedObject.Update();
            EditorGUILayout.PropertyField(serializedObject.FindProperty("description"));
            serializedObject.ApplyModifiedProperties();
        }
    }

    //AIAgent inspector. The Scene view previews only what the field you last clicked controls:
    //the vision cone while you edit View Distance / View Angle, the route while you edit Waypoints, etc.
    //"Show all" previews everything at once.
    [CustomEditor(typeof(AIAgent))]
    public class AIAgentInspector : UnityEditor.Editor {
        private enum Preview { None, Vision, Proximity, Stopping, Route, TreeRanges }

        private static readonly EditorPrefToggle s_showAll = new EditorPrefToggle("AIToolkit.PreviewAll", false);

        private static readonly Color VisionColor = new Color(1f, 0.85f, 0.2f);
        private static readonly Color ProximityColor = new Color(1f, 0.6f, 0.2f);
        private static readonly Color StoppingColor = new Color(0.8f, 0.8f, 0.8f);
        private static readonly Color RouteColor = new Color(0.3f, 0.8f, 1f);
        private static readonly Color RangeColor = new Color(0.3f, 0.95f, 0.6f);

        //Field rects from the last repaint, to tell which field a click lands on
        private readonly List<KeyValuePair<Rect, string>> m_fieldRects = new List<KeyValuePair<Rect, string>>();
        private string m_focusedField;

        public override bool RequiresConstantRepaint() => Application.isPlaying;

        public override void OnInspectorGUI() {
            var agent = (AIAgent)target;
            TrackFocus();

            using (new GUILayout.HorizontalScope()) {
                using (new EditorGUI.DisabledScope(agent.behaviorTree == null)) {
                    if (GUILayout.Button("Edit Behavior Tree")) BehaviorEditorWindow.Open(agent.behaviorTree);
                }
                if (GUILayout.Button("Open AI Debugger")) {
                    AIDebugContext.SelectedAgent = agent;
                    AIDebuggerWindow.Open();
                }
            }

            if (Application.isPlaying && agent.Runner != null) {
                BehaviorTreeRunner r = agent.Runner;
                string branch = r.ActiveBranch != null ? r.ActiveBranch.DisplayName : "-";
                string action = r.ActiveAction != null ? r.ActiveAction.DisplayName : "-";
                EditorGUILayout.HelpBox($"Doing: {branch} › {action}\nSees target: {(agent.TargetVisible ? "YES" : "no")}", MessageType.None);
            }

            EditorGUILayout.Space();
            using (new GUILayout.HorizontalScope()) {
                Preview focus = PreviewFor(m_focusedField);
                string status = s_showAll.Value ? "Scene preview: everything"
                    : focus == Preview.None ? "Scene preview: click a field (e.g. View Angle) to see it"
                    : "Scene preview: " + ObjectNames.NicifyVariableName(focus.ToString());
                GUILayout.Label(status, EditorStyles.miniLabel);
                GUILayout.FlexibleSpace();
                bool all = GUILayout.Toggle(s_showAll.Value, "Show all", EditorStyles.miniButton, GUILayout.Width(64f));
                if (all != s_showAll.Value) {
                    s_showAll.Value = all;
                    SceneView.RepaintAll();
                }
            }
            EditorGUILayout.Space(2f);

            DrawFields();
        }

        //Default inspector, drawn field by field to know where each one is
        private void DrawFields() {
            serializedObject.Update();
            bool repaint = Event.current.type == EventType.Repaint;
            if (repaint) m_fieldRects.Clear();

            SerializedProperty it = serializedObject.GetIterator();
            for (bool enter = true; it.NextVisible(enter); enter = false) {
                using (new EditorGUI.DisabledScope(it.propertyPath == "m_Script")) {
                    EditorGUILayout.PropertyField(it, true);
                }
                if (repaint) m_fieldRects.Add(new KeyValuePair<Rect, string>(GUILayoutUtility.GetLastRect(), it.propertyPath));
            }
            serializedObject.ApplyModifiedProperties();
        }

        //A click on a field focuses it; a click anywhere else in the inspector clears it
        private void TrackFocus() {
            Event e = Event.current;
            if (e.type != EventType.MouseDown) return;

            string clicked = null;
            foreach (var field in m_fieldRects) {
                if (field.Key.Contains(e.mousePosition)) { clicked = field.Value; break; }
            }
            if (clicked == m_focusedField) return;
            m_focusedField = clicked;
            SceneView.RepaintAll();
        }

        private static Preview PreviewFor(string path) {
            if (string.IsNullOrEmpty(path)) return Preview.None;
            switch (path) {
                case nameof(AIAgent.viewDistance):
                case nameof(AIAgent.viewAngle):
                case nameof(AIAgent.eyeHeight):
                case nameof(AIAgent.obstacleMask):
                case nameof(AIAgent.target):
                case nameof(AIAgent.targetTag):
                case nameof(AIAgent.targetLayers):
                case nameof(AIAgent.verticalViewAngle):
                    return Preview.Vision;
                case nameof(AIAgent.proximityRadius): return Preview.Proximity;
                case nameof(AIAgent.stoppingDistance): return Preview.Stopping;
                case nameof(AIAgent.behaviorTree): return Preview.TreeRanges;
            }
            return path.StartsWith(nameof(AIAgent.waypoints)) ? Preview.Route : Preview.None;
        }


        // --------SCENE VIEW-------

        private void OnSceneGUI() {
            var agent = (AIAgent)target;
            bool all = s_showAll.Value;
            Preview focus = PreviewFor(m_focusedField);
            if (!all && focus == Preview.None) return;

            Vector3 ground = agent.transform.position + Vector3.up * 0.05f;

            if (all || focus == Preview.Vision) DrawVision(agent, ground, m_focusedField == nameof(AIAgent.eyeHeight));
            if (all || focus == Preview.Proximity) DrawRing(ground, agent.proximityRadius, ProximityColor, $"Proximity {agent.proximityRadius:0.##} m");
            if (all || focus == Preview.Stopping) DrawRing(ground, agent.stoppingDistance, StoppingColor, $"Stops within {agent.stoppingDistance:0.##} m");
            if (all || focus == Preview.TreeRanges) DrawTreeRanges(agent, ground);
            if (all || focus == Preview.Route) DrawRoute(agent);
        }

        private static void DrawVision(AIAgent agent, Vector3 ground, bool showEye) {
            Vector3 from = Quaternion.Euler(0f, -agent.viewAngle * 0.5f, 0f) * agent.transform.forward;
            Handles.color = new Color(VisionColor.r, VisionColor.g, VisionColor.b, 0.12f);
            Handles.DrawSolidArc(ground, Vector3.up, from, agent.viewAngle, agent.viewDistance);
            Handles.color = VisionColor;
            Handles.DrawWireArc(ground, Vector3.up, from, agent.viewAngle, agent.viewDistance, 2f);
            if (agent.viewAngle < 360f) {
                Handles.DrawLine(ground, ground + from * agent.viewDistance);
                Handles.DrawLine(ground, ground + Quaternion.Euler(0f, agent.viewAngle, 0f) * from * agent.viewDistance);
            }
            Handles.Label(ground + agent.transform.forward * agent.viewDistance, $"View {agent.viewAngle:0}° · {agent.viewDistance:0.#} m", EditorStyles.miniBoldLabel);

            if (showEye) {
                Vector3 eye = agent.transform.position + Vector3.up * agent.eyeHeight;
                Handles.DrawDottedLine(agent.transform.position, eye, 3f);
                Handles.DrawWireDisc(eye, Vector3.up, 0.15f);
                Handles.Label(eye, $"Eye {agent.eyeHeight:0.##} m", EditorStyles.miniBoldLabel);
            }
        }

        private static void DrawTreeRanges(AIAgent agent, Vector3 ground) {
            if (agent.behaviorTree == null || agent.behaviorTree.nodes == null) return;
            var drawn = new List<float>();
            foreach (BTNode node in agent.behaviorTree.NodesWithSubtrees()) {
                if (!(node is IRangeNode r) || r.Range <= 0f || drawn.Contains(r.Range)) continue;
                drawn.Add(r.Range);
                DrawRing(ground, r.Range, RangeColor, $"{node.DisplayName} · {r.Range:0.#} m");
            }
        }

        private static void DrawRing(Vector3 centre, float radius, Color color, string label) {
            if (radius <= 0f) return;
            Handles.color = color;
            Handles.DrawWireDisc(centre, Vector3.up, radius, 2f);
            Handles.Label(centre + Vector3.right * radius, label, EditorStyles.miniBoldLabel);
        }

        private static void DrawRoute(AIAgent agent) {
            Transform[] route = agent.waypoints;
            if (route == null) return;
            Handles.color = RouteColor;
            for (int i = 0; i < route.Length; i++) {
                if (route[i] == null) continue;
                Handles.DrawWireDisc(route[i].position, Vector3.up, 0.3f, 2f);
                Handles.Label(route[i].position + Vector3.up * 0.4f, (i + 1).ToString(), EditorStyles.miniBoldLabel);
                Transform next = route[(i + 1) % route.Length];
                if (next != null) Handles.DrawLine(route[i].position, next.position, 2f);
            }
        }
    }
}
