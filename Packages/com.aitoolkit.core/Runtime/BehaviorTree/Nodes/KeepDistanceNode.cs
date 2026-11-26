using System;
using UnityEngine;
using UnityEngine.AI;

namespace AIToolkit {

    //Backs away from the target to a comfortable distance, sidestepping as it goes so it isn't an easy straight-line
    //target. With Face Target it backs off watching the target rather than turning its back (and losing sight of it). Picks a spot on the NavMesh at the wanted distance from the target, preferring spots it can still see the
    //target from (so it can keep shooting) and close to where it already is. Succeeds once it's far enough away.
    [Serializable]
    [BTNodeInfo("Action/Keep Distance", "Backs away from the target to a set distance (or a share of a Custom input, e.g. the weapon's range), " +
                                        "sidestepping on the way. Prefers spots it can still see the target from. " +
                                        "Succeeds once far enough; fails with no target or no spot on the NavMesh.")]
    public class KeepDistance : ActionNode {
        [Tooltip("Distance (metres) to keep from the target. Used when Distance From Input is empty.")]
        [Min(0.5f)] public float distance = 8f;
        [Tooltip("Optional. A Custom utility input name (UtilityInputs.Register) giving a distance in metres, " +
                 "e.g. the weapon's range. The distance kept is then this input × Share Of Input.")]
        [UtilityInputName]
        public string distanceFromInput = "";
        [Tooltip("Share of the input's distance to keep, e.g. 0.6 = 60% of the weapon's range.")]
        [Range(0.05f, 1f)] public float shareOfInput = 0.6f;
        [Tooltip("How far it sidesteps (degrees around the target) while backing off. 0: straight back.")]
        [Range(0f, 90f)] public float sidestepAngle = 35f;
        [Tooltip("Back away facing the target instead of turning to face the way it walks, so it keeps the target in sight. " +
                 "Off: turns its back while it gets away.")]
        public bool faceTarget = true;
        [Tooltip("Run instead of walk. Backing off facing the target usually looks better walking.")]
        public bool run = false;

        [NonSerialized] private Vector3 m_spot;
        [NonSerialized] private bool m_found;
        [NonSerialized] private float m_wanted;
        private static int s_side = 1;

        public override string Summary {
            get {
                string d = string.IsNullOrEmpty(distanceFromInput) ? $"{distance:0.#} m" : $"{shareOfInput:P0} of {distanceFromInput}";
                return $"{d}{(faceTarget ? ", facing target" : "")}{(run ? ", running" : "")}";
            }
        }

        public override string LiveDetails => m_found ? $"Keeping {m_wanted:0.#} m, now {Agent.DistanceToTarget:0.#} m" : null;

        protected override void OnStart() {
            m_wanted = WantedDistance();
            m_found = Agent.Target != null && FindSpot(out m_spot);
            if (!m_found) return;
            Agent.MoveTo(m_spot, run);
            if (faceTarget) Agent.FaceWhileMoving(Agent.Target.position);
        }

        protected override NodeState OnUpdate() {
            if (!m_found || Agent.Target == null) return NodeState.Failure;
            //far enough already (the target may have stepped back too)
            if (Agent.DistanceToTarget >= m_wanted * 0.95f) return NodeState.Success;

            Agent.MoveTo(m_spot, run);
            if (faceTarget) Agent.FaceWhileMoving(Agent.Target.position);
            return Agent.HasArrived ? NodeState.Success : NodeState.Running;
        }

        protected override void OnStop() {
            Agent.StopMoving();
            Agent.StopFacingWhileMoving();
        }

        private float WantedDistance() {
            if (string.IsNullOrEmpty(distanceFromInput)) return distance;
            float input = UtilityInputs.Read(distanceFromInput, Agent);
            return float.IsNaN(input) || input <= 0f ? distance : Mathf.Max(0.5f, input * shareOfInput);
        }

        private bool FindSpot(out Vector3 best) {
            best = Agent.transform.position;
            Vector3 targetPos = Agent.Target.position;
            Vector3 away = Agent.transform.position - targetPos;
            away.y = 0f;
            if (away.sqrMagnitude < 0.01f) away = -Agent.transform.forward;
            away.Normalize();

            //alternate sides between agents (and between calls), so a group doesn't all step the same way
            s_side = -s_side;
            float bestScore = float.NegativeInfinity;
            bool any = false;

            //straight back, then sidesteps to either side, the preferred side first
            float[] angles = { sidestepAngle * s_side, sidestepAngle * -s_side, 0f, sidestepAngle * 2f * s_side, sidestepAngle * -2f * s_side };
            foreach (float angle in angles) {
                Vector3 dir = Quaternion.Euler(0f, angle, 0f) * away;
                Vector3 wanted = targetPos + dir * m_wanted;
                if (!NavMesh.SamplePosition(wanted, out NavMeshHit hit, 2f, NavMesh.AllAreas)) continue;

                Vector3 spot = hit.position;
                float fromTarget = Vector3.Distance(spot, targetPos);
                if (fromTarget < Agent.DistanceToTarget) continue;   //that's not backing away

                bool canSee = ClearLine(spot + Vector3.up * Agent.eyeHeight, targetPos + Vector3.up * Agent.eyeHeight);
                //sees the target beats everything; then close to the wanted distance; then a short walk
                float score = (canSee ? 100f : 0f) - Mathf.Abs(fromTarget - m_wanted) - 0.2f * Vector3.Distance(spot, Agent.transform.position);
                if (score > bestScore) {
                    bestScore = score;
                    best = spot;
                    any = true;
                }
            }
            return any;
        }

        //Nothing on the Obstacle Mask between the two points (not the agent or the target themselves)
        private bool ClearLine(Vector3 from, Vector3 to) {
            Vector3 delta = to - from;
            float length = delta.magnitude;
            if (length < 0.01f) return true;
            foreach (RaycastHit h in Physics.RaycastAll(from, delta / length, length, Agent.obstacleMask, QueryTriggerInteraction.Ignore)) {
                if (h.transform.IsChildOf(Agent.transform) || h.transform.IsChildOf(Agent.Target)) continue;
                return false;
            }
            return true;
        }
    }
}
