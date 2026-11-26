using System;
using UnityEngine;

namespace AIToolkit {

    [Serializable]
    [BTNodeInfo("Composite/Selector", "Priority list. Tries children left to right every tick and stops at the first one that does not fail. Higher (left) branches interrupt lower ones.")]
    public class Selector : CompositeNode {
        protected override NodeState OnUpdate() {
            for (int i = 0; i < children.Count; i++) {
                NodeState s = children[i].Tick();
                if (s != NodeState.Failure) {
                    //Anything to the right that was still running loses priority
                    AbortFrom(i + 1);
                    return s;
                }
            }
            return NodeState.Failure;
        }
    }

    [Serializable]
    [BTNodeInfo("Composite/Sequence", "Runs children left to right and fails as soon as one fails. Remembers the running child, but keeps re-checking the Condition children before it so they act as guards. Resume After Interrupt: carries on from the same child after a higher branch interrupts it.")]
    public class Sequence : CompositeNode {
        [Tooltip("Re-evaluate Condition children that already passed every tick. If one now fails, the running child is aborted.")]
        public bool recheckConditions = true;

        [Tooltip("When a higher priority branch interrupts it, carry on from the child it was on next time instead of starting over " +
                 "(e.g. a lap or route that shouldn't restart after a fight). Once it finishes, the next run starts from the first child.")]
        public bool resumeAfterInterrupt = false;

        [NonSerialized] private int m_current;
        //Interrupted while running (not finished), so the next start can resume at m_current
        [NonSerialized] private bool m_interrupted;

        public override string Summary => resumeAfterInterrupt ? "Resumes after interrupt" : "";

        protected override void OnStart() {
            if (!resumeAfterInterrupt || !m_interrupted || m_current >= children.Count) m_current = 0;
            m_interrupted = false;
        }

        protected override NodeState OnUpdate() {
            NodeState result = Run();
            //Still running: an abort from here on leaves it part-way through. Finished: nothing to resume.
            m_interrupted = result == NodeState.Running;
            return result;
        }

        private NodeState Run() {
            if (recheckConditions) {
                for (int i = 0; i < m_current; i++) {
                    if (children[i].Kind != BTNodeKind.Condition) continue;
                    if (children[i].Tick() == NodeState.Failure) {
                        AbortFrom(i + 1);
                        return NodeState.Failure;
                    }
                }
            }

            for (; m_current < children.Count; m_current++) {
                NodeState s = children[m_current].Tick();
                if (s != NodeState.Success) return s;
            }
            return NodeState.Success;
        }
    }

    [Serializable]
    [BTNodeInfo("Composite/Parallel", "Runs all children at the same time. Fails if any child fails.")]
    public class Parallel : CompositeNode {
        public enum Policy { SucceedWhenAll, SucceedWhenAny }

        public Policy successPolicy = Policy.SucceedWhenAll;

        [NonSerialized] private NodeState[] m_results;

        public override string Summary => successPolicy == Policy.SucceedWhenAll ? "Succeed when all" : "Succeed when any";

        protected override void OnStart() {
            if (m_results == null || m_results.Length != children.Count) m_results = new NodeState[children.Count];
            for (int i = 0; i < m_results.Length; i++) m_results[i] = NodeState.Running;
        }

        protected override NodeState OnUpdate() {
            int succeeded = 0;
            for (int i = 0; i < children.Count; i++) {
                if (m_results[i] == NodeState.Running) m_results[i] = children[i].Tick();

                if (m_results[i] == NodeState.Failure) {
                    AbortFrom(0);
                    return NodeState.Failure;
                }
                if (m_results[i] == NodeState.Success) {
                    succeeded++;
                    if (successPolicy == Policy.SucceedWhenAny) {
                        AbortFrom(0);
                        return NodeState.Success;
                    }
                }
            }
            return succeeded == children.Count ? NodeState.Success : NodeState.Running;
        }
    }
}
