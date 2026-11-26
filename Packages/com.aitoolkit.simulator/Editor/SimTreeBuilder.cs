using AIToolkit;
using AIToolkit.Editor;
using UnityEditor;
using UnityEngine;

namespace AIToolkit.Simulation.Editor {

    //Builds behavior tree assets from code: used for the starter tree in the Simulator window and the demo trees.
    //  var b = new SimTreeBuilder("Runner instructions");
    //  var root = b.Add<Selector>(null, "Runner");
    //  b.Add<PressKey>(root, "Jump").key = Key.Space;
    //  b.Save("Assets/.../Runner.asset");
    public sealed class SimTreeBuilder {
        public readonly BehaviorTreeAsset Tree;
        private float m_nextX;

        public SimTreeBuilder(string description) {
            Tree = ScriptableObject.CreateInstance<BehaviorTreeAsset>();
            Tree.description = description;
        }

        public T Add<T>(BTNode parent, string title = null, string comment = null) where T : BTNode {
            //Increasing x keeps children in the order they were added (the editor runs them left to right)
            m_nextX += 10f;
            var node = (T)Tree.AddNode(typeof(T), new Vector2(m_nextX, 0f));
            node.title = title;
            node.comment = comment;
            if (parent != null) Tree.Connect(parent, node);
            return node;
        }

        //Lays the tree out and saves it (replacing any asset already at the path)
        public BehaviorTreeAsset Save(string assetPath) {
            BehaviorEditorWindow.ApplyAutoLayout(Tree);
            if (AssetDatabase.LoadAssetAtPath<Object>(assetPath) != null) AssetDatabase.DeleteAsset(assetPath);
            AssetDatabase.CreateAsset(Tree, assetPath);
            AssetDatabase.SaveAssets();
            return Tree;
        }

        //A small example of instructions to start editing from
        public static BehaviorTreeAsset CreateStarter(string assetPath) {
            var b = new SimTreeBuilder("Simulated player instructions. Left branches have priority and interrupt the ones to their right.");
            var root = b.Add<Selector>(null, "Instructions", "Left branches interrupt the ones to their right");

            var fight = b.Add<Sequence>(root, "Fight", "An opponent in sight and in range: aim and shoot");
            b.Add<CanSeeTarget>(fight);
            b.Add<IsTargetInRange>(fight).range = 20f;
            var fireOrAim = b.Add<Selector>(fight, "Fire Or Aim");
            var cooldown = b.Add<Cooldown>(fireOrAim, "Fire Interval");
            cooldown.seconds = 0.5f;
            var shoot = b.Add<Sequence>(cooldown, "Shoot", "Get the view on the target, then press the game's fire action");
            b.Add<AimAtTarget>(shoot, "Line Up").timeout = 0.6f;
            b.Add<PressAction>(shoot, "Fire").action = "Attack";
            b.Add<AimAtTarget>(fireOrAim, "Aim").keepAiming = true;

            var route = b.Add<Sequence>(root, "Route", "Otherwise: walk a route, pressing keys on the way");
            b.Add<MoveToPoint>(route).point = "A";
            b.Add<PressKey>(route, "Jump");
            b.Add<Wait>(route).duration = 1f;
            b.Add<MoveToPoint>(route).point = "B";

            return b.Save(assetPath);
        }
    }
}
