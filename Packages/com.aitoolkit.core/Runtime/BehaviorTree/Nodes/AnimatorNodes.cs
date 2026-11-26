using System;
using UnityEngine;

namespace AIToolkit {

    //Sets a parameter on the agent's Animator (its AI Agent's Animator, else the one on the agent or its children),
    //for animations the tree decides on: a hop, a taunt, a roar before a charge. All of them succeed straight away;
    //put a Wait after one to let the animation play before moving on. A parameter the controller doesn't have is
    //skipped (the node still succeeds), so one tree can be shared by enemies with different Animators.
    [Serializable]
    public abstract class AnimatorParameterNode : ActionNode {
        [NonSerialized] private Animator m_animator;
        [NonSerialized] private string m_lookedUp;     //the parameter name m_hash was found for
        [NonSerialized] private int m_hash;            //0: the controller has no such parameter

        protected abstract string Parameter { get; }
        protected abstract AnimatorControllerParameterType ParameterType { get; }
        protected abstract void Apply(Animator animator, int hash);

        protected override NodeState OnUpdate() {
            if (m_animator == null) {
                m_animator = Agent.animator != null ? Agent.animator : Agent.GetComponentInChildren<Animator>();
                m_lookedUp = null;
            }
            if (m_animator == null || !m_animator.isActiveAndEnabled || string.IsNullOrEmpty(Parameter)) return NodeState.Success;

            //Looked up once per name (live tuning may change it)
            if (m_lookedUp != Parameter) {
                m_lookedUp = Parameter;
                m_hash = 0;
                foreach (AnimatorControllerParameter p in m_animator.parameters) {
                    if (p.name == Parameter && p.type == ParameterType) m_hash = p.nameHash;
                }
            }
            if (m_hash != 0) Apply(m_animator, m_hash);
            return NodeState.Success;
        }
    }

    [Serializable]
    [BTNodeInfo("Animator/Set Trigger", "Fires a trigger on the agent's Animator, e.g. Jump, Taunt or Roar, and succeeds straight away. Skipped if the Animator has no such trigger.")]
    public class SetAnimatorTrigger : AnimatorParameterNode {
        [Tooltip("The trigger to fire")]
        [AnimatorParameter(AnimatorControllerParameterType.Trigger, "")]
        public string parameter = "";

        public override string Summary => string.IsNullOrEmpty(parameter) ? "No trigger set" : parameter;
        protected override string Parameter => parameter;
        protected override AnimatorControllerParameterType ParameterType => AnimatorControllerParameterType.Trigger;
        protected override void Apply(Animator animator, int hash) => animator.SetTrigger(hash);
    }

    [Serializable]
    [BTNodeInfo("Animator/Set Bool", "Sets a bool on the agent's Animator, e.g. Crouching or Alert, and succeeds straight away. Skipped if the Animator has no such bool.")]
    public class SetAnimatorBool : AnimatorParameterNode {
        [Tooltip("The bool to set")]
        [AnimatorParameter(AnimatorControllerParameterType.Bool, "")]
        public string parameter = "";
        public bool value = true;

        public override string Summary => string.IsNullOrEmpty(parameter) ? "No bool set" : $"{parameter} = {value}";
        protected override string Parameter => parameter;
        protected override AnimatorControllerParameterType ParameterType => AnimatorControllerParameterType.Bool;
        protected override void Apply(Animator animator, int hash) => animator.SetBool(hash, value);
    }

    [Serializable]
    [BTNodeInfo("Animator/Set Float", "Sets a float on the agent's Animator, e.g. an aim blend or a mood value, and succeeds straight away. Skipped if the Animator has no such float.")]
    public class SetAnimatorFloat : AnimatorParameterNode {
        [Tooltip("The float to set")]
        [AnimatorParameter(AnimatorControllerParameterType.Float, "")]
        public string parameter = "";
        public float value = 1f;

        public override string Summary => string.IsNullOrEmpty(parameter) ? "No float set" : $"{parameter} = {value:0.##}";
        protected override string Parameter => parameter;
        protected override AnimatorControllerParameterType ParameterType => AnimatorControllerParameterType.Float;
        protected override void Apply(Animator animator, int hash) => animator.SetFloat(hash, value);
    }
}
