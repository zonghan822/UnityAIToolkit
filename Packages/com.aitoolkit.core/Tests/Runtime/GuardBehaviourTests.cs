using System.Collections;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace AIToolkit.Tests {

    public class GuardBehaviourTests {
        private BehaviorTreeAsset m_tree;
        private GameObject m_floor, m_target, m_agentGo, m_waypoints;

        [TearDown]
        public void TearDown() {
            Object.Destroy(m_agentGo);
            Object.Destroy(m_target);
            Object.Destroy(m_floor);
            Object.Destroy(m_waypoints);
            Object.Destroy(m_tree);
        }

        private static T Add<T>(BehaviorTreeAsset tree, BTNode parent, ref float x, string title = null) where T : BTNode {
            x += 10f;
            var n = (T)tree.AddNode(typeof(T), new Vector2(x, 0f));
            n.title = title;
            if (parent != null) tree.Connect(parent, n);
            return n;
        }

        private AIAgent CreateGuard() {
            m_tree = ScriptableObject.CreateInstance<BehaviorTreeAsset>();
            float x = 0f;
            var root = Add<Selector>(m_tree, null, ref x, "Root");

            var chase = Add<Sequence>(m_tree, root, ref x, "Chase");
            Add<CanSeeTarget>(m_tree, chase, ref x);
            Add<ChaseTarget>(m_tree, chase, ref x);

            var investigate = Add<Sequence>(m_tree, root, ref x, "Investigate");
            Add<HasBlackboardKey>(m_tree, investigate, ref x);
            Add<MoveToBlackboardPosition>(m_tree, investigate, ref x);
            Add<LookAround>(m_tree, investigate, ref x).duration = 0.5f;
            Add<ClearBlackboardKey>(m_tree, investigate, ref x);

            var patrol = Add<Sequence>(m_tree, root, ref x, "Patrol");
            Add<PatrolToNextWaypoint>(m_tree, patrol, ref x);
            Add<Wait>(m_tree, patrol, ref x).duration = 0.2f;

            m_floor = GameObject.CreatePrimitive(PrimitiveType.Plane);
            m_floor.transform.localScale = Vector3.one * 10f;

            m_target = new GameObject("Target");
            var col = m_target.AddComponent<CapsuleCollider>();
            col.center = Vector3.up;
            col.height = 2f;
            m_target.transform.position = new Vector3(0f, 0f, 60f);

            m_waypoints = new GameObject("Waypoints");
            var a = new GameObject("A").transform;
            var b = new GameObject("B").transform;
            a.SetParent(m_waypoints.transform);
            b.SetParent(m_waypoints.transform);
            a.position = new Vector3(6f, 0f, 0f);
            b.position = new Vector3(-6f, 0f, 0f);

            m_agentGo = new GameObject("Guard");
            var agent = m_agentGo.AddComponent<AIAgent>();
            agent.behaviorTree = m_tree;
            agent.target = m_target.transform;
            agent.waypoints = new[] { a, b };
            return agent;
        }

        private static string Branch(AIAgent agent) => agent.Runner?.ActiveBranch?.DisplayName;

        [UnityTest]
        public IEnumerator Guard_Patrols_Chases_Investigates_ThenReturnsToPatrol() {
            AIAgent agent = CreateGuard();

            yield return new WaitForSeconds(0.5f);
            Assert.AreEqual("Patrol", Branch(agent), "should patrol when nothing is seen");
            Assert.IsFalse(agent.TargetVisible);

            //Step into the guard's view
            m_target.transform.position = agent.transform.position + agent.transform.forward * 5f;
            yield return new WaitForSeconds(0.2f);
            Assert.IsTrue(agent.TargetVisible, "target in front and in range should be visible");
            Assert.AreEqual("Chase", Branch(agent), "higher priority Chase should interrupt Patrol");
            Assert.IsTrue(agent.Blackboard.Has(BBKeys.LastKnownPosition));

            //Vanish: the guard should go and look where it last saw the target
            Vector3 lastSeen = m_target.transform.position;
            m_target.transform.position = new Vector3(0f, 0f, -80f);
            yield return new WaitForSeconds(0.2f);
            Assert.AreEqual("Investigate", Branch(agent));

            //Eventually gives up and goes back to its route
            float timeout = Time.time + 10f;
            while (Branch(agent) != "Patrol" && Time.time < timeout) yield return null;
            Assert.AreEqual("Patrol", Branch(agent), "should give up investigating and resume patrol");
            Assert.IsFalse(agent.Blackboard.Has(BBKeys.LastKnownPosition), "lead should be cleared");
            float closest = agent.Trace.Frames.Min(f => Vector3.Distance(Flat(f.position), Flat(lastSeen)));
            Assert.Less(closest, 1f, "guard should have walked to the last seen position");

            //Debugger data was recorded along the way
            Assert.Greater(agent.Trace.Frames.Count, 10);
            var branchEvents = agent.Trace.Events.Where(e => e.type == AIEventType.Branch).Select(e => e.message).ToList();
            Assert.That(branchEvents, Has.Some.Contains("Patrol → Chase"));
            Assert.That(branchEvents, Has.Some.Contains("Chase → Investigate"));
            Assert.That(branchEvents, Has.Some.Contains("Investigate → Patrol"));
        }

        [UnityTest]
        public IEnumerator Wall_Blocks_LineOfSight() {
            AIAgent agent = CreateGuard();
            agent.walkSpeed = 0f;
            agent.turnSpeed = 0f;
            yield return null;

            Vector3 fwd = agent.transform.forward;
            var wall = GameObject.CreatePrimitive(PrimitiveType.Cube);
            wall.transform.position = agent.transform.position + fwd * 3f + Vector3.up;
            wall.transform.localScale = new Vector3(4f, 4f, 0.5f);
            wall.transform.rotation = Quaternion.LookRotation(fwd);

            m_target.transform.position = agent.transform.position + fwd * 6f;
            yield return new WaitForSeconds(0.1f);
            Assert.IsFalse(agent.TargetVisible, "wall should block sight");

            Object.Destroy(wall);
            yield return new WaitForSeconds(0.1f);
            Assert.IsTrue(agent.TargetVisible, "target should be seen once the wall is gone");
        }

        private static Vector3 Flat(Vector3 v) => new Vector3(v.x, 0f, v.z);
    }
}
