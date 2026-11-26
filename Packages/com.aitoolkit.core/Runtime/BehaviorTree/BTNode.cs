using System;
using System.Collections.Generic;
using System.Text;
using UnityEngine;

namespace AIToolkit {

    public enum NodeState : byte {
        Inactive = 0,
        Running = 1,
        Success = 2,
        Failure = 3
    }

    public enum BTNodeKind {
        Composite,
        Decorator,
        Condition,
        Action
    }

    //Tag a node class with this so it shows up in the Behavior Editor's "Add Node" menu.
    //Any new node a teammate writes appears automatically - no editor code needed.
    [AttributeUsage(AttributeTargets.Class, Inherited = false)]
    public class BTNodeInfoAttribute : Attribute {
        public readonly string menuPath;
        public readonly string description;

        public BTNodeInfoAttribute(string menuPath, string description = "") {
            this.menuPath = menuPath;
            this.description = description;
        }
    }

    [Serializable]
    public abstract class BTNode {
        // --------SERIALIZED (authoring data, edited by the Behavior Editor)---------

        [HideInInspector] public string guid;
        [HideInInspector] public Vector2 position;
        [HideInInspector] public List<string> childGuids = new List<string>();
        [HideInInspector] public bool breakpoint;

        [Tooltip("Optional display name. Leave empty to use the node type name.")]
        public string title;

        [Tooltip("Designer notes, shown in the Behavior Editor.")]
        [TextArea(1, 3)] public string comment;

        // --------RUNTIME (only valid on the per-agent clone)---------

        [NonSerialized] public List<BTNode> children = new List<BTNode>();
        [NonSerialized] public BTNode parent;
        [NonSerialized] public int index;
        [NonSerialized] public BehaviorTreeRunner runner;
        //The asset this node was authored in (the tree itself, or a subtree run by Run Subtree), and its guid there
        [NonSerialized] public BehaviorTreeAsset sourceAsset;
        [NonSerialized] public string sourceGuid;

        //Result of the most recent tick, and which tick that was
        [NonSerialized] public NodeState state = NodeState.Inactive;
        [NonSerialized] public int lastTick = -1;
        [NonSerialized] public float startTime;

        [NonSerialized] private bool m_started;

        public abstract BTNodeKind Kind { get; }

        public virtual int MaxChildren {
            get {
                switch (Kind) {
                    case BTNodeKind.Composite: return int.MaxValue;
                    case BTNodeKind.Decorator: return 1;
                    default: return 0;
                }
            }
        }

        public bool IsStarted => m_started;
        public string DisplayName => string.IsNullOrEmpty(title) ? DefaultName : title;
        public virtual string DefaultName => Nicify(GetType().Name);

        //One-line parameter summary drawn on the node body, e.g. "Wait 1.5s"
        public virtual string Summary => "";

        //Extra lines for the Behavior Editor's inspector while playing, e.g. a Utility Selector's scores. Null: none.
        public virtual string LiveDetails => null;

        protected AIAgent Agent => runner.Agent;
        protected Blackboard Blackboard => runner.Blackboard;


        // --------METHODS-------

        public NodeState Tick() {
            if (!m_started) {
                m_started = true;
                startTime = Time.time;
                if (breakpoint) runner.HitBreakpoint(this);
                OnStart();
            }

            NodeState result = OnUpdate();

            if (result != NodeState.Running) {
                OnStop();
                m_started = false;
            }

            runner.ReportNode(this, result);
            return result;
        }

        //Called when a higher priority branch interrupts this one while it is still running
        public void Abort() {
            if (!m_started) return;

            for (int i = 0; i < children.Count; i++) children[i].Abort();

            OnStop();
            m_started = false;
            runner.ReportAbort(this);
        }

        protected virtual void OnStart() { }
        protected abstract NodeState OnUpdate();
        protected virtual void OnStop() { }

        public static string Nicify(string typeName) {
            var sb = new StringBuilder(typeName.Length + 4);
            for (int i = 0; i < typeName.Length; i++) {
                char c = typeName[i];
                if (i > 0 && char.IsUpper(c) && !char.IsUpper(typeName[i - 1])) sb.Append(' ');
                sb.Append(c);
            }
            return sb.ToString();
        }
    }

    [Serializable]
    public abstract class CompositeNode : BTNode {
        public override BTNodeKind Kind => BTNodeKind.Composite;

        protected void AbortFrom(int firstIndex) {
            for (int i = firstIndex; i < children.Count; i++) children[i].Abort();
        }
    }

    [Serializable]
    public abstract class DecoratorNode : BTNode {
        public override BTNodeKind Kind => BTNodeKind.Decorator;
        protected BTNode Child => children.Count > 0 ? children[0] : null;
    }

    [Serializable]
    public abstract class ConditionNode : BTNode {
        public override BTNodeKind Kind => BTNodeKind.Condition;

        protected sealed override NodeState OnUpdate() {
            return Evaluate() ? NodeState.Success : NodeState.Failure;
        }

        protected abstract bool Evaluate();
    }

    [Serializable]
    public abstract class ActionNode : BTNode {
        public override BTNodeKind Kind => BTNodeKind.Action;
    }
}
