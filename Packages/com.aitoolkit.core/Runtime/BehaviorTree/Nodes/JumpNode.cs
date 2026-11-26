using System;
using UnityEngine;

namespace AIToolkit {

    //Makes the agent jump when the tree decides: a hop, a dodge forward, or a pounce at its target. Same arc and
    //animation as jumping across a NavMesh Link (the AI Agent's Jumping and Jump Parameter settings).
    //Runs until it lands, so what follows in a Sequence happens after the landing: Jump At Target → Attack Target.
    [Serializable]
    [BTNodeInfo("Action/Jump", "Jumps in place, forward, or at the target, and succeeds when it lands. Uses the AI Agent's jump arc and Jump Parameter. " +
                               "Fails if it can't jump: already in the air, no target (At Target), or no NavMesh where it would land.")]
    public class Jump : ActionNode, IRangeNode {
        public enum Direction {
            InPlace,    //a hop on the spot
            Forward,    //Distance metres the way it's facing
            AtTarget    //at its current target, landing Stop Short of it, at most Distance away
        }

        [Tooltip("In Place: a hop. Forward: the way it's facing. At Target: at its current target.")]
        public Direction direction = Direction.Forward;
        [Tooltip("Forward: how far. At Target: the furthest it will jump (a target further away is jumped towards).")]
        [Min(0f)] public float distance = 3f;
        [Tooltip("At Target: lands this far short of the target, rather than on top of it")]
        [Min(0f)] public float stopShort = 1.2f;
        [Tooltip("Metres above the take-off at the top of the jump. 0: the character's usual jump height (the class system's stat, else the AI Agent's Jump Height).")]
        [Min(0f)] public float height = 0f;

        [NonSerialized] private bool m_jumped;

        //At Target: the Scene view shows how far it can pounce
        public float Range => direction == Direction.AtTarget ? distance : 0f;

        public override string Summary {
            get {
                string arc = height > 0f ? $", {height:0.##} m high" : "";
                switch (direction) {
                    case Direction.InPlace: return "In place" + arc;
                    case Direction.AtTarget: return $"At target, up to {distance:0.##} m" + arc;
                    default: return $"Forward {distance:0.##} m" + arc;
                }
            }
        }

        protected override void OnStart() {
            m_jumped = TryGetLanding(out Vector3 landing) && Agent.JumpTo(landing, height > 0f ? height : -1f);
        }

        protected override NodeState OnUpdate() {
            if (!m_jumped) return NodeState.Failure;
            return Agent.IsJumping ? NodeState.Running : NodeState.Success;
        }

        private bool TryGetLanding(out Vector3 landing) {
            Transform self = Agent.transform;
            landing = self.position;
            switch (direction) {
                case Direction.InPlace:
                    return true;

                case Direction.Forward:
                    landing = self.position + Flat(self.forward) * distance;
                    return true;

                default: {
                    if (Agent.Target == null) return false;
                    Vector3 to = Agent.Target.position - self.position;
                    Vector3 dir = Flat(to);
                    float along = Mathf.Clamp(Flat(to, false).magnitude - stopShort, 0f, distance);
                    landing = self.position + dir * along;
                    landing.y = Agent.Target.position.y;
                    return true;
                }
            }
        }

        private static Vector3 Flat(Vector3 v, bool normalize = true) {
            v.y = 0f;
            return normalize ? v.normalized : v;
        }
    }
}
