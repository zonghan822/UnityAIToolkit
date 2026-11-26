using System;
using System.Collections.Generic;
using System.Linq;
using AIToolkit.Common.Editor;
using UnityEditor;
using UnityEditor.Callbacks;
using UnityEngine;

namespace AIToolkit.Editor {

    //Visual node editor for BehaviorTreeAsset. In Play Mode it doubles as a live view:
    //nodes light up with the state they returned on the selected agent's latest tick.
    public class BehaviorEditorWindow : EditorWindow {
        // --------VARIABLES AND DECLARATIONS---------

        private const float ToolbarHeight = 21f;
        private const float InspectorWidth = 300f;
        private const float NodeWidth = 180f;
        private const float NodeHeight = 58f;
        private const float HeaderHeight = 20f;
        private const float PortSize = 12f;
        private const float LayoutRowSpacing = 110f;
        private const float LayoutColumnGap = 24f;
        private const float MinZoom = 0.25f;
        private const float MaxZoom = 2f;
        private const float ZoomStep = 1.1f;
        //Below this zoom, text is too small to read so it is skipped
        private const float MinTextZoom = 0.4f;

        private enum DragMode { None, Pan, Node, Connect }

        [SerializeField] private BehaviorTreeAsset m_asset;
        [SerializeField] private Vector2 m_pan = new Vector2(300f, 60f);
        [SerializeField] private float m_zoom = 1f;
        [SerializeField] private string m_selectedGuid;

        private SerializedObject m_so;
        private DragMode m_drag;
        private string m_connectFromGuid;
        private Vector2 m_mouse;
        private bool m_nodeMoved;
        private Vector2 m_inspectorScroll;
        private PlayModeRepaintTimer m_repaintTimer;
        private Rect m_canvasRect;

        //Per-repaint caches
        private HashSet<string> m_reachable = new HashSet<string>();
        private AIAgent m_liveAgent;
        private Dictionary<string, int> m_liveIndex = new Dictionary<string, int>();

        private static List<KeyValuePair<Type, BTNodeInfoAttribute>> s_nodeTypes;
        private static GUIStyle s_titleStyle, s_subStyle, s_summaryStyle, s_commentStyle, s_badgeStyle, s_stateStyle, s_orderStyle;

        //Copies of the canvas styles with font sizes scaled to the current zoom
        private GUIStyle m_zTitle, m_zSub, m_zSummary, m_zComment, m_zBadge, m_zState, m_zOrder;
        private float m_styleZoom = -1f;

        private bool ShowText => m_zoom >= MinTextZoom;


        // --------OPENING-------

        [MenuItem("Tools/AI Toolkit/Behavior Editor", priority = 0)]
        public static BehaviorEditorWindow Open() {
            var window = GetWindow<BehaviorEditorWindow>();
            window.titleContent = new GUIContent("Behavior Editor");
            window.minSize = new Vector2(700f, 400f);
            window.Show();
            return window;
        }

        public static BehaviorEditorWindow Open(BehaviorTreeAsset asset) {
            BehaviorEditorWindow window = Open();
            window.SetAsset(asset);
            return window;
        }

        //Double-clicking a Behavior Tree asset opens it here
        [OnOpenAsset]
        private static bool OnOpenAsset(EntityId entityId, int line) {
            if (EditorUtility.EntityIdToObject(entityId) is BehaviorTreeAsset asset) {
                Open(asset);
                return true;
            }
            return false;
        }

        public void SetAsset(BehaviorTreeAsset asset) {
            if (m_asset == asset) return;
            m_asset = asset;
            m_so = null;
            m_selectedGuid = null;
            if (asset != null) FrameAll();
            Repaint();
        }

        public void SelectNode(string guid) {
            m_selectedGuid = guid;
            BTNode n = m_asset != null ? m_asset.FindNode(guid) : null;
            if (n != null && m_canvasRect.width > 0f) {
                if (!new Rect(0f, 0f, m_canvasRect.width, m_canvasRect.height).Overlaps(NodeRect(n)))
                    m_pan = m_canvasRect.size * 0.5f - (n.position + new Vector2(NodeWidth, NodeHeight) * 0.5f) * m_zoom;
            }
            Repaint();
        }

        private void OnEnable() {
            titleContent = new GUIContent("Behavior Editor");
            wantsMouseMove = true;
            if (m_zoom < MinZoom || m_zoom > MaxZoom) m_zoom = 1f;
            Undo.undoRedoPerformed += OnUndoRedo;
            EditorApplication.update += OnEditorUpdate;
            AIDebugContext.Changed += Repaint;
        }

        private void OnDisable() {
            Undo.undoRedoPerformed -= OnUndoRedo;
            EditorApplication.update -= OnEditorUpdate;
            AIDebugContext.Changed -= Repaint;
        }

        private void OnUndoRedo() {
            m_so = null;
            Repaint();
        }

        private void OnEditorUpdate() {
            //Live view: repaint ~20 times a second while playing
            if (m_repaintTimer.Tick(0.05)) Repaint();
        }

        private void OnSelectionChange() {
            if (Selection.activeObject is BehaviorTreeAsset asset) {
                SetAsset(asset);
                return;
            }
            GameObject go = Selection.activeGameObject;
            AIAgent agent = go != null ? go.GetComponentInParent<AIAgent>() : null;
            if (agent != null && agent.behaviorTree != null) SetAsset(agent.behaviorTree);
        }


        // --------GUI-------

        private void OnGUI() {
            InitStyles();

            DrawToolbar();

            if (m_asset == null) {
                DrawEmptyState();
                return;
            }

            if (m_so == null || m_so.targetObject != m_asset) m_so = new SerializedObject(m_asset);

            PrepareFrameCaches();

            m_canvasRect = new Rect(0f, ToolbarHeight, position.width - InspectorWidth, position.height - ToolbarHeight);
            Rect inspectorRect = new Rect(m_canvasRect.xMax, ToolbarHeight, InspectorWidth, m_canvasRect.height);

            //Inspector first: it goes through SerializedObject, the canvas edits the asset directly
            m_so.Update();
            DrawInspector(inspectorRect);
            if (m_so.ApplyModifiedProperties()) SyncSelectedToRuntime();

            DrawCanvas(m_canvasRect);
        }

        private void PrepareFrameCaches() {
            m_reachable.Clear();
            BTNode root = m_asset.Root;
            if (root != null) {
                var stack = new Stack<BTNode>();
                stack.Push(root);
                while (stack.Count > 0) {
                    BTNode n = stack.Pop();
                    if (!m_reachable.Add(n.guid)) continue;
                    foreach (string c in n.childGuids) {
                        BTNode child = m_asset.FindNode(c);
                        if (child != null) stack.Push(child);
                    }
                }
            }

            m_liveAgent = AIDebugContext.FindLiveAgent(m_asset);
            m_liveIndex.Clear();
            if (m_liveAgent != null) {
                //Keyed by the guid in this asset; a subtree run in several places shows its first copy
                List<BTNode> nodes = m_liveAgent.Runner.Nodes;
                for (int i = 0; i < nodes.Count; i++) {
                    BTNode live = nodes[i];
                    if (live != null && live.sourceAsset == m_asset && !m_liveIndex.ContainsKey(live.sourceGuid)) m_liveIndex[live.sourceGuid] = i;
                }
            }
        }

        private void DrawToolbar() {
            GUILayout.BeginHorizontal(EditorStyles.toolbar);

            if (GUILayout.Button("New", EditorStyles.toolbarButton, GUILayout.Width(40f))) CreateNewAsset();

            var picked = (BehaviorTreeAsset)EditorGUILayout.ObjectField(m_asset, typeof(BehaviorTreeAsset), false, GUILayout.Width(220f));
            if (picked != m_asset) SetAsset(picked);

            using (new EditorGUI.DisabledScope(m_asset == null)) {
                if (GUILayout.Button("Save", EditorStyles.toolbarButton, GUILayout.Width(40f))) AssetDatabase.SaveAssetIfDirty(m_asset);
                if (GUILayout.Button("Auto Layout", EditorStyles.toolbarButton, GUILayout.Width(80f))) AutoLayout();
                if (GUILayout.Button("Frame", EditorStyles.toolbarButton, GUILayout.Width(50f))) FrameAll();
                if (GUILayout.Button(new GUIContent($"{m_zoom * 100f:0}%", "Reset zoom to 100%"), EditorStyles.toolbarButton, GUILayout.Width(46f)))
                    ZoomAround(m_canvasRect.size * 0.5f, 1f);
            }

            if (GUILayout.Button(new GUIContent("New Node Script...", "Write a new kind of node for this game (an action, condition, decorator or composite) from a template"),
                                 EditorStyles.toolbarButton)) NodeScriptCreator.Open();

            GUILayout.FlexibleSpace();
            DrawLiveToolbar();

            GUILayout.EndHorizontal();
        }

        private void DrawLiveToolbar() {
            if (!Application.isPlaying || m_asset == null) {
                GUILayout.Label("Enter Play Mode to see agents run this tree live", EditorStyles.miniLabel);
                return;
            }

            var agents = AIAgent.All.Where(a => a != null && a.Runner != null && a.Runner.Uses(m_asset)).ToList();
            if (agents.Count == 0) {
                GUILayout.Label("No agents running this tree", EditorStyles.miniLabel);
                return;
            }

            AIAgent live = AIDebugContext.FindLiveAgent(m_asset);
            int current = Mathf.Max(0, agents.IndexOf(live));

            Color prev = GUI.color;
            if (AIDebugContext.IsScrubbing && live == AIDebugContext.SelectedAgent) {
                GUI.color = AIStyles.Running;
                GUILayout.Label($"REPLAY  t = {AIDebugContext.CurrentFrame.time:0.00}s", EditorStyles.toolbarButton);
                GUI.color = prev;
                if (GUILayout.Button("Back to Live", EditorStyles.toolbarButton)) AIDebugContext.StopScrubbing();
            }
            else {
                GUI.color = AIStyles.Success;
                GUILayout.Label("● LIVE", EditorStyles.toolbarButton);
                GUI.color = prev;
            }

            int picked = EditorGUILayout.Popup(current, agents.Select(a => a.name).ToArray(), EditorStyles.toolbarPopup, GUILayout.Width(140f));
            if (picked != current) {
                AIDebugContext.SelectedAgent = agents[picked];
                Selection.activeGameObject = agents[picked].gameObject;
            }
        }

        private void DrawEmptyState() {
            Rect r = new Rect(0f, ToolbarHeight, position.width, position.height - ToolbarHeight);
            EditorGUI.DrawRect(r, new Color(0.16f, 0.16f, 0.16f));
            GUILayout.BeginArea(new Rect(r.center.x - 180f, r.center.y - 60f, 360f, 140f));
            GUILayout.Label("No Behavior Tree open", EditorStyles.boldLabel);
            GUILayout.Label("Pick a tree in the toolbar, double-click a Behavior Tree asset, or select an AI Agent in the scene.", EditorStyles.wordWrappedLabel);
            GUILayout.Space(8f);
            if (GUILayout.Button("Create New Behavior Tree", GUILayout.Height(28f))) CreateNewAsset();
            GUILayout.EndArea();
        }


        // --------CANVAS-------

        private void DrawCanvas(Rect rect) {
            EditorGUI.DrawRect(rect, new Color(0.14f, 0.14f, 0.15f));

            UpdateZoomStyles();

            GUI.BeginGroup(rect);
            Rect local = new Rect(0f, 0f, rect.width, rect.height);

            DrawGrid(local, 20f * m_zoom, new Color(1f, 1f, 1f, 0.03f));
            DrawGrid(local, 100f * m_zoom, new Color(1f, 1f, 1f, 0.07f));

            Event e = Event.current;
            if (e.type == EventType.MouseMove || e.type == EventType.MouseDrag) m_mouse = e.mousePosition;

            DrawEdges();

            if (m_drag == DragMode.Connect) {
                BTNode from = m_asset.FindNode(m_connectFromGuid);
                if (from != null) DrawEdge(OutPort(from), m_mouse, Color.white, 3f);
            }

            foreach (BTNode n in m_asset.nodes) {
                if (n != null) DrawNode(n);
            }

            DrawCanvasOverlay(local);
            HandleCanvasInput(e, local);

            GUI.EndGroup();
        }

        private void DrawGrid(Rect r, float spacing, Color color) {
            //Zoomed far out the fine grid would turn into a solid smear
            if (spacing < 8f) return;

            Handles.BeginGUI();
            Handles.color = color;
            float ox = m_pan.x % spacing, oy = m_pan.y % spacing;
            for (float x = ox; x < r.width; x += spacing) Handles.DrawLine(new Vector3(x, 0f), new Vector3(x, r.height));
            for (float y = oy; y < r.height; y += spacing) Handles.DrawLine(new Vector3(0f, y), new Vector3(r.width, y));
            Handles.color = Color.white;
            Handles.EndGUI();
        }

        private void DrawEdges() {
            foreach (BTNode parent in m_asset.nodes) {
                if (parent == null) continue;
                for (int i = 0; i < parent.childGuids.Count; i++) {
                    BTNode child = m_asset.FindNode(parent.childGuids[i]);
                    if (child == null) continue;

                    Color color = new Color(0.6f, 0.6f, 0.6f, 0.8f);
                    float width = 2.5f;
                    if (TryGetNodeState(child, out NodeState state, out bool visited) && visited) {
                        color = AIStyles.StateColor(state);
                        width = 4f;
                    }

                    Vector2 inPort = InPort(child);
                    DrawEdge(OutPort(parent), inPort, color, width);

                    //Execution order badge (children run left to right)
                    if (parent.childGuids.Count > 1 && ShowText) {
                        float z = m_zoom;
                        GUI.Label(new Rect(inPort.x + 6f * z, inPort.y - 17f * z, 20f * z, 16f * z), (i + 1).ToString(), m_zOrder);
                    }
                }
            }
        }

        private void DrawEdge(Vector2 from, Vector2 to, Color color, float width) {
            float tangent = Mathf.Max(30f * m_zoom, Mathf.Abs(to.y - from.y) * 0.5f);
            //Lines thin out when zoomed away, but never vanish or get absurdly thick
            float scaledWidth = width * Mathf.Clamp(m_zoom, 0.6f, 1.5f);
            Handles.DrawBezier(from, to, from + Vector2.up * tangent, to + Vector2.down * tangent, color, null, scaledWidth);
        }

        private void DrawNode(BTNode n) {
            Rect r = NodeRect(n);
            bool selected = n.guid == m_selectedGuid;
            bool isRoot = n.guid == m_asset.rootGuid;
            bool hasLive = TryGetNodeState(n, out NodeState state, out bool visited);

            //Outline: live state wins, then selection
            if (hasLive && visited) ToolGUI.DrawBorder(r, 3f, AIStyles.StateColor(state));
            else if (selected) ToolGUI.DrawBorder(r, 2f, Color.white);
            else ToolGUI.DrawBorder(r, 1f, new Color(0f, 0f, 0f, 0.6f));
            if (selected && hasLive && visited) ToolGUI.DrawBorder(new Rect(r.x - 3f, r.y - 3f, r.width + 6f, r.height + 6f), 1f, Color.white);

            //All offsets below are authored at 100% zoom and scaled by z
            float z = m_zoom;
            float header = HeaderHeight * z;

            EditorGUI.DrawRect(r, new Color(0.2f, 0.2f, 0.21f));
            Color kind = AIStyles.KindColor(n.Kind);
            EditorGUI.DrawRect(new Rect(r.x, r.y, r.width, header), kind);

            if (ShowText) {
                float titleIndent = (n.breakpoint ? 18f : 6f) * z;
                GUI.Label(new Rect(r.x + titleIndent, r.y + 1f * z, r.width - titleIndent - 22f * z, header), n.DisplayName, m_zTitle);

                string typeLine = !string.IsNullOrEmpty(n.title) ? n.DefaultName : n.Kind.ToString();
                GUI.Label(new Rect(r.x + 6f * z, r.y + header + 2f * z, r.width - 12f * z, 16f * z), typeLine, m_zSub);
                //While playing, the live copy's summary (e.g. a Utility Score's current score)
                BTNode liveNode = LiveNode(n);
                string summary = liveNode != null ? liveNode.Summary : n.Summary;
                if (!string.IsNullOrEmpty(summary))
                    GUI.Label(new Rect(r.x + 6f * z, r.y + header + 18f * z, r.width - 12f * z, 16f * z), summary, m_zSummary);
            }

            if (n.breakpoint) {
                Handles.BeginGUI();
                Handles.color = AIStyles.Failure;
                Handles.DrawSolidDisc(new Vector3(r.x + 9f * z, r.y + header * 0.5f), Vector3.forward, 5f * z);
                Handles.color = Color.white;
                Handles.EndGUI();
            }

            string warning = Validate(n);
            if (warning != null) {
                Rect iconRect = new Rect(r.xMax - 20f * z, r.y + 2f * z, 16f * z, 16f * z);
                GUI.DrawTexture(iconRect, EditorGUIUtility.IconContent("console.warnicon.sml").image, ScaleMode.ScaleToFit);
                GUI.Label(iconRect, new GUIContent("", warning));
            }

            if (isRoot) {
                Rect badge = new Rect(r.x, r.y - 18f * z, 44f * z, 16f * z);
                EditorGUI.DrawRect(badge, new Color(0.9f, 0.9f, 0.9f));
                if (ShowText) GUI.Label(badge, "ROOT", m_zBadge);
            }

            if (hasLive && visited && ShowText) {
                Rect tag = new Rect(r.xMax - 70f * z, r.yMax - 17f * z, 66f * z, 15f * z);
                Color prev = GUI.color;
                GUI.color = AIStyles.StateColor(state);
                GUI.Label(tag, state.ToString().ToUpperInvariant(), m_zState);
                GUI.color = prev;
            }

            if (!string.IsNullOrEmpty(n.comment) && ShowText)
                GUI.Label(new Rect(r.x, r.yMax + 3f * z, r.width, 30f * z), n.comment, m_zComment);

            //Ports
            if (!isRoot) EditorGUI.DrawRect(InPortRect(n), new Color(0.75f, 0.75f, 0.75f));
            if (n.MaxChildren > 0) EditorGUI.DrawRect(OutPortRect(n), kind * 1.2f);

            //Dim nodes the live tick did not touch
            if (hasLive && !visited) EditorGUI.DrawRect(r, new Color(0.08f, 0.08f, 0.08f, 0.55f));
            else if (!hasLive && !isRoot && !m_reachable.Contains(n.guid)) EditorGUI.DrawRect(r, new Color(0.08f, 0.08f, 0.08f, 0.35f));
        }

        private void DrawCanvasOverlay(Rect local) {
            string hint = m_drag == DragMode.Connect
                ? "Release on a node to connect, or on empty space to create a new child"
                : "Right-click: add node  •  Drag bottom port: connect  •  Drag empty space: pan  •  Scroll: zoom  •  F: frame  •  Del: delete";
            GUI.Label(new Rect(8f, local.height - 20f, local.width - 16f, 18f), hint, EditorStyles.miniLabel);

            GUI.Label(new Rect(8f, 6f, 400f, 20f), m_asset.name, EditorStyles.boldLabel);
            if (Application.isPlaying && m_liveAgent != null) {
                string mode = AIDebugContext.IsScrubbing && m_liveAgent == AIDebugContext.SelectedAgent ? "Replaying" : "Watching";
                GUI.Label(new Rect(8f, 24f, 400f, 18f), $"{mode}: {m_liveAgent.name}", EditorStyles.miniLabel);
            }
        }

        private void HandleCanvasInput(Event e, Rect local) {
            switch (e.type) {
                case EventType.MouseDown: {
                    if (!local.Contains(e.mousePosition)) return;
                    GUI.FocusControl(null);
                    BTNode hit = NodeAt(e.mousePosition);

                    if (e.button == 0) {
                        //Output port: start a new connection
                        BTNode portOwner = OutPortAt(e.mousePosition);
                        if (portOwner != null) {
                            m_drag = DragMode.Connect;
                            m_connectFromGuid = portOwner.guid;
                            m_mouse = e.mousePosition;
                            e.Use();
                            return;
                        }

                        //Input port: pick the existing connection back up
                        BTNode inOwner = InPortAt(e.mousePosition);
                        BTNode parent = inOwner != null ? m_asset.FindParent(inOwner) : null;
                        if (parent != null) {
                            Undo.RecordObject(m_asset, "Disconnect Node");
                            m_asset.Disconnect(inOwner);
                            EditorUtility.SetDirty(m_asset);
                            m_drag = DragMode.Connect;
                            m_connectFromGuid = parent.guid;
                            m_mouse = e.mousePosition;
                            e.Use();
                            return;
                        }

                        //Double-click a Run Subtree node to open its subtree
                        if (hit is RunSubtree run && e.clickCount == 2 && run.subtree != null) {
                            SetAsset(run.subtree);
                            e.Use();
                            return;
                        }

                        if (hit != null) {
                            m_selectedGuid = hit.guid;
                            m_drag = DragMode.Node;
                            m_nodeMoved = false;
                            Undo.RecordObject(m_asset, "Move Node");
                        }
                        else {
                            m_selectedGuid = null;
                            m_drag = DragMode.Pan;
                        }
                        e.Use();
                    }
                    else if (e.button == 2) {
                        m_drag = DragMode.Pan;
                        e.Use();
                    }
                    else if (e.button == 1) {
                        if (hit != null) {
                            m_selectedGuid = hit.guid;
                            ShowNodeMenu(hit, e.mousePosition);
                        }
                        else {
                            ShowCreateMenu(e.mousePosition, null);
                        }
                        e.Use();
                    }
                    break;
                }

                case EventType.MouseDrag: {
                    if (m_drag == DragMode.Pan) {
                        m_pan += e.delta;
                        e.Use();
                    }
                    else if (m_drag == DragMode.Node) {
                        BTNode n = m_asset.FindNode(m_selectedGuid);
                        if (n != null) {
                            //Mouse delta is in screen pixels, node positions are in canvas units
                            n.position += e.delta / m_zoom;
                            m_nodeMoved = true;
                        }
                        e.Use();
                    }
                    else if (m_drag == DragMode.Connect) {
                        e.Use();
                    }
                    break;
                }

                case EventType.MouseUp: {
                    if (m_drag == DragMode.Node && m_nodeMoved) {
                        BTNode n = m_asset.FindNode(m_selectedGuid);
                        if (n != null) n.position = new Vector2(Mathf.Round(n.position.x / 10f) * 10f, Mathf.Round(n.position.y / 10f) * 10f);
                        //Moving a node sideways can change its execution order
                        m_asset.SortAllChildren();
                        EditorUtility.SetDirty(m_asset);
                    }
                    else if (m_drag == DragMode.Connect) {
                        BTNode from = m_asset.FindNode(m_connectFromGuid);
                        BTNode to = NodeAt(e.mousePosition);
                        if (from != null && to != null) {
                            if (m_asset.CanConnect(from, to)) {
                                Undo.RecordObject(m_asset, "Connect Nodes");
                                m_asset.Connect(from, to);
                                EditorUtility.SetDirty(m_asset);
                            }
                            else if (to != from) {
                                ShowNotification(new GUIContent(from.MaxChildren <= 0 ? $"{from.Kind} nodes cannot have children" : "That connection would create a loop or re-parent the root"), 1.5);
                            }
                        }
                        else if (from != null && local.Contains(e.mousePosition)) {
                            ShowCreateMenu(e.mousePosition, from);
                        }
                    }

                    if (m_drag != DragMode.None) {
                        m_drag = DragMode.None;
                        e.Use();
                    }
                    break;
                }

                //Drop a Behavior Tree asset on the canvas: a Run Subtree node for it, attached to the node it's dropped on
                case EventType.DragUpdated:
                case EventType.DragPerform: {
                    if (!local.Contains(e.mousePosition)) return;
                    BehaviorTreeAsset dropped = DragAndDrop.objectReferences.OfType<BehaviorTreeAsset>().FirstOrDefault();
                    if (dropped == null) return;

                    DragAndDrop.visualMode = dropped == m_asset ? DragAndDropVisualMode.Rejected : DragAndDropVisualMode.Link;
                    if (e.type == EventType.DragPerform && dropped != m_asset) {
                        DragAndDrop.AcceptDrag();
                        BTNode onto = NodeAt(e.mousePosition);
                        BTNode parent = onto != null && onto.MaxChildren > 0 ? onto : null;
                        Vector2 pos = parent != null ? parent.position + new Vector2(0f, LayoutRowSpacing)
                                                     : ScreenToCanvas(e.mousePosition) - new Vector2(NodeWidth * 0.5f, 0f);
                        CreateNode(typeof(RunSubtree), pos, parent, n => ((RunSubtree)n).subtree = dropped);
                    }
                    e.Use();
                    break;
                }

                case EventType.ScrollWheel: {
                    if (!local.Contains(e.mousePosition) || Mathf.Approximately(e.delta.y, 0f)) return;
                    //Scroll up = zoom in, anchored on the mouse so the point under it stays put
                    float factor = e.delta.y < 0f ? ZoomStep : 1f / ZoomStep;
                    ZoomAround(e.mousePosition, m_zoom * factor);
                    e.Use();
                    break;
                }

                case EventType.KeyDown: {
                    if (GUIUtility.keyboardControl != 0) return;
                    if (e.keyCode == KeyCode.Delete || (e.keyCode == KeyCode.Backspace && e.command)) {
                        BTNode n = m_asset.FindNode(m_selectedGuid);
                        if (n != null) DeleteNode(n);
                        e.Use();
                    }
                    else if (e.keyCode == KeyCode.F) {
                        FrameAll();
                        e.Use();
                    }
                    else if (e.keyCode == KeyCode.D && (e.control || e.command)) {
                        BTNode n = m_asset.FindNode(m_selectedGuid);
                        if (n != null) DuplicateNode(n);
                        e.Use();
                    }
                    break;
                }
            }
        }


        // --------MENUS & EDITING-------

        private static List<KeyValuePair<Type, BTNodeInfoAttribute>> NodeTypes {
            get {
                if (s_nodeTypes != null) return s_nodeTypes;

                //Any BTNode subclass anywhere in the project shows up automatically, except helpers in test code
                s_nodeTypes = TypeCache.GetTypesDerivedFrom<BTNode>()
                    .Where(t => !t.IsAbstract && !t.IsGenericType && !IsTestAssembly(t.Assembly))
                    .Select(t => new KeyValuePair<Type, BTNodeInfoAttribute>(t,
                        (BTNodeInfoAttribute)Attribute.GetCustomAttribute(t, typeof(BTNodeInfoAttribute))
                        ?? new BTNodeInfoAttribute("Custom/" + BTNode.Nicify(t.Name))))
                    .OrderBy(p => p.Value.menuPath)
                    .ToList();
                return s_nodeTypes;
            }
        }

        private static bool IsTestAssembly(System.Reflection.Assembly assembly) =>
            assembly.GetReferencedAssemblies().Any(r => r.Name == "nunit.framework");

        private void ShowCreateMenu(Vector2 localMouse, BTNode connectFrom) {
            var menu = new GenericMenu();
            Vector2 pos = ScreenToCanvas(localMouse) - new Vector2(NodeWidth * 0.5f, 0f);

            foreach (var pair in NodeTypes) {
                Type type = pair.Key;
                menu.AddItem(new GUIContent((connectFrom != null ? "Add Child/" : "Add/") + pair.Value.menuPath), false, () => CreateNode(type, pos, connectFrom));
            }
            foreach (BTNodePreset preset in BehaviorEditorMenu.Presets()) {
                BTNodePreset p = preset;
                menu.AddItem(new GUIContent((connectFrom != null ? "Add Child/" : "Add/") + p.menuPath), false, () => CreateNode(p.type, pos, connectFrom, p.setup));
            }

            menu.AddSeparator((connectFrom != null ? "Add Child/" : "Add/"));
            menu.AddItem(new GUIContent((connectFrom != null ? "Add Child/" : "Add/") + "New Node Script..."), false, () => NodeScriptCreator.Open());

            if (connectFrom == null) {
                menu.AddSeparator("");
                menu.AddItem(new GUIContent("Auto Layout"), false, AutoLayout);
                menu.AddItem(new GUIContent("Frame All  (F)"), false, FrameAll);
            }
            menu.ShowAsContext();
        }

        private void ShowNodeMenu(BTNode n, Vector2 localMouse) {
            var menu = new GenericMenu();

            if (n.MaxChildren > 0) {
                Vector2 below = n.position + new Vector2(0f, LayoutRowSpacing);
                foreach (var pair in NodeTypes) {
                    Type type = pair.Key;
                    menu.AddItem(new GUIContent("Add Child/" + pair.Value.menuPath), false, () => CreateNode(type, below, n));
                }
                foreach (BTNodePreset preset in BehaviorEditorMenu.Presets()) {
                    BTNodePreset p = preset;
                    menu.AddItem(new GUIContent("Add Child/" + p.menuPath), false, () => CreateNode(p.type, below, n, p.setup));
                }
                menu.AddSeparator("");
            }

            if (n is RunSubtree run) {
                if (run.subtree != null) menu.AddItem(new GUIContent("Open Subtree  (double-click)"), false, () => SetAsset(run.subtree));
                else menu.AddDisabledItem(new GUIContent("Open Subtree  (double-click)"));
                menu.AddSeparator("");
            }
            menu.AddItem(new GUIContent("Save as Subtree..."), false, () => SaveAsSubtree(n));
            menu.AddSeparator("");

            if (n.guid != m_asset.rootGuid) menu.AddItem(new GUIContent("Set as Root"), false, () => SetRoot(n));
            else menu.AddDisabledItem(new GUIContent("Set as Root"));

            menu.AddItem(new GUIContent("Breakpoint"), n.breakpoint, () => ToggleBreakpoint(n));
            menu.AddItem(new GUIContent("Duplicate  (Ctrl+D)"), false, () => DuplicateNode(n));

            if (m_asset.FindParent(n) != null) menu.AddItem(new GUIContent("Disconnect from Parent"), false, () => {
                Undo.RecordObject(m_asset, "Disconnect Node");
                m_asset.Disconnect(n);
                EditorUtility.SetDirty(m_asset);
            });

            menu.AddSeparator("");
            menu.AddItem(new GUIContent("Delete  (Del)"), false, () => DeleteNode(n));
            menu.ShowAsContext();
        }

        private void CreateNode(Type type, Vector2 canvasPos, BTNode parent, Action<BTNode> setup = null) {
            Undo.RecordObject(m_asset, "Add Node");
            BTNode n = m_asset.AddNode(type, canvasPos);
            setup?.Invoke(n);
            if (parent != null) m_asset.Connect(parent, n);
            m_selectedGuid = n.guid;
            EditorUtility.SetDirty(m_asset);
            m_so = null;
            WarnStructureChangeInPlayMode();
        }

        private void DeleteNode(BTNode n) {
            Undo.RecordObject(m_asset, "Delete Node");
            m_asset.RemoveNode(n);
            if (m_selectedGuid == n.guid) m_selectedGuid = null;
            EditorUtility.SetDirty(m_asset);
            m_so = null;
            WarnStructureChangeInPlayMode();
        }

        private void DuplicateNode(BTNode n) {
            Undo.RecordObject(m_asset, "Duplicate Node");
            var copy = (BTNode)JsonUtility.FromJson(JsonUtility.ToJson(n), n.GetType());
            copy.guid = Guid.NewGuid().ToString("N");
            copy.childGuids = new List<string>();
            copy.position = n.position + new Vector2(30f, 30f);
            copy.breakpoint = false;
            m_asset.nodes.Add(copy);
            m_selectedGuid = copy.guid;
            EditorUtility.SetDirty(m_asset);
            m_so = null;
        }

        //Moves `n` and everything under it into a new Behavior Tree asset, and puts a Run Subtree node for it in its place
        private void SaveAsSubtree(BTNode n) {
            string folder = System.IO.Path.GetDirectoryName(AssetDatabase.GetAssetPath(m_asset))?.Replace('\\', '/');
            string suggested = string.IsNullOrEmpty(n.title) ? n.DefaultName.Replace(" ", "") : n.title.Replace(" ", "");
            string path = EditorUtility.SaveFilePanelInProject("Save as Subtree", suggested, "asset",
                "Save this branch as its own Behavior Tree. It's replaced here by a Run Subtree node, and any other tree can run it too.", folder);
            if (string.IsNullOrEmpty(path)) return;
            //Replacing an existing asset would break whatever points at it
            if (AssetDatabase.LoadMainAssetAtPath(path) != null) {
                EditorUtility.DisplayDialog("Save as Subtree", $"{path} already exists. Pick a new file name.", "OK");
                return;
            }

            //The branch, top first
            var branch = new List<BTNode>();
            var pending = new Stack<BTNode>();
            pending.Push(n);
            while (pending.Count > 0) {
                BTNode b = pending.Pop();
                if (b == null || branch.Contains(b)) continue;
                branch.Add(b);
                foreach (string c in b.childGuids) pending.Push(m_asset.FindNode(c));
            }

            //A full copy of this tree, cut down to the branch: keeps every setting, moved so the branch's top sits at 0,0
            var keep = new HashSet<string>(branch.Select(b => b.guid));
            BehaviorTreeAsset subtree = Instantiate(m_asset);
            subtree.nodes.RemoveAll(b => b == null || !keep.Contains(b.guid));
            foreach (BTNode b in subtree.nodes) b.position -= n.position;
            subtree.rootGuid = n.guid;
            subtree.description = $"Made from \"{n.DisplayName}\" in {m_asset.name}.";

            AssetDatabase.CreateAsset(subtree, path);
            AssetDatabase.SaveAssets();

            //Here: the branch becomes one Run Subtree node in the same place, under the same parent
            Undo.RecordObject(m_asset, "Save as Subtree");
            BTNode parent = m_asset.FindParent(n);
            int slot = parent != null ? parent.childGuids.IndexOf(n.guid) : -1;
            bool wasRoot = m_asset.rootGuid == n.guid;
            foreach (BTNode b in branch) m_asset.RemoveNode(b);

            BTNode runNode = m_asset.AddNode(typeof(RunSubtree), n.position);
            ((RunSubtree)runNode).subtree = subtree;
            runNode.title = n.title;
            runNode.comment = n.comment;
            if (parent != null) parent.childGuids.Insert(Mathf.Clamp(slot, 0, parent.childGuids.Count), runNode.guid);
            if (wasRoot) m_asset.rootGuid = runNode.guid;

            m_selectedGuid = runNode.guid;
            EditorUtility.SetDirty(m_asset);
            AssetDatabase.SaveAssetIfDirty(m_asset);
            m_so = null;
            WarnStructureChangeInPlayMode();
            Debug.Log($"[AI Toolkit] Saved \"{n.DisplayName}\" ({branch.Count} nodes) as the subtree {path}. Double-click its Run Subtree node to edit it.", subtree);
        }

        private void SetRoot(BTNode n) {
            Undo.RecordObject(m_asset, "Set Root");
            m_asset.Disconnect(n);
            m_asset.rootGuid = n.guid;
            EditorUtility.SetDirty(m_asset);
            WarnStructureChangeInPlayMode();
        }

        private void ToggleBreakpoint(BTNode n) {
            Undo.RecordObject(m_asset, "Toggle Breakpoint");
            n.breakpoint = !n.breakpoint;
            EditorUtility.SetDirty(m_asset);
            SyncToRuntime(n);
        }

        private void WarnStructureChangeInPlayMode() {
            if (Application.isPlaying) ShowNotification(new GUIContent("Structure changes apply next time you press Play.\nParameter tweaks apply instantly."), 2.5);
        }

        //Live tuning: push the edited node's parameters into every running copy of this tree
        private void SyncSelectedToRuntime() {
            BTNode n = m_asset.FindNode(m_selectedGuid);
            if (n != null) SyncToRuntime(n);
        }

        private void SyncToRuntime(BTNode assetNode) {
            if (!Application.isPlaying) return;
            string json = JsonUtility.ToJson(assetNode);
            foreach (AIAgent agent in AIAgent.All) {
                if (agent == null || agent.Runner == null || !agent.Runner.Uses(m_asset)) continue;
                foreach (BTNode live in agent.Runner.CopiesOf(m_asset, assetNode.guid)) {
                    if (live.GetType() != assetNode.GetType()) continue;

                    //FromJsonOverwrite only touches serialized fields, runtime state survives.
                    //A subtree's copies have their own guids and children, so those are kept.
                    string keepGuid = live.guid;
                    List<string> keepChildren = live.childGuids;
                    JsonUtility.FromJsonOverwrite(json, live);
                    live.guid = keepGuid;
                    live.childGuids = keepChildren;

                    //A Run Subtree's overrides changed: redo them. A subtree's node changed: keep that use's overrides.
                    if (live is RunSubtree liveRun) agent.Runner.RefreshSubtree(liveRun);
                    else agent.Runner.RunOf(live)?.ApplyOverrides(new[] { live });
                }
            }
        }

        private void CreateNewAsset() {
            string path = EditorUtility.SaveFilePanelInProject("New Behavior Tree", "NewBehaviorTree", "asset", "Choose where to save the behavior tree");
            if (string.IsNullOrEmpty(path)) return;

            var asset = CreateInstance<BehaviorTreeAsset>();
            asset.AddNode(typeof(Selector), Vector2.zero);
            AssetDatabase.CreateAsset(asset, path);
            AssetDatabase.SaveAssets();
            SetAsset(asset);
        }

        private void AutoLayout() {
            if (m_asset.Root == null) return;

            Undo.RecordObject(m_asset, "Auto Layout");
            ApplyAutoLayout(m_asset);
            EditorUtility.SetDirty(m_asset);
            FrameAll();
        }

        //Tidy top-down tree layout. Public so tools (e.g. the demo builder) can reuse it.
        public static void ApplyAutoLayout(BehaviorTreeAsset asset) {
            BTNode root = asset.Root;
            if (root == null) return;

            float nextX = 0f;
            var visited = new HashSet<BTNode>();
            LayoutSubtree(asset, root, 0, ref nextX, visited);

            //Park disconnected nodes in a row underneath
            float maxY = asset.nodes.Where(visited.Contains).Select(n => n.position.y).DefaultIfEmpty(0f).Max();
            float x = 0f;
            foreach (BTNode n in asset.nodes) {
                if (n == null || visited.Contains(n)) continue;
                n.position = new Vector2(x, maxY + LayoutRowSpacing * 1.5f);
                x += NodeWidth + LayoutColumnGap;
            }
        }

        private static float LayoutSubtree(BehaviorTreeAsset asset, BTNode n, int depth, ref float nextX, HashSet<BTNode> visited) {
            visited.Add(n);
            float first = float.NaN, last = 0f;
            foreach (string guid in n.childGuids) {
                BTNode child = asset.FindNode(guid);
                if (child == null || visited.Contains(child)) continue;
                float cx = LayoutSubtree(asset, child, depth + 1, ref nextX, visited);
                if (float.IsNaN(first)) first = cx;
                last = cx;
            }

            float x;
            if (float.IsNaN(first)) {
                x = nextX;
                nextX += NodeWidth + LayoutColumnGap;
            }
            else {
                x = (first + last) * 0.5f;
            }
            n.position = new Vector2(x, depth * LayoutRowSpacing);
            return x;
        }

        private void FrameAll() {
            if (m_asset == null || m_asset.nodes.Count == 0) return;
            Vector2 min = new Vector2(float.MaxValue, float.MaxValue), max = new Vector2(float.MinValue, float.MinValue);
            foreach (BTNode n in m_asset.nodes) {
                if (n == null) continue;
                min = Vector2.Min(min, n.position);
                max = Vector2.Max(max, n.position + new Vector2(NodeWidth, NodeHeight));
            }
            //Leave room for comments under the bottom row and the ROOT badge on top
            min.y -= 24f;
            max.y += 36f;

            Vector2 canvasSize = m_canvasRect.width > 0f ? m_canvasRect.size : new Vector2(position.width - InspectorWidth, position.height - ToolbarHeight);
            Vector2 bounds = max - min;
            const float margin = 60f;
            //Zoom out to fit big trees, but never zoom in past 100% just to fill the view
            float fit = Mathf.Min((canvasSize.x - margin) / Mathf.Max(1f, bounds.x), (canvasSize.y - margin) / Mathf.Max(1f, bounds.y));
            m_zoom = Mathf.Clamp(fit, MinZoom, 1f);
            m_pan = canvasSize * 0.5f - (min + max) * 0.5f * m_zoom;
            Repaint();
        }

        private void ZoomAround(Vector2 screenPoint, float newZoom) {
            Vector2 canvasPoint = ScreenToCanvas(screenPoint);
            m_zoom = Mathf.Clamp(newZoom, MinZoom, MaxZoom);
            m_pan = screenPoint - canvasPoint * m_zoom;
            Repaint();
        }


        // --------INSPECTOR PANEL-------

        private void DrawInspector(Rect rect) {
            EditorGUI.DrawRect(rect, new Color(0.2f, 0.2f, 0.2f));
            EditorGUI.DrawRect(new Rect(rect.x, rect.y, 1f, rect.height), new Color(0f, 0f, 0f, 0.5f));

            GUILayout.BeginArea(new Rect(rect.x + 8f, rect.y + 6f, rect.width - 14f, rect.height - 10f));
            m_inspectorScroll = GUILayout.BeginScrollView(m_inspectorScroll);

            BTNode selected = m_asset.FindNode(m_selectedGuid);
            if (selected != null) DrawNodeInspector(selected);
            else DrawTreeInspector();

            GUILayout.EndScrollView();
            GUILayout.EndArea();
        }

        private void DrawNodeInspector(BTNode n) {
            int index = m_asset.nodes.IndexOf(n);
            BTNodeInfoAttribute info = NodeTypes.FirstOrDefault(p => p.Key == n.GetType()).Value;

            Rect header = GUILayoutUtility.GetRect(10f, 24f);
            EditorGUI.DrawRect(header, AIStyles.KindColor(n.Kind));
            GUI.Label(new Rect(header.x + 6f, header.y + 3f, header.width, 20f), n.DisplayName, s_titleStyle);

            GUILayout.Label($"{n.Kind}  •  {n.DefaultName}", EditorStyles.miniLabel);
            if (info != null && !string.IsNullOrEmpty(info.description))
                EditorGUILayout.HelpBox(info.description, MessageType.None);

            string warning = Validate(n);
            if (warning != null) EditorGUILayout.HelpBox(warning, MessageType.Warning);

            GUILayout.Space(4f);
            EditorGUILayout.LabelField("Parameters", EditorStyles.boldLabel);
            if (index >= 0) {
                SerializedProperty prop = m_so.FindProperty("nodes").GetArrayElementAtIndex(index);
                SerializedProperty it = prop.Copy();
                SerializedProperty end = prop.GetEndProperty();
                bool enter = true;
                EditorGUIUtility.labelWidth = 110f;
                while (it.NextVisible(enter) && !SerializedProperty.EqualContents(it, end)) {
                    enter = false;
                    EditorGUILayout.PropertyField(it, true);
                }
                if (n is RunSubtree subtreeNode) SubtreeOverridesGUI.Draw(subtreeNode, prop);
                EditorGUIUtility.labelWidth = 0f;
            }
            if (Application.isPlaying) EditorGUILayout.HelpBox("Play Mode: parameter changes are pushed to running agents instantly.", MessageType.Info);

            GUILayout.Space(6f);
            EditorGUILayout.LabelField("Debugging", EditorStyles.boldLabel);
            bool bp = EditorGUILayout.Toggle(new GUIContent("Breakpoint", "Pause the game when an agent enters this node"), n.breakpoint);
            if (bp != n.breakpoint) ToggleBreakpoint(n);

            if (TryGetNodeState(n, out NodeState state, out bool visited)) {
                Color prev = GUI.color;
                GUI.color = visited ? AIStyles.StateColor(state) : AIStyles.Idle;
                EditorGUILayout.LabelField("Live state", visited ? state.ToString() : $"Not ticked (last: {state})", EditorStyles.boldLabel);
                GUI.color = prev;

                BTNode live = m_liveIndex.TryGetValue(n.guid, out int liveIdx) ? m_liveAgent.Runner.Nodes[liveIdx] : null;
                if (live != null && live.IsStarted && !AIDebugContext.IsScrubbing)
                    EditorGUILayout.LabelField("Running for", $"{Time.time - live.startTime:0.0}s");
                string details = live != null ? live.LiveDetails : null;
                if (!string.IsNullOrEmpty(details)) EditorGUILayout.HelpBox(details, MessageType.None);
            }

            if (n is RunSubtree run) {
                GUILayout.Space(4f);
                using (new EditorGUI.DisabledScope(run.subtree == null)) {
                    if (GUILayout.Button(new GUIContent("Open Subtree", "Edit the subtree. Changes apply to every tree that runs it."))) SetAsset(run.subtree);
                }
            }

            GUILayout.Space(6f);
            using (new GUILayout.HorizontalScope()) {
                using (new EditorGUI.DisabledScope(n.guid == m_asset.rootGuid)) {
                    if (GUILayout.Button("Set as Root")) SetRoot(n);
                }
                if (GUILayout.Button("Delete")) DeleteNode(n);
            }
        }

        private void DrawTreeInspector() {
            EditorGUILayout.LabelField(m_asset.name, EditorStyles.boldLabel);
            EditorGUILayout.PropertyField(m_so.FindProperty("description"));

            int nodeCount = m_asset.nodes.Count(n => n != null);
            int warnings = m_asset.nodes.Count(n => n != null && Validate(n) != null);
            EditorGUILayout.LabelField("Nodes", nodeCount.ToString());
            if (warnings > 0) EditorGUILayout.HelpBox($"{warnings} node(s) have problems. Look for the warning icons on the graph.", MessageType.Warning);
            else if (nodeCount > 0) EditorGUILayout.HelpBox("Tree is valid.", MessageType.Info);

            GUILayout.Space(8f);
            EditorGUILayout.LabelField("Node Palette", EditorStyles.boldLabel);
            GUILayout.Label("Click to add at the centre of the view", EditorStyles.miniLabel);

            string lastGroup = null;
            foreach (var pair in NodeTypes) {
                string path = pair.Value.menuPath;
                int slash = path.IndexOf('/');
                string group = slash > 0 ? path.Substring(0, slash) : "Other";
                string label = slash > 0 ? path.Substring(slash + 1) : path;

                if (group != lastGroup) {
                    GUILayout.Space(4f);
                    GUILayout.Label(group, EditorStyles.miniBoldLabel);
                    lastGroup = group;
                }

                Rect r = GUILayoutUtility.GetRect(new GUIContent(label), EditorStyles.miniButton);
                BTNode sample = (BTNode)Activator.CreateInstance(pair.Key);
                EditorGUI.DrawRect(new Rect(r.x, r.y + 2f, 3f, r.height - 4f), AIStyles.KindColor(sample.Kind));
                if (GUI.Button(new Rect(r.x + 5f, r.y, r.width - 5f, r.height), new GUIContent(label, pair.Value.description), EditorStyles.miniButton)) {
                    Vector2 centre = ScreenToCanvas(m_canvasRect.size * 0.5f) - new Vector2(NodeWidth, NodeHeight) * 0.5f;
                    CreateNode(pair.Key, centre, null);
                }
            }

            GUILayout.Space(10f);
            EditorGUILayout.LabelField("Legend", EditorStyles.boldLabel);
            DrawLegendRow(AIStyles.Composite, "Composite - controls flow of children");
            DrawLegendRow(AIStyles.Decorator, "Decorator - modifies one child");
            DrawLegendRow(AIStyles.Condition, "Condition - true / false check");
            DrawLegendRow(AIStyles.Action, "Action - does something");
            GUILayout.Space(4f);
            DrawLegendRow(AIStyles.Running, "Outline: Running (live)");
            DrawLegendRow(AIStyles.Success, "Outline: Success (live)");
            DrawLegendRow(AIStyles.Failure, "Outline: Failure (live)");
        }

        private static void DrawLegendRow(Color color, string text) {
            Rect r = GUILayoutUtility.GetRect(10f, 16f);
            EditorGUI.DrawRect(new Rect(r.x, r.y + 3f, 10f, 10f), color);
            GUI.Label(new Rect(r.x + 16f, r.y, r.width - 16f, r.height), text, EditorStyles.miniLabel);
        }


        // --------HELPERS-------

        private string Validate(BTNode n) {
            if (n is RunSubtree run) {
                if (run.subtree == null) return "No subtree set - it will always fail. Pick a Behavior Tree asset.";
                if (run.subtree.Root == null) return $"\"{run.subtree.name}\" has no root node - it will always fail.";
                if (run.subtree == m_asset || run.subtree.RunsSubtree(m_asset)) return $"\"{run.subtree.name}\" leads back to this tree - it would run forever, so it's skipped.";
                if (n.guid != m_asset.rootGuid && !m_reachable.Contains(n.guid)) return "Not connected to the root - this node will never run.";
                return null;
            }
            if (n.Kind == BTNodeKind.Composite && n.childGuids.Count == 0) return "Composite has no children - it will always fail.";
            if (n.Kind == BTNodeKind.Decorator && n.childGuids.Count != 1) return "Decorator needs exactly one child.";
            if (n.guid != m_asset.rootGuid && !m_reachable.Contains(n.guid)) return "Not connected to the root - this node will never run.";
            if (n is UtilitySelector) {
                foreach (string childGuid in n.childGuids) {
                    BTNode child = m_asset.FindNode(childGuid);
                    if (child != null && !(child is IUtilityScorer))
                        return $"\"{child.DisplayName}\" has no Utility Score on top, so it scores 0 and is never picked.";
                }
            }
            return null;
        }

        //The selected live agent's copy of this node, while playing (not while scrubbing the timeline)
        private BTNode LiveNode(BTNode n) {
            if (m_liveAgent == null || m_liveAgent.Runner == null || AIDebugContext.IsScrubbing) return null;
            return m_liveIndex.TryGetValue(n.guid, out int idx) && idx < m_liveAgent.Runner.Nodes.Count ? m_liveAgent.Runner.Nodes[idx] : null;
        }

        private bool TryGetNodeState(BTNode n, out NodeState state, out bool visited) {
            state = NodeState.Inactive;
            visited = false;
            if (m_liveAgent == null || m_liveAgent.Runner == null) return false;
            if (!m_liveIndex.TryGetValue(n.guid, out int idx)) return false;

            AITraceFrame frame = m_liveAgent == AIDebugContext.SelectedAgent ? AIDebugContext.CurrentFrame : null;
            if (frame != null) {
                if (frame.nodeStates == null || idx >= frame.nodeStates.Length) return false;
                state = AIDebugTrace.DecodeState(frame.nodeStates[idx]);
                visited = AIDebugTrace.DecodeVisited(frame.nodeStates[idx]);
                return true;
            }

            BTNode live = m_liveAgent.Runner.Nodes[idx];
            state = live.state;
            visited = m_liveAgent.Runner.WasVisitedThisTick(live);
            return true;
        }

        //Screen = canvas * zoom + pan. Node positions are stored in canvas units.
        private Vector2 ScreenToCanvas(Vector2 screen) => (screen - m_pan) / m_zoom;

        private Rect NodeRect(BTNode n) => new Rect(n.position * m_zoom + m_pan, new Vector2(NodeWidth, NodeHeight) * m_zoom);
        private Vector2 InPort(BTNode n) { Rect r = NodeRect(n); return new Vector2(r.center.x, r.y); }
        private Vector2 OutPort(BTNode n) { Rect r = NodeRect(n); return new Vector2(r.center.x, r.yMax); }

        private Rect InPortRect(BTNode n) {
            Vector2 p = InPort(n);
            float s = PortSize * m_zoom;
            return new Rect(p.x - s, p.y - s * 0.5f, s * 2f, s * 0.5f);
        }

        private Rect OutPortRect(BTNode n) {
            Vector2 p = OutPort(n);
            float s = PortSize * m_zoom;
            return new Rect(p.x - s, p.y, s * 2f, s * 0.6f);
        }

        private BTNode NodeAt(Vector2 p) {
            for (int i = m_asset.nodes.Count - 1; i >= 0; i--) {
                BTNode n = m_asset.nodes[i];
                if (n != null && NodeRect(n).Contains(p)) return n;
            }
            return null;
        }

        private BTNode OutPortAt(Vector2 p) {
            for (int i = m_asset.nodes.Count - 1; i >= 0; i--) {
                BTNode n = m_asset.nodes[i];
                if (n == null || n.MaxChildren <= 0) continue;
                Rect r = OutPortRect(n);
                if (new Rect(r.x - 4f, r.y - 4f, r.width + 8f, r.height + 8f).Contains(p)) return n;
            }
            return null;
        }

        private BTNode InPortAt(Vector2 p) {
            for (int i = m_asset.nodes.Count - 1; i >= 0; i--) {
                BTNode n = m_asset.nodes[i];
                if (n == null) continue;
                Rect r = InPortRect(n);
                if (new Rect(r.x - 4f, r.y - 4f, r.width + 8f, r.height + 8f).Contains(p)) return n;
            }
            return null;
        }

        private static void InitStyles() {
            if (s_titleStyle != null) return;

            s_titleStyle = new GUIStyle(EditorStyles.boldLabel) { normal = { textColor = Color.white }, clipping = TextClipping.Clip };
            s_subStyle = new GUIStyle(EditorStyles.miniLabel) { normal = { textColor = new Color(0.65f, 0.65f, 0.65f) } };
            s_summaryStyle = new GUIStyle(EditorStyles.label) { normal = { textColor = new Color(0.9f, 0.9f, 0.9f) }, fontSize = 11, clipping = TextClipping.Clip };
            s_commentStyle = new GUIStyle(EditorStyles.wordWrappedMiniLabel) { fontStyle = FontStyle.Italic, normal = { textColor = new Color(0.6f, 0.75f, 0.6f) } };
            s_badgeStyle = new GUIStyle(EditorStyles.miniBoldLabel) { alignment = TextAnchor.MiddleCenter, normal = { textColor = Color.black } };
            s_stateStyle = new GUIStyle(EditorStyles.miniBoldLabel) { alignment = TextAnchor.MiddleRight, normal = { textColor = Color.white } };
            s_orderStyle = new GUIStyle(EditorStyles.miniBoldLabel) { normal = { textColor = new Color(0.8f, 0.8f, 0.8f) } };
        }

        private void UpdateZoomStyles() {
            if (Mathf.Approximately(m_styleZoom, m_zoom) && m_zTitle != null) return;
            m_styleZoom = m_zoom;

            m_zTitle = Scaled(s_titleStyle, 12);
            m_zSub = Scaled(s_subStyle, 10);
            m_zSummary = Scaled(s_summaryStyle, 11);
            m_zComment = Scaled(s_commentStyle, 10);
            m_zBadge = Scaled(s_badgeStyle, 10);
            m_zState = Scaled(s_stateStyle, 10);
            m_zOrder = Scaled(s_orderStyle, 10);
        }

        private GUIStyle Scaled(GUIStyle source, int baseFontSize) {
            RectOffset p = source.padding;
            return new GUIStyle(source) {
                fontSize = Mathf.Max(1, Mathf.RoundToInt(baseFontSize * m_zoom)),
                padding = new RectOffset(Mathf.RoundToInt(p.left * m_zoom), Mathf.RoundToInt(p.right * m_zoom),
                                         Mathf.RoundToInt(p.top * m_zoom), Mathf.RoundToInt(p.bottom * m_zoom))
            };
        }
    }
}
