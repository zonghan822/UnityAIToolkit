using System;
using UnityEngine;
using UnityEngine.AI;

namespace AIToolkit {

    //Runs somewhere the target can't see it: tries spots on the NavMesh around the agent, prefers ones where the
    //agent's Obstacle Mask blocks the target's view, and among those the ones further from the target. If no spot
    //is hidden, it runs to the furthest one, so it doubles as "run away".
    [Serializable]
    [BTNodeInfo("Action/Take Cover", "Runs to a nearby spot on the NavMesh the target can't see (its view blocked by the AI Agent's Obstacle Mask), " +
                                     "preferring spots further from the target. If none is hidden, the furthest spot it finds. Succeeds on arrival; fails with no target.")]
    public class TakeCover : ActionNode {
        [Tooltip("How far from the agent it looks for a spot (metres)")]
        [Min(1f)] public float searchRadius = 10f;
        [Tooltip("How many directions it tries")]
        [Range(4, 48)] public int directions = 24;
        public bool run = true;

        [NonSerialized] private Vector3 m_spot;
        [NonSerialized] private bool m_found;

        public override string Summary => $"Within {searchRadius:0.#} m{(run ? ", running" : "")}";

        protected override void OnStart() {
            m_found = Agent.Target != null && FindSpot(out m_spot);
            if (m_found) Agent.MoveTo(m_spot, run);
        }

        protected override NodeState OnUpdate() {
            if (!m_found) return NodeState.Failure;
            Agent.MoveTo(m_spot, run);
            return Agent.HasArrived ? NodeState.Success : NodeState.Running;
        }

        protected override void OnStop() {
            Agent.StopMoving();
        }

        private bool FindSpot(out Vector3 best) {
            best = Agent.transform.position;
            Transform target = Agent.Target;
            Vector3 from = Agent.transform.position;
            Vector3 eye = target.position + Vector3.up * Agent.eyeHeight;
            float bestScore = float.NegativeInfinity;
            bool any = false;
            float offset = UnityEngine.Random.value * 360f;

            for (int i = 0; i < directions; i++) {
                Vector3 dir = Quaternion.Euler(0f, offset + 360f * i / directions, 0f) * Vector3.forward;
                foreach (float reach in new[] { 0.5f, 1f }) {
                    if (!NavMesh.SamplePosition(from + dir * (searchRadius * reach), out NavMeshHit hit, 2f, NavMesh.AllAreas)) continue;

                    Vector3 spot = hit.position;
                    bool hidden = Blocked(eye, spot + Vector3.up * Agent.eyeHeight, target);
                    //Hidden beats everything; then far from the target; then not too far to run
                    float score = (hidden ? 1000f : 0f) + Vector3.Distance(spot, target.position) - 0.3f * Vector3.Distance(spot, from);
                    if (score > bestScore) {
                        bestScore = score;
                        best = spot;
                        any = true;
                    }
                }
            }
            return any;
        }

        //Something on the Obstacle Mask between the target's eyes and the spot (not the agent or the target themselves)
        private bool Blocked(Vector3 from, Vector3 to, Transform target) {
            Vector3 delta = to - from;
            float length = delta.magnitude;
            if (length < 0.01f) return false;
            foreach (RaycastHit h in Physics.RaycastAll(from, delta / length, length, Agent.obstacleMask, QueryTriggerInteraction.Ignore)) {
                if (h.transform.IsChildOf(Agent.transform) || h.transform.IsChildOf(target)) continue;
                return true;
            }
            return false;
        }
    }
}
