using System;
using UnityEngine;

namespace AIToolkit {

    //Reacting to being hit. Game code reports hits with AIAgent.NoticeHitFrom(direction); these nodes decide what to
    //do about them. The agent only knows the direction a hit came from, never where the attacker is.

    [Serializable]
    [BTNodeInfo("Condition/Was Hit Recently", "Succeeds if the agent was hit within the last Seconds (AIAgent.NoticeHitFrom).")]
    public class WasHitRecently : ConditionNode {
        [Min(0f)] public float seconds = 2f;

        public override string Summary => $"Within {seconds:0.##}s";

        protected override bool Evaluate() => Agent.SecondsSinceHit <= seconds;
    }

    [Serializable]
    [BTNodeInfo("Action/Face Hit Direction", "Stands still and turns toward the direction the last hit came from. " +
                                            "Succeeds once facing it (or after Timeout); fails if it wasn't hit within Max Age.")]
    public class FaceHitDirection : ActionNode {
        [Tooltip("Ignore hits older than this (seconds): fails instead")]
        [Min(0f)] public float maxAge = 3f;
        [Tooltip("Facing within this many degrees of the hit direction counts as done")]
        [Range(1f, 45f)] public float tolerance = 10f;
        [Tooltip("Give up turning after this many seconds (succeeds)")]
        [Min(0.1f)] public float timeout = 2f;

        public override string Summary => $"Hits under {maxAge:0.##}s old";

        public override string LiveDetails => Agent != null && Agent.SecondsSinceHit <= maxAge
            ? $"{Vector3.Angle(Flat(Agent.transform.forward), Agent.LastHitDirection):0}° to turn"
            : null;

        protected override void OnStart() {
            Agent.StopMoving();
        }

        protected override NodeState OnUpdate() {
            if (Agent.SecondsSinceHit > maxAge) return NodeState.Failure;

            //read every update: a new hit while turning turns it the new way
            Vector3 dir = Agent.LastHitDirection;
            Agent.FaceTowards(Agent.transform.position + dir * 10f);

            if (Vector3.Angle(Flat(Agent.transform.forward), dir) <= tolerance) return NodeState.Success;
            return Time.time - startTime >= timeout ? NodeState.Success : NodeState.Running;
        }

        private static Vector3 Flat(Vector3 v) {
            v.y = 0f;
            return v;
        }
    }

    [Serializable]
    [BTNodeInfo("Action/Forget Hit", "Forgets the last hit (AIAgent.ForgetHit), e.g. after reacting to it, so Was Hit Recently " +
                                    "and the Seconds Since Hit utility input stop firing for it.")]
    public class ForgetHit : ActionNode {
        protected override NodeState OnUpdate() {
            Agent.ForgetHit();
            return NodeState.Success;
        }
    }
}
