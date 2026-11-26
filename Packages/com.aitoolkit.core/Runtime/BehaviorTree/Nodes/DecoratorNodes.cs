using System;
using UnityEngine;

namespace AIToolkit {

    [Serializable]
    [BTNodeInfo("Decorator/Inverter", "Flips Success and Failure of its child.")]
    public class Inverter : DecoratorNode {
        protected override NodeState OnUpdate() {
            if (Child == null) return NodeState.Failure;
            switch (Child.Tick()) {
                case NodeState.Success: return NodeState.Failure;
                case NodeState.Failure: return NodeState.Success;
                default: return NodeState.Running;
            }
        }
    }

    [Serializable]
    [BTNodeInfo("Decorator/Always Succeed", "Reports Success even if its child fails.")]
    public class AlwaysSucceed : DecoratorNode {
        protected override NodeState OnUpdate() {
            if (Child == null) return NodeState.Success;
            return Child.Tick() == NodeState.Running ? NodeState.Running : NodeState.Success;
        }
    }

    [Serializable]
    [BTNodeInfo("Decorator/Repeat", "Re-runs its child. Set count to -1 to repeat forever.")]
    public class Repeat : DecoratorNode {
        public int count = -1;
        public bool stopOnFailure = true;

        [NonSerialized] private int m_done;

        public override string Summary => count < 0 ? "Forever" : $"{count} times";

        protected override void OnStart() {
            m_done = 0;
        }

        protected override NodeState OnUpdate() {
            if (Child == null) return NodeState.Failure;

            NodeState s = Child.Tick();
            if (s == NodeState.Running) return NodeState.Running;
            if (s == NodeState.Failure && stopOnFailure) return NodeState.Failure;

            m_done++;
            if (count >= 0 && m_done >= count) return NodeState.Success;
            return NodeState.Running;
        }
    }

    [Serializable]
    [BTNodeInfo("Decorator/Cooldown", "After its child finishes, fails instantly until the cooldown has elapsed.")]
    public class Cooldown : DecoratorNode {
        public float seconds = 2f;

        [NonSerialized] private float m_readyTime;

        public override string Summary => $"{seconds:0.##}s cooldown";

        protected override NodeState OnUpdate() {
            if (Child == null || Time.time < m_readyTime) return NodeState.Failure;

            NodeState s = Child.Tick();
            if (s != NodeState.Running) m_readyTime = Time.time + seconds;
            return s;
        }
    }

    [Serializable]
    [BTNodeInfo("Decorator/Time Limit", "Fails its child if it keeps running longer than the limit.")]
    public class TimeLimit : DecoratorNode {
        public float seconds = 5f;

        public override string Summary => $"Max {seconds:0.##}s";

        protected override NodeState OnUpdate() {
            if (Child == null) return NodeState.Failure;

            if (Time.time - startTime > seconds) {
                Child.Abort();
                return NodeState.Failure;
            }
            return Child.Tick();
        }
    }
}
