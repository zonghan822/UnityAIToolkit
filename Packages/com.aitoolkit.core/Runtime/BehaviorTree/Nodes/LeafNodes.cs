using System;
using UnityEngine;

namespace AIToolkit {

    //Well-known blackboard keys written by AIAgent's perception
    public static class BBKeys {
        public const string Target = "Target";
        public const string TargetVisible = "TargetVisible";
        public const string LastKnownPosition = "LastKnownPosition";
        public const string HitDirection = "HitDirection";   //Vector3: the way the last hit came from (AIAgent.NoticeHitFrom)
    }

    // =====================================================================
    // CONDITIONS
    // =====================================================================

    [Serializable]
    [BTNodeInfo("Condition/Can See Target", "Succeeds while the agent's vision cone has line of sight to its target.")]
    public class CanSeeTarget : ConditionNode {
        protected override bool Evaluate() => Agent.TargetVisible;
    }

    [Serializable]
    [BTNodeInfo("Condition/Is Target In Range", "Succeeds if the target is within range (metres).")]
    public class IsTargetInRange : ConditionNode, IRangeNode {
        public float range = 1.8f;

        public float Range => range;

        public override string Summary => $"Within {range:0.##}m";

        protected override bool Evaluate() => Agent != null && Agent.Target != null && Agent.DistanceToTarget <= range;
    }

    [Serializable]
    [BTNodeInfo("Condition/Has Blackboard Key", "Succeeds if the blackboard contains the key.")]
    public class HasBlackboardKey : ConditionNode {
        public string key = BBKeys.LastKnownPosition;

        public override string Summary => $"Has \"{key}\"";

        protected override bool Evaluate() => Blackboard.Has(key);
    }

    [Serializable]
    [BTNodeInfo("Condition/Check Blackboard Bool", "Succeeds if a blackboard bool equals the expected value.")]
    public class CheckBlackboardBool : ConditionNode {
        public string key = "";
        public bool expected = true;

        public override string Summary => $"{key} == {expected}";

        protected override bool Evaluate() => Blackboard.Get(key, false) == expected;
    }

    [Serializable]
    [BTNodeInfo("Condition/Random Chance", "Succeeds with the given probability (0-1). Rolled once each time it is entered.")]
    public class RandomChance : ConditionNode {
        [Range(0f, 1f)] public float probability = 0.5f;

        public override string Summary => $"{probability * 100f:0}%";

        protected override bool Evaluate() => UnityEngine.Random.value < probability;
    }

    // =====================================================================
    // ACTIONS
    // =====================================================================

    [Serializable]
    [BTNodeInfo("Action/Wait", "Does nothing for a while.")]
    public class Wait : ActionNode {
        public float duration = 1f;
        public float randomDeviation = 0f;

        [NonSerialized] private float m_endTime;

        public override string Summary => randomDeviation > 0f ? $"{duration:0.##}s ± {randomDeviation:0.##}" : $"{duration:0.##}s";

        protected override void OnStart() {
            Agent.StopMoving();
            m_endTime = Time.time + duration + UnityEngine.Random.Range(-randomDeviation, randomDeviation);
        }

        protected override NodeState OnUpdate() => Time.time >= m_endTime ? NodeState.Success : NodeState.Running;
    }

    [Serializable]
    [BTNodeInfo("Action/Patrol To Next Waypoint", "Walks to the agent's current waypoint, then advances to the next one.")]
    public class PatrolToNextWaypoint : ActionNode {
        public bool run = false;

        protected override NodeState OnUpdate() {
            Transform wp = Agent.CurrentWaypoint;
            if (wp == null) return NodeState.Failure;

            Agent.MoveTo(wp.position, run);
            if (!Agent.HasArrived) return NodeState.Running;

            Agent.AdvanceWaypoint();
            return NodeState.Success;
        }
    }

    [Serializable]
    [BTNodeInfo("Action/Move To Blackboard Position", "Moves to a Vector3 stored in the blackboard.")]
    public class MoveToBlackboardPosition : ActionNode {
        public string key = BBKeys.LastKnownPosition;
        public bool run = true;

        public override string Summary => $"→ {key}";

        protected override NodeState OnUpdate() {
            if (!Blackboard.TryGet(key, out Vector3 destination)) return NodeState.Failure;

            Agent.MoveTo(destination, run);
            return Agent.HasArrived ? NodeState.Success : NodeState.Running;
        }
    }

    [Serializable]
    [BTNodeInfo("Action/Chase Target", "Runs after the target. Succeeds once within stop distance, fails if there is no target.")]
    public class ChaseTarget : ActionNode {
        public float stopDistance = 1.5f;

        public override string Summary => $"Stop at {stopDistance:0.##}m";

        protected override NodeState OnUpdate() {
            if (Agent.Target == null) return NodeState.Failure;
            if (Agent.DistanceToTarget <= stopDistance) {
                Agent.StopMoving();
                return NodeState.Success;
            }
            Agent.MoveTo(Agent.Target.position, true);
            return NodeState.Running;
        }

        protected override void OnStop() {
            Agent.StopMoving();
        }
    }

    //Who Attack Target's OnAIAttack message goes to
    public enum AttackReceiver {
        Target,  //the one being attacked: a melee hit it reacts to
        Self     //the attacker's own components: e.g. a gun that fires a projectile
    }

    [Serializable]
    [BTNodeInfo("Action/Attack Target", "Faces the target, winds up, then sends OnAIAttack(AIAgent) to the target (melee) or to this agent's own components (e.g. fire a projectile). For a fire rate, put it under a Cooldown, with Face Target next to it so the agent keeps aiming in between.")]
    public class AttackTarget : ActionNode {
        [Tooltip("Seconds before the attack, facing the target")]
        public float windUp = 0.4f;
        public AttackReceiver sendTo = AttackReceiver.Target;
        [Tooltip("Stop moving for the attack. Off: attacks on the move, e.g. shooting while a Keep Distance next to it " +
                 "(under a Parallel) backs away.")]
        public bool stopToAttack = true;

        [NonSerialized] private float m_hitTime;

        public override string Summary => $"{windUp:0.##}s wind-up → {(sendTo == AttackReceiver.Self ? "self" : "target")}{(stopToAttack ? "" : ", on the move")}";

        protected override void OnStart() {
            if (stopToAttack) Agent.StopMoving();
            m_hitTime = Time.time + windUp;
        }

        protected override NodeState OnUpdate() {
            if (Agent.Target == null) return NodeState.Failure;

            Agent.FaceTowards(Agent.Target.position);
            if (Time.time < m_hitTime) return NodeState.Running;

            Component receiver = sendTo == AttackReceiver.Self ? (Component)Agent : Agent.Target;
            receiver.SendMessage("OnAIAttack", Agent, SendMessageOptions.DontRequireReceiver);
            return NodeState.Success;
        }
    }

    [Serializable]
    [BTNodeInfo("Action/Face Target", "Stands still and keeps turning to face the target. Runs until something takes over, or for Duration seconds if set. Fails if there is no target. E.g. under a Selector next to a Cooldown, so the agent keeps aiming between attacks.")]
    public class FaceTarget : ActionNode {
        [Tooltip("Seconds to keep facing, then succeed. 0: keep facing until a higher-priority branch takes over.")]
        public float duration = 0f;

        public override string Summary => duration > 0f ? $"{duration:0.##}s" : "until interrupted";

        protected override void OnStart() {
            Agent.StopMoving();
        }

        protected override NodeState OnUpdate() {
            if (Agent.Target == null) return NodeState.Failure;

            Agent.FaceTowards(Agent.Target.position);
            if (duration > 0f && Time.time - startTime >= duration) return NodeState.Success;
            return NodeState.Running;
        }
    }

    [Serializable]
    [BTNodeInfo("Action/Look Around", "Stands still and sweeps its view left and right.")]
    public class LookAround : ActionNode {
        public float duration = 2.5f;
        public float sweepAngle = 120f;

        [NonSerialized] private float m_baseYaw;

        public override string Summary => $"{duration:0.##}s, {sweepAngle:0}°";

        protected override void OnStart() {
            Agent.StopMoving();
            m_baseYaw = Agent.transform.eulerAngles.y;
        }

        protected override NodeState OnUpdate() {
            float t = Time.time - startTime;
            if (t >= duration) return NodeState.Success;

            float yaw = m_baseYaw + Mathf.Sin(t / duration * Mathf.PI * 2f) * sweepAngle * 0.5f;
            Agent.transform.rotation = Quaternion.Euler(0f, yaw, 0f);
            return NodeState.Running;
        }
    }

    [Serializable]
    [BTNodeInfo("Action/Clear Blackboard Key", "Removes a key from the blackboard.")]
    public class ClearBlackboardKey : ActionNode {
        public string key = BBKeys.LastKnownPosition;

        public override string Summary => $"Clear \"{key}\"";

        protected override NodeState OnUpdate() {
            Blackboard.Remove(key);
            return NodeState.Success;
        }
    }

    [Serializable]
    [BTNodeInfo("Action/Set Blackboard Bool", "Writes a bool to the blackboard.")]
    public class SetBlackboardBool : ActionNode {
        public string key = "";
        public bool value = true;

        public override string Summary => $"{key} = {value}";

        protected override NodeState OnUpdate() {
            Blackboard.Set(key, value);
            return NodeState.Success;
        }
    }

    [Serializable]
    [BTNodeInfo("Action/Debug Log", "Prints a message to the console and the AI Debugger event log.")]
    public class DebugLog : ActionNode {
        public string message = "Hello";

        public override string Summary => $"\"{message}\"";

        protected override NodeState OnUpdate() {
            Debug.Log($"[{Agent.name}] {message}", Agent);
            runner.Trace?.AddEvent(AIEventType.Custom, message, index);
            return NodeState.Success;
        }
    }
}
