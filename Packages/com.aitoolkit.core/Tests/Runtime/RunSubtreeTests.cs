using System.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace AIToolkit.Tests {

    //Run Subtree: another tree's nodes run in place of the node, with the same blackboard
    public class RunSubtreeTests {
        private BehaviorTreeAsset m_tree, m_subtree;
        private BehaviorTreeRunner m_runner;
        private Blackboard m_bb;

        [SetUp]
        public void SetUp() {
            m_tree = ScriptableObject.CreateInstance<BehaviorTreeAsset>();
            m_subtree = ScriptableObject.CreateInstance<BehaviorTreeAsset>();
            m_subtree.name = "Sub";
            m_bb = new Blackboard();
        }

        [TearDown]
        public void TearDown() {
            m_runner?.Dispose();
            Object.DestroyImmediate(m_tree);
            Object.DestroyImmediate(m_subtree);
        }

        private static T Add<T>(BehaviorTreeAsset tree, BTNode parent, float x = 0f) where T : BTNode {
            var n = (T)tree.AddNode(typeof(T), new Vector2(x, 0f));
            if (parent != null) tree.Connect(parent, n);
            return n;
        }

        private void Run() {
            m_runner = new BehaviorTreeRunner(m_tree, null, m_bb);
            m_runner.Tick();
        }

        [Test]
        public void RunsTheSubtreeWithTheSameBlackboard() {
            Add<SetBlackboardBool>(m_subtree, null).key = "from subtree";
            Add<RunSubtree>(m_tree, null).subtree = m_subtree;
            Run();

            Assert.IsTrue(m_bb.Get("from subtree", false));
            Assert.AreEqual(NodeState.Success, m_runner.LastResult);
            Assert.IsTrue(m_runner.Uses(m_subtree));
        }

        [Test]
        public void ReturnsWhatTheSubtreeReturns() {
            Add<CheckBlackboardBool>(m_subtree, null).key = "missing";
            var root = Add<Selector>(m_tree, null);
            Add<RunSubtree>(m_tree, root, 0f).subtree = m_subtree;
            Add<SetBlackboardBool>(m_tree, root, 10f).key = "fallback";
            Run();

            Assert.IsTrue(m_bb.Get("fallback", false), "the subtree failed, so the Selector moved on");
        }

        [Test]
        public void EachUseGetsItsOwnCopy() {
            BTNode subRoot = Add<KeepRunning>(m_subtree, null);
            var root = Add<Parallel>(m_tree, null);
            Add<RunSubtree>(m_tree, root, 0f).subtree = m_subtree;
            Add<RunSubtree>(m_tree, root, 10f).subtree = m_subtree;
            Run();

            var copies = m_runner.CopiesOf(m_subtree, subRoot.guid).ToList();
            Assert.AreEqual(2, copies.Count);
            Assert.AreNotSame(copies[0], copies[1]);
            Assert.AreNotEqual(copies[0].guid, copies[1].guid);
            Assert.IsTrue(copies.All(c => c.state == NodeState.Running));
        }

        [Test]
        public void ASubtreeThatRunsItselfIsSkipped() {
            Add<RunSubtree>(m_subtree, null).subtree = m_subtree;
            Add<RunSubtree>(m_tree, null).subtree = m_subtree;

            LogAssert.Expect(LogType.Error, new System.Text.RegularExpressions.Regex("leads back to itself"));
            Run();
            Assert.AreEqual(NodeState.Failure, m_runner.LastResult);
        }

        private static SubtreeOverride Override(BTNode node, string field, object value) => new SubtreeOverride {
            nodeGuid = node.guid,
            field = field,
            json = SubtreeValues.Write(SubtreeValues.Field(node.GetType(), field), value)
        };

        [Test]
        public void OverridesChangeOnlyThisUse() {
            var range = Add<IsTargetInRange>(m_subtree, null);
            range.range = 10f;
            var root = Add<Parallel>(m_tree, null);
            var plain = Add<RunSubtree>(m_tree, root, 0f);
            plain.subtree = m_subtree;
            var changed = Add<RunSubtree>(m_tree, root, 10f);
            changed.subtree = m_subtree;
            changed.overrides.Add(Override(range, "range", 12f));
            Run();

            var copies = m_runner.CopiesOf(m_subtree, range.guid).Cast<IsTargetInRange>().ToList();
            Assert.AreEqual(10f, copies.Single(c => m_runner.RunOf(c).guid == plain.guid).range);
            Assert.AreEqual(12f, copies.Single(c => m_runner.RunOf(c).guid == changed.guid).range);
            Assert.AreEqual(10f, range.range, "the subtree asset itself is untouched");
        }

        [Test]
        public void RefreshPutsBackRemovedOverrides() {
            var cooldown = Add<Cooldown>(m_subtree, null);
            cooldown.seconds = 1.25f;
            Add<KeepRunning>(m_subtree, cooldown);
            var run = Add<RunSubtree>(m_tree, null);
            run.subtree = m_subtree;
            run.overrides.Add(Override(cooldown, "seconds", 1.5f));
            Run();

            var live = (RunSubtree)m_runner.FindByGuid(run.guid);
            var liveCooldown = (Cooldown)m_runner.CopiesOf(m_subtree, cooldown.guid).Single();
            Assert.AreEqual(1.5f, liveCooldown.seconds);

            live.overrides.Clear();
            m_runner.RefreshSubtree(live);
            Assert.AreEqual(1.25f, liveCooldown.seconds);
        }

        [Test]
        public void ObjectReferencesCantBeOverridden() {
            Assert.IsNull(SubtreeValues.Field(typeof(RunSubtree), "subtree"));
            Assert.IsNotNull(SubtreeValues.Field(typeof(IsTargetInRange), "range"));
            Assert.IsNull(SubtreeValues.Field(typeof(IsTargetInRange), "title"), "title, comment and links are the node's own");
        }

        [Test]
        public void MissingSubtreeFails() {
            Add<RunSubtree>(m_tree, null);
            Run();
            Assert.AreEqual(NodeState.Failure, m_runner.LastResult);
        }
    }
}
