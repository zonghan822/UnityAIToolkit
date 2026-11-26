using NUnit.Framework;
using UnityEngine;

namespace AIToolkit.Tests {

    //Adds 1 to a blackboard int and succeeds: counts how often a step runs
    [System.Serializable]
    public class CountUp : ActionNode {
        public string key = "count";
        protected override NodeState OnUpdate() {
            Blackboard.Set(key, Blackboard.Get(key, 0) + 1);
            return NodeState.Success;
        }
    }

    //Sequence's Resume After Interrupt: a lap interrupted by a fight carries on instead of starting over
    public class SequenceResumeTests {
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

        private T Add<T>(BTNode parent) where T : BTNode {
            m_x += 10f;
            var n = (T)m_tree.AddNode(typeof(T), new Vector2(m_x, 0f));
            if (parent != null) m_tree.Connect(parent, n);
            return n;
        }

        //Selector [ Fight: "fight" is true → keep running,  Lap: count the first step → keep running ]
        private void Build(bool resume) {
            var root = Add<Selector>(null);
            var fight = Add<Sequence>(root);
            Add<CheckBlackboardBool>(fight).key = "fight";
            Add<KeepRunning>(fight);

            var lap = Add<Sequence>(root);
            lap.resumeAfterInterrupt = resume;
            Add<CountUp>(lap).key = "first step";
            Add<KeepRunning>(lap);

            m_runner = new BehaviorTreeRunner(m_tree, null, m_bb);
        }

        private void FightThenCarryOn() {
            m_runner.Tick();                    //lap: first step done, now on the second
            m_bb.Set("fight", true);
            m_runner.Tick();                    //the fight interrupts the lap
            m_bb.Set("fight", false);
            m_runner.Tick();                    //back to the lap
        }

        [Test]
        public void ResumesWhereItWasInterrupted() {
            Build(resume: true);
            FightThenCarryOn();
            Assert.AreEqual(1, m_bb.Get("first step", 0), "carried on from the second step");
        }

        [Test]
        public void StartsOverByDefault() {
            Build(resume: false);
            FightThenCarryOn();
            Assert.AreEqual(2, m_bb.Get("first step", 0), "ran the first step again");
        }
    }
}
