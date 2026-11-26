using NUnit.Framework;
using UnityEngine;

namespace AIToolkit.Tests {

    //An action that never finishes (Wait needs an agent; these tests run the tree without one)
    [System.Serializable]
    public class KeepRunning : ActionNode {
        protected override NodeState OnUpdate() => NodeState.Running;
    }

    //Utility Selector / Utility Score with the FPS example: Flee 0.30, Reload 0.10, Attack 0.60
    public class UtilitySelectorTests {
        private BehaviorTreeAsset m_tree;
        private BehaviorTreeRunner m_runner;
        private Blackboard m_bb;
        private float m_x;

        [SetUp]
        public void SetUp() {
            m_tree = ScriptableObject.CreateInstance<BehaviorTreeAsset>();
            m_bb = new Blackboard();
            m_x = 0f;
        }

        [TearDown]
        public void TearDown() {
            m_runner?.Dispose();
            Object.DestroyImmediate(m_tree);
        }

        private T Add<T>(BTNode parent, string title = null) where T : BTNode {
            m_x += 10f;
            var n = (T)m_tree.AddNode(typeof(T), new Vector2(m_x, 0f));
            n.title = title;
            if (parent != null) m_tree.Connect(parent, n);
            return n;
        }

        //An option: Utility Score (weight) → Set Blackboard Bool "chose <name>"
        private UtilityScore Option(UtilitySelector root, string name, float weight) {
            UtilityScore score = Add<UtilityScore>(root, name);
            score.weight = weight;
            Add<SetBlackboardBool>(score).key = "chose " + name;
            return score;
        }

        private void Run() {
            m_runner = new BehaviorTreeRunner(m_tree, null, m_bb);
            m_runner.Tick();
        }

        [Test]
        public void PicksTheHighestScore() {
            var root = Add<UtilitySelector>(null, "Root");
            Option(root, "Flee", 0.30f);
            Option(root, "Reload", 0.10f);
            Option(root, "Attack", 0.60f);
            Run();

            Assert.IsTrue(m_bb.Get("chose Attack", false));
            Assert.IsFalse(m_bb.Get("chose Flee", false));
            Assert.IsFalse(m_bb.Get("chose Reload", false));
            Assert.AreEqual(NodeState.Success, m_runner.LastResult);
        }

        [Test]
        public void FallsBackToTheNextBestWhenTheChoiceFails() {
            var root = Add<UtilitySelector>(null, "Root");
            Option(root, "Flee", 0.30f);
            Option(root, "Reload", 0.10f);
            UtilityScore attack = Add<UtilityScore>(root, "Attack");
            attack.weight = 0.60f;
            Add<CheckBlackboardBool>(attack).key = "has ammo";   //missing, so it fails
            Run();

            Assert.IsTrue(m_bb.Get("chose Flee", false));
            Assert.IsFalse(m_bb.Get("chose Reload", false));
        }

        [Test]
        public void FailsWhenNothingReachesTheMinimum() {
            var root = Add<UtilitySelector>(null, "Root");
            root.minimumScore = 0.5f;
            Option(root, "Flee", 0.30f);
            Option(root, "Reload", 0.10f);
            Run();

            Assert.AreEqual(NodeState.Failure, m_runner.LastResult);
            Assert.IsFalse(m_bb.Get("chose Flee", false));
        }

        [Test]
        public void ConsiderationsScoreFromTheBlackboard() {
            var root = Add<UtilitySelector>(null, "Root");

            //Flee more the lower the health: health 0..100 on a falling line
            UtilityScore flee = Option(root, "Flee", 1f);
            flee.considerations.Add(new UtilityConsideration {
                input = UtilityInput.BlackboardValue, key = "health", min = 0f, max = 100f,
                curve = AnimationCurve.Linear(0f, 1f, 1f, 0f)
            });
            //Attack while healthy enough to
            UtilityScore attack = Option(root, "Attack", 0.6f);
            attack.considerations.Add(new UtilityConsideration {
                input = UtilityInput.BlackboardValue, key = "health", min = 0f, max = 100f
            });

            m_bb.Set("health", 20f);    //Flee 0.8, Attack 0.6 × 0.2 = 0.12
            Run();

            Assert.IsTrue(m_bb.Get("chose Flee", false));
            var liveFlee = (UtilityScore)m_runner.FindByGuid(flee.guid);
            Assert.AreEqual(0.8f, liveFlee.LastScore, 0.001f);
        }

        [Test]
        public void CommitmentKeepsTheRunningChoiceAgainstACloseRival() {
            var root = Add<UtilitySelector>(null, "Root");
            root.rescoreInterval = 0f;
            root.commitment = 0.1f;

            UtilityScore a = Add<UtilityScore>(root, "A");
            a.considerations.Add(new UtilityConsideration { input = UtilityInput.BlackboardValue, key = "a" });
            Add<KeepRunning>(a);
            UtilityScore b = Add<UtilityScore>(root, "B");
            b.considerations.Add(new UtilityConsideration { input = UtilityInput.BlackboardValue, key = "b" });
            Add<KeepRunning>(b);

            m_bb.Set("a", 0.5f);
            m_bb.Set("b", 0.4f);
            Run();
            var live = (UtilitySelector)m_runner.FindByGuid(root.guid);
            Assert.AreEqual(0, live.CurrentIndex);

            m_bb.Set("b", 0.55f);       //better, but not by more than the commitment
            m_runner.Tick();
            Assert.AreEqual(0, live.CurrentIndex);

            m_bb.Set("b", 0.7f);        //clearly better: switch
            m_runner.Tick();
            Assert.AreEqual(1, live.CurrentIndex);
        }
    }
}
