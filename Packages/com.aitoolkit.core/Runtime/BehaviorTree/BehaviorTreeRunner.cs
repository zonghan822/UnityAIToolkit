using System;
using System.Collections.Generic;
using UnityEngine;
using Object = UnityEngine.Object;

namespace AIToolkit {

    //A live, per-agent copy of a BehaviorTreeAsset.
    public class BehaviorTreeRunner {
        // --------VARIABLES AND DECLARATIONS---------

        public static event Action<BehaviorTreeRunner, BTNode> BreakpointHit;

        public readonly BehaviorTreeAsset Source;
        public readonly List<BTNode> Nodes;
        public readonly BTNode Root;
        public readonly AIAgent Agent;
        public readonly Blackboard Blackboard;
        public AIDebugTrace Trace;

        public int TickCount { get; private set; }
        public NodeState LastResult { get; private set; }

        //Deepest action touched this tick, and the root child it lives under
        public ActionNode ActiveAction { get; private set; }
        public BTNode ActiveBranch { get; private set; }

        private readonly BehaviorTreeAsset m_clone;
        private ActionNode m_tickAction;

        //Run Subtree: the copies made for this agent, and the subtree assets this tree runs
        private const int MaxSubtreeDepth = 8;
        private readonly List<BehaviorTreeAsset> m_subtreeClones = new List<BehaviorTreeAsset>();
        private readonly HashSet<BehaviorTreeAsset> m_subtrees = new HashSet<BehaviorTreeAsset>();
        //Each Run Subtree node's copies of its subtree's nodes, and the other way round
        private readonly Dictionary<RunSubtree, List<BTNode>> m_copiesByRun = new Dictionary<RunSubtree, List<BTNode>>();
        private readonly Dictionary<BTNode, RunSubtree> m_runOf = new Dictionary<BTNode, RunSubtree>();


        // --------METHODS-------

        public BehaviorTreeRunner(BehaviorTreeAsset source, AIAgent agent, Blackboard blackboard) {
            Source = source;
            Agent = agent;
            Blackboard = blackboard;

            m_clone = Object.Instantiate(source);
            m_clone.name = source.name + " (Runtime)";
            m_clone.hideFlags = HideFlags.HideAndDontSave;
            Nodes = m_clone.nodes;
            foreach (BTNode n in Nodes) {
                if (n == null) continue;
                n.sourceAsset = source;
                n.sourceGuid = n.guid;
            }
            ExpandSubtrees();

            var lookup = new Dictionary<string, BTNode>();
            for (int i = 0; i < Nodes.Count; i++) {
                BTNode n = Nodes[i];
                if (n == null) continue;
                n.index = i;
                n.runner = this;
                lookup[n.guid] = n;
            }

            foreach (BTNode n in lookup.Values) {
                n.children.Clear();
                foreach (string childGuid in n.childGuids) {
                    if (lookup.TryGetValue(childGuid, out BTNode child)) {
                        n.children.Add(child);
                        child.parent = n;
                    }
                }
            }

            lookup.TryGetValue(m_clone.rootGuid ?? "", out Root);
        }

        public NodeState Tick() {
            TickCount++;
            m_tickAction = null;

            LastResult = Root != null ? Root.Tick() : NodeState.Failure;

            ActiveAction = m_tickAction;
            ActiveBranch = BranchOf(ActiveAction);
            return LastResult;
        }

        public void Dispose() {
            Root?.Abort();
            if (m_clone != null) Object.Destroy(m_clone);
            foreach (BehaviorTreeAsset copy in m_subtreeClones) {
                if (copy != null) Object.Destroy(copy);
            }
            m_subtreeClones.Clear();
        }

        public BTNode FindByGuid(string guid) {
            for (int i = 0; i < Nodes.Count; i++) {
                if (Nodes[i] != null && Nodes[i].guid == guid) return Nodes[i];
            }
            return null;
        }

        //True if this agent runs the asset, as its tree or through a Run Subtree node
        public bool Uses(BehaviorTreeAsset asset) => asset != null && (asset == Source || m_subtrees.Contains(asset));

        //This agent's copies of a node authored in `asset` (a subtree run in several places has several)
        public IEnumerable<BTNode> CopiesOf(BehaviorTreeAsset asset, string guid) {
            for (int i = 0; i < Nodes.Count; i++) {
                BTNode n = Nodes[i];
                if (n != null && n.sourceAsset == asset && n.sourceGuid == guid) yield return n;
            }
        }

        //Puts a copy of each Run Subtree node's subtree under it. Copies are added to Nodes, so subtrees that run
        //subtrees are expanded too. Their guids get the Run Subtree node's guid in front, so they stay unique.
        private void ExpandSubtrees() {
            //The assets above each nested Run Subtree node, to catch a subtree that ends up running itself
            var chains = new Dictionary<BTNode, List<BehaviorTreeAsset>>();

            for (int i = 0; i < Nodes.Count; i++) {
                if (!(Nodes[i] is RunSubtree run)) continue;
                run.childGuids.Clear();

                BehaviorTreeAsset subtree = run.subtree;
                if (subtree == null || subtree.Root == null) continue;

                if (!chains.TryGetValue(run, out List<BehaviorTreeAsset> chain)) chain = new List<BehaviorTreeAsset> { Source };
                if (chain.Contains(subtree) || chain.Count > MaxSubtreeDepth) {
                    Debug.LogError($"[AI Toolkit] {(Agent != null ? Agent.name : "Behavior tree")}: \"{run.sourceAsset.name}\" runs the subtree \"{subtree.name}\", which leads back to itself. Skipped.", Agent);
                    continue;
                }

                var copy = Object.Instantiate(subtree);
                copy.name = subtree.name + " (Runtime)";
                copy.hideFlags = HideFlags.HideAndDontSave;
                m_subtreeClones.Add(copy);
                m_subtrees.Add(subtree);

                string prefix = run.guid + "/";
                var inner = new List<BehaviorTreeAsset>(chain) { subtree };
                var copies = new List<BTNode>();
                foreach (BTNode n in copy.nodes) {
                    if (n == null) continue;
                    //Instantiate points a subtree that runs itself at the copy; point it back at the asset so the cycle check sees it
                    if (n is RunSubtree selfRun && selfRun.subtree == copy) selfRun.subtree = subtree;
                    n.sourceAsset = subtree;
                    n.sourceGuid = n.guid;
                    n.guid = prefix + n.guid;
                    for (int c = 0; c < n.childGuids.Count; c++) n.childGuids[c] = prefix + n.childGuids[c];
                    Nodes.Add(n);
                    copies.Add(n);
                    m_runOf[n] = run;
                    if (n is RunSubtree) chains[n] = inner;
                }
                run.childGuids.Add(prefix + copy.rootGuid);
                m_copiesByRun[run] = copies;
                run.ApplyOverrides(copies);
            }
        }

        //The Run Subtree node a node was copied in by; null for the tree's own nodes
        public RunSubtree RunOf(BTNode node) => node != null && m_runOf.TryGetValue(node, out RunSubtree run) ? run : null;

        //Live tuning: sets a Run Subtree node's copies back to the subtree's values, then applies its overrides again
        public void RefreshSubtree(RunSubtree run) {
            if (run == null || run.subtree == null || !m_copiesByRun.TryGetValue(run, out List<BTNode> copies)) return;
            foreach (BTNode copy in copies) {
                BTNode source = run.subtree.FindNode(copy.sourceGuid);
                if (source == null || source.GetType() != copy.GetType()) continue;
                string guid = copy.guid;
                List<string> children = copy.childGuids;
                JsonUtility.FromJsonOverwrite(JsonUtility.ToJson(source), copy);
                copy.guid = guid;
                copy.childGuids = children;
            }
            run.ApplyOverrides(copies);
        }

        public BTNode BranchOf(BTNode node) {
            if (node == null) return null;
            while (node.parent != null && node.parent != Root) node = node.parent;
            return node;
        }

        public bool WasVisitedThisTick(BTNode node) => node.lastTick == TickCount;

        // --------CALLBACKS FROM NODES-------

        internal void ReportNode(BTNode node, NodeState result) {
            NodeState previous = node.state;
            bool continuing = node.lastTick == TickCount - 1 && previous == NodeState.Running;

            node.state = result;
            node.lastTick = TickCount;

            if (node.Kind == BTNodeKind.Action) {
                //Prefer a running action; otherwise the last one that finished this tick
                if (m_tickAction == null || m_tickAction.state != NodeState.Running || result == NodeState.Running)
                    m_tickAction = (ActionNode)node;

                if (Trace == null) return;
                if (!continuing && result == NodeState.Running)
                    Trace.AddEvent(AIEventType.Action, $"Start {node.DisplayName}", node.index);
                else if (result != NodeState.Running)
                    Trace.AddEvent(AIEventType.Action, $"{node.DisplayName} → {result}", node.index);
            }
            else if (node.Kind == BTNodeKind.Condition && Trace != null && previous != result && previous != NodeState.Inactive) {
                Trace.AddEvent(AIEventType.Condition, $"{node.DisplayName} is now {(result == NodeState.Success ? "TRUE" : "FALSE")}", node.index);
            }
        }

        internal void ReportAbort(BTNode node) {
            if (node.Kind == BTNodeKind.Action) Trace?.AddEvent(AIEventType.Abort, $"{node.DisplayName} interrupted", node.index);
            node.state = NodeState.Inactive;
        }

        internal void HitBreakpoint(BTNode node) {
            string msg = $"Breakpoint: {Agent.name} entered \"{node.DisplayName}\"";
            Trace?.AddEvent(AIEventType.Breakpoint, msg, node.index);
            Debug.Log($"[AI Debugger] {msg}", Agent);
            BreakpointHit?.Invoke(this, node);
            Debug.Break();
        }
    }
}
