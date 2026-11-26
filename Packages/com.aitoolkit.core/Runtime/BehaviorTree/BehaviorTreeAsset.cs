using System;
using System.Collections.Generic;
using UnityEngine;

namespace AIToolkit {

    //The authored tree. Edited visually in Tools > AI Toolkit > Behavior Editor.
    //At runtime every AIAgent clones it, so agents never share node state.
    [CreateAssetMenu(menuName = "AI Toolkit/Behavior Tree", fileName = "NewBehaviorTree")]
    public class BehaviorTreeAsset : ScriptableObject {
        [SerializeReference] public List<BTNode> nodes = new List<BTNode>();
        public string rootGuid;
        [TextArea(2, 5)] public string description;

        public BTNode Root => FindNode(rootGuid);

        public BTNode FindNode(string guid) {
            if (string.IsNullOrEmpty(guid)) return null;
            for (int i = 0; i < nodes.Count; i++) {
                if (nodes[i] != null && nodes[i].guid == guid) return nodes[i];
            }
            return null;
        }

        public BTNode FindParent(BTNode child) {
            if (child == null) return null;
            for (int i = 0; i < nodes.Count; i++) {
                if (nodes[i] != null && nodes[i].childGuids.Contains(child.guid)) return nodes[i];
            }
            return null;
        }

        public BTNode AddNode(Type type, Vector2 position) {
            var node = (BTNode)Activator.CreateInstance(type);
            node.guid = Guid.NewGuid().ToString("N");
            node.position = position;
            nodes.Add(node);

            if (Root == null) rootGuid = node.guid;
            return node;
        }

        public void RemoveNode(BTNode node) {
            Disconnect(node);
            nodes.Remove(node);
            if (rootGuid == node.guid) rootGuid = null;
        }

        public bool CanConnect(BTNode parent, BTNode child) {
            if (parent == null || child == null || parent == child) return false;
            if (parent.MaxChildren <= 0) return false;
            if (child.guid == rootGuid) return false;
            //Prevent cycles: the child must not already be above the parent
            return !IsAncestor(child, parent);
        }

        public void Connect(BTNode parent, BTNode child) {
            if (!CanConnect(parent, child)) return;

            Disconnect(child);
            //Decorators hold a single child, so replace instead of append
            if (parent.childGuids.Count >= parent.MaxChildren) parent.childGuids.Clear();
            parent.childGuids.Add(child.guid);
            SortChildren(parent);
        }

        public void Disconnect(BTNode child) {
            for (int i = 0; i < nodes.Count; i++) nodes[i]?.childGuids.Remove(child.guid);
        }

        //Child execution order follows left-to-right position in the editor
        public void SortChildren(BTNode parent) {
            parent.childGuids.Sort((a, b) => {
                BTNode na = FindNode(a), nb = FindNode(b);
                float xa = na != null ? na.position.x : 0f;
                float xb = nb != null ? nb.position.x : 0f;
                return xa.CompareTo(xb);
            });
        }

        public void SortAllChildren() {
            for (int i = 0; i < nodes.Count; i++) {
                if (nodes[i] != null) SortChildren(nodes[i]);
            }
        }

        //This tree's nodes, then those of every subtree it runs through Run Subtree nodes (each asset once)
        public IEnumerable<BTNode> NodesWithSubtrees() {
            var seen = new HashSet<BehaviorTreeAsset> { this };
            var pending = new Queue<BehaviorTreeAsset>();
            pending.Enqueue(this);
            while (pending.Count > 0) {
                BehaviorTreeAsset asset = pending.Dequeue();
                foreach (BTNode n in asset.nodes) {
                    if (n == null) continue;
                    yield return n;
                    if (n is RunSubtree run && run.subtree != null && seen.Add(run.subtree)) pending.Enqueue(run.subtree);
                }
            }
        }

        //True if this tree runs `asset` as a subtree, directly or through other subtrees
        public bool RunsSubtree(BehaviorTreeAsset asset) {
            foreach (BTNode n in NodesWithSubtrees()) {
                if (n is RunSubtree run && run.subtree == asset) return true;
            }
            return false;
        }

        public bool IsAncestor(BTNode possibleAncestor, BTNode node) {
            BTNode p = FindParent(node);
            int guard = nodes.Count;
            while (p != null && guard-- > 0) {
                if (p == possibleAncestor) return true;
                p = FindParent(p);
            }
            return false;
        }
    }
}
