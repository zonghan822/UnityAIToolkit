using System;
using AIToolkit.Common.Editor;
using UnityEditor;
using UnityEngine;

namespace AIToolkit.Editor {

    //Shared state between the AI Debugger, the Behavior Editor and the Scene view overlay:
    //which agent is being inspected, and whether we are looking at the past (scrubbing).
    [InitializeOnLoad]
    public static class AIDebugContext {
        public static event Action Changed;

        private static AIAgent s_agent;
        private static int s_scrubFrame = -1;

        static AIDebugContext() {
            Selection.selectionChanged += OnSelectionChanged;
            EditorApplication.playModeStateChanged += OnPlayModeChanged;
            BehaviorTreeRunner.BreakpointHit += OnBreakpointHit;
            //Scene view needs a nudge to redraw the ghost while the game is paused
            Changed += SceneView.RepaintAll;
        }

        public static AIAgent SelectedAgent {
            //A destroyed agent reads as null instead of leaking out
            get => s_agent != null ? s_agent : null;
            set {
                //ReferenceEquals, not Unity's ==. With domain reload off, a destroyed agent from the
                //previous mode can compare equal to its live replacement, which would block the swap
                if (ReferenceEquals(s_agent, value)) return;
                s_agent = value;
                s_scrubFrame = -1;
                Changed?.Invoke();
            }
        }

        //Index into SelectedAgent.Trace.Frames, or -1 when following live
        public static int ScrubFrame {
            get {
                if (s_agent == null || s_agent.Trace == null) return -1;
                return s_scrubFrame >= s_agent.Trace.Frames.Count ? s_agent.Trace.Frames.Count - 1 : s_scrubFrame;
            }
            set {
                if (s_scrubFrame == value) return;
                s_scrubFrame = value;
                Changed?.Invoke();
            }
        }

        public static bool IsScrubbing => ScrubFrame >= 0;

        public static AITraceFrame CurrentFrame => IsScrubbing ? s_agent.Trace.Frames[ScrubFrame] : null;

        public static void StopScrubbing() => ScrubFrame = -1;

        //Finds the agent whose tree should be shown live for this asset:
        //the selected agent if it runs this tree, otherwise the first one that does
        public static AIAgent FindLiveAgent(BehaviorTreeAsset asset) {
            if (!Application.isPlaying || asset == null) return null;
            if (s_agent != null && s_agent.Runner != null && s_agent.Runner.Uses(asset)) return s_agent;
            foreach (AIAgent a in AIAgent.All) {
                if (a != null && a.Runner != null && a.Runner.Uses(asset)) return a;
            }
            return null;
        }

        //Position of a root branch among the root's children, used to pick a stable colour
        public static int BranchSlot(BehaviorTreeRunner runner, int nodeIndex) {
            if (runner == null || runner.Root == null || nodeIndex < 0 || nodeIndex >= runner.Nodes.Count) return -1;
            return runner.Root.children.IndexOf(runner.Nodes[nodeIndex]);
        }

        //This project enters Play Mode without a domain reload, so statics survive the switch.
        //The agent selected in the previous mode is gone; drop it and re-resolve from the selection.
        private static void OnPlayModeChanged(PlayModeStateChange change) {
            s_scrubFrame = -1;
            if (change == PlayModeStateChange.EnteredPlayMode || change == PlayModeStateChange.EnteredEditMode) {
                s_agent = null;
                OnSelectionChanged();
            }
            Changed?.Invoke();
        }

        private static void OnSelectionChanged() {
            GameObject go = Selection.activeGameObject;
            AIAgent agent = go != null ? go.GetComponentInParent<AIAgent>() : null;
            if (agent != null) SelectedAgent = agent;
        }

        private static void OnBreakpointHit(BehaviorTreeRunner runner, BTNode node) {
            SelectedAgent = runner.Agent;
            Selection.activeGameObject = runner.Agent.gameObject;
            BehaviorEditorWindow window = BehaviorEditorWindow.Open(runner.Source);
            window.SelectNode(node.guid);
        }
    }

    internal static class AIStyles {
        public static readonly Color Composite = new Color(0.22f, 0.42f, 0.72f);
        public static readonly Color Decorator = new Color(0.52f, 0.34f, 0.74f);
        public static readonly Color Condition = new Color(0.78f, 0.58f, 0.14f);
        public static readonly Color Action = new Color(0.22f, 0.58f, 0.34f);

        public static readonly Color Running = new Color(1f, 0.8f, 0.2f);
        public static readonly Color Success = new Color(0.35f, 0.9f, 0.45f);
        public static readonly Color Failure = new Color(0.95f, 0.32f, 0.32f);
        public static readonly Color Idle = new Color(0.5f, 0.5f, 0.5f);

        public static Color KindColor(BTNodeKind kind) {
            switch (kind) {
                case BTNodeKind.Composite: return Composite;
                case BTNodeKind.Decorator: return Decorator;
                case BTNodeKind.Condition: return Condition;
                default: return Action;
            }
        }

        public static Color StateColor(NodeState state) {
            switch (state) {
                case NodeState.Running: return Running;
                case NodeState.Success: return Success;
                case NodeState.Failure: return Failure;
                default: return Idle;
            }
        }

        //Stable colour per root branch so the timeline reads like a legend
        public static Color BranchColor(int slot) => ToolGUI.CategoryColor(slot);

        public static Color EventColor(AIEventType type) {
            switch (type) {
                case AIEventType.Action: return Success;
                case AIEventType.Condition: return Condition;
                case AIEventType.Abort: return Failure;
                case AIEventType.Branch: return new Color(0.45f, 0.75f, 1f);
                case AIEventType.Blackboard: return new Color(0.75f, 0.6f, 1f);
                case AIEventType.Breakpoint: return Failure;
                default: return Color.white;
            }
        }
    }
}
