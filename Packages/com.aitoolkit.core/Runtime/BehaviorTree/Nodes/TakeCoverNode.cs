using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

namespace AIToolkit {

    //Which hidden spot Take Cover picks
    public enum CoverChoice {
        FarFromTarget,  //the hidden spot furthest from the target; if none is hidden, the furthest spot (doubles as "run away")
        Nearest         //the closest hidden spot, to duck behind; fails if none is hidden within Search Radius
    }

    //Runs somewhere the target can't see it: tries spots on the NavMesh around the agent, keeping ones where the
    //agent's Obstacle Mask blocks the target's view. Far From Target picks the hidden spot furthest from the target
    //(and runs away if nothing is hidden); Nearest picks the closest one, for a quick duck behind cover.
    [Serializable]
    [BTNodeInfo("Action/Take Cover", "Runs to a spot on the NavMesh the target can't see (its view blocked by the AI Agent's Obstacle Mask). " +
                                     "Far From Target: the hidden spot furthest from the target, or the furthest spot if none is hidden. " +
                                     "Nearest: the closest hidden spot, failing if there is none. Succeeds on arrival; fails with no target.")]
    public class TakeCover : ActionNode {
        [Tooltip("How far from the agent it looks for a spot (metres)")]
        [Min(1f)] public float searchRadius = 10f;
        [Tooltip("How many directions it tries")]
        [Range(4, 48)] public int directions = 24;
        [Tooltip("Far From Target: hide as far from the target as it can (runs away if nothing is hidden). " +
                 "Nearest: duck behind the closest cover, and fail if there is none within Search Radius. " +
                 "Use Nearest for fragile characters that would be shot running across the open.")]
        public CoverChoice prefer = CoverChoice.FarFromTarget;
        [Tooltip("Move to cover facing the target instead of the way it walks, e.g. to keep shooting on the way " +
                 "(an Attack Target with Stop To Attack off, next to it under a Parallel).")]
        public bool faceTarget = false;
        public bool run = true;

        [NonSerialized] private Vector3 m_spot;
        [NonSerialized] private bool m_found;

        public override string Summary =>
            $"{(prefer == CoverChoice.Nearest ? "Nearest" : "Far from target")}, within {searchRadius:0.#} m" +
            $"{(faceTarget ? ", facing target" : "")}{(run ? ", running" : "")}";

        protected override void OnStart() {
            m_found = Agent.Target != null && FindSpot(Agent, searchRadius, directions, prefer, out m_spot);
            if (!m_found) return;
            Agent.MoveTo(m_spot, run);
            if (faceTarget) Agent.FaceWhileMoving(Agent.Target.position);
        }

        protected override NodeState OnUpdate() {
            if (!m_found || Agent.Target == null) return NodeState.Failure;
            Agent.MoveTo(m_spot, run);
            if (faceTarget) Agent.FaceWhileMoving(Agent.Target.position);
            return Agent.HasArrived ? NodeState.Success : NodeState.Running;
        }

        protected override void OnStop() {
            Agent.StopMoving();
            Agent.StopFacingWhileMoving();
        }

        // ---- Cover Distance (a built-in Utility input) --------------------------------------------------------

        private const float CoverCacheSeconds = 0.5f;
        private static readonly Dictionary<AIAgent, (float time, float radius, float distance)> s_coverCache =
            new Dictionary<AIAgent, (float, float, float)>();

        //Metres to the closest spot within radius that the agent's target can't see, or float.PositiveInfinity if
        //there is none (or no target). Searches the same way as Take Cover set to Nearest. The search is a few dozen
        //raycasts, so the answer is kept for half a second per agent.
        public static float NearestCoverDistance(AIAgent agent, float radius) {
            if (agent == null || agent.Target == null) return float.PositiveInfinity;
            radius = Mathf.Max(1f, radius);
            if (s_coverCache.TryGetValue(agent, out var c) && Time.time - c.time < CoverCacheSeconds && Mathf.Approximately(c.radius, radius))
                return c.distance;

            float d = FindSpot(agent, radius, 16, CoverChoice.Nearest, out Vector3 spot)
                ? Vector3.Distance(agent.transform.position, spot)
                : float.PositiveInfinity;
            if (s_coverCache.Count > 256) s_coverCache.Clear();   //destroyed agents
            s_coverCache[agent] = (Time.time, radius, d);
            return d;
        }

        // ---- Search ---------------------------------------------------------------------------------------------

        private static bool FindSpot(AIAgent agent, float radius, int directions, CoverChoice prefer, out Vector3 best) {
            best = agent.transform.position;
            Transform target = agent.Target;
            Vector3 from = agent.transform.position;
            Vector3 eye = target.position + Vector3.up * agent.eyeHeight;
            float bestScore = float.NegativeInfinity;
            bool any = false;
            float offset = UnityEngine.Random.value * 360f;
            //Nearest needs close spots too, not just the far ring
            float[] reaches = prefer == CoverChoice.Nearest ? new[] { 0.25f, 0.5f, 0.75f, 1f } : new[] { 0.5f, 1f };

            for (int i = 0; i < directions; i++) {
                Vector3 dir = Quaternion.Euler(0f, offset + 360f * i / directions, 0f) * Vector3.forward;
                foreach (float reach in reaches) {
                    if (!NavMesh.SamplePosition(from + dir * (radius * reach), out NavMeshHit hit, 2f, NavMesh.AllAreas)) continue;

                    Vector3 spot = hit.position;
                    float walk = Vector3.Distance(spot, from);
                    if (walk > radius + 1f) continue;
                    bool hidden = Blocked(agent, eye, spot + Vector3.up * agent.eyeHeight, target);
                    if (prefer == CoverChoice.Nearest && !hidden) continue;

                    float score = prefer == CoverChoice.Nearest
                        ? -walk
                        //Hidden beats everything; then far from the target; then not too far to run
                        : (hidden ? 1000f : 0f) + Vector3.Distance(spot, target.position) - 0.3f * walk;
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
        private static bool Blocked(AIAgent agent, Vector3 from, Vector3 to, Transform target) {
            Vector3 delta = to - from;
            float length = delta.magnitude;
            if (length < 0.01f) return false;
            foreach (RaycastHit h in Physics.RaycastAll(from, delta / length, length, agent.obstacleMask, QueryTriggerInteraction.Ignore)) {
                if (h.transform.IsChildOf(agent.transform) || h.transform.IsChildOf(target)) continue;
                return true;
            }
            return false;
        }
    }
}
