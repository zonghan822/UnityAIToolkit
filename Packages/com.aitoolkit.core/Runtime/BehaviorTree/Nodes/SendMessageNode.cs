using System;
using UnityEngine;

namespace AIToolkit {

    //For game actions that have no node of their own: sends a message to the agent's own scripts, the way Attack
    //Target sends OnAIAttack, then keeps running for a while (e.g. while a reload plays). The receiving method can
    //take the AIAgent as its parameter, or nothing.
    [Serializable]
    [BTNodeInfo("Action/Send Message", "Sends a message to this agent's own scripts (e.g. OnAIReload, received as a method with that name), " +
                                       "then keeps running for Duration seconds, e.g. while a reload plays. Succeeds after that.")]
    public class SendAIMessage : ActionNode {
        [Tooltip("The method to call on the agent's scripts, e.g. OnAIReload")]
        public string message = "OnAIReload";
        [Tooltip("Seconds to keep running after sending it (0: succeed straight away)")]
        [Min(0f)] public float duration = 0f;

        public override string DefaultName => "Send Message";
        public override string Summary => string.IsNullOrEmpty(message) ? "No message set"
            : duration > 0f ? $"{message}, then {duration:0.##}s" : message;

        protected override void OnStart() {
            if (!string.IsNullOrEmpty(message)) Agent.SendMessage(message, Agent, SendMessageOptions.DontRequireReceiver);
        }

        protected override NodeState OnUpdate() {
            return Time.time - startTime >= duration ? NodeState.Success : NodeState.Running;
        }
    }
}
