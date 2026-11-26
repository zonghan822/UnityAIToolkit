using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;

namespace AIToolkit.Editor {

    //[AnimatorParameter] string fields: a dropdown of the matching parameters on the Animator Controller(s) involved.
    //  On a component (e.g. AI Agent): its Animator field, else the Animator on the object or its children.
    //  On a behavior tree node (Behavior Editor): the Animators of every AI Agent that runs the tree, in open scenes
    //  and prefabs, so enemies with different Animators sharing a tree all show up.
    //Falls back to a text field while there's no controller to read.
    [CustomPropertyDrawer(typeof(AnimatorParameterAttribute))]
    public class AnimatorParameterDrawer : PropertyDrawer {
        private const string None = "None (skip)";

        public override void OnGUI(Rect position, SerializedProperty property, GUIContent label) {
            var attr = (AnimatorParameterAttribute)attribute;
            if (property.propertyType != SerializedPropertyType.String) {
                EditorGUI.LabelField(position, label.text, "Use [AnimatorParameter] on a string");
                return;
            }

            List<AnimatorController> controllers = ControllersFor(property, attr, out string why);
            EditorGUI.BeginProperty(position, label, property);

            //Nothing to read the parameters from: type the name instead
            if (controllers.Count == 0) {
                label.tooltip = (string.IsNullOrEmpty(label.tooltip) ? "" : label.tooltip + "\n") + why;
                EditorGUI.BeginChangeCheck();
                string typed = EditorGUI.TextField(position, label, property.stringValue);
                if (EditorGUI.EndChangeCheck()) property.stringValue = typed;
                EditorGUI.EndProperty();
                return;
            }

            List<string> names = controllers.SelectMany(c => c.parameters).Where(p => attr.types.Contains(p.type))
                                            .Select(p => p.name).Distinct().OrderBy(n => n).ToList();
            string kinds = string.Join(" or ", attr.types);
            string from = string.Join(", ", controllers.Select(c => c.name));
            string current = property.stringValue;
            bool missing = !string.IsNullOrEmpty(current) && !names.Contains(current);

            var options = new List<GUIContent> { new GUIContent(None, "Leave this parameter alone") };
            if (missing) options.Add(new GUIContent($"{current} (not on {(controllers.Count == 1 ? from : "any of them")})",
                                                    $"No {kinds} parameter called \"{current}\" on {from}, so it's skipped"));
            foreach (string n in names) {
                var without = controllers.Where(c => !c.parameters.Any(p => p.name == n && attr.types.Contains(p.type))).Select(c => c.name).ToList();
                string type = attr.types.Length > 1 ? $" ({controllers.SelectMany(c => c.parameters).First(p => p.name == n && attr.types.Contains(p.type)).type})" : "";
                options.Add(new GUIContent(n + type, without.Count == 0 ? $"On {from}" : $"Not on {string.Join(", ", without)} (skipped there)"));
            }
            label.tooltip = (string.IsNullOrEmpty(label.tooltip) ? "" : label.tooltip + "\n") +
                            (names.Count == 0 ? $"No {kinds} parameters on {from}" : $"{kinds} parameters from {from}");

            int index = string.IsNullOrEmpty(current) ? 0 : missing ? 1 : names.IndexOf(current) + (missing ? 2 : 1);

            Color prev = GUI.color;
            if (missing) GUI.color = new Color(1f, 0.8f, 0.4f);
            EditorGUI.showMixedValue = property.hasMultipleDifferentValues;
            EditorGUI.BeginChangeCheck();
            int picked = EditorGUI.Popup(position, label, index, options.ToArray());
            if (EditorGUI.EndChangeCheck() && picked != index) {
                property.stringValue = picked == 0 ? "" : missing && picked == 1 ? current : names[picked - (missing ? 2 : 1)];
            }
            EditorGUI.showMixedValue = false;
            GUI.color = prev;
            EditorGUI.EndProperty();
        }


        // --------FINDING THE CONTROLLERS-------

        private static List<AnimatorController> ControllersFor(SerializedProperty property, AnimatorParameterAttribute attr, out string why) {
            Object target = property.serializedObject.targetObject;
            var result = new List<AnimatorController>();

            if (target is BehaviorTreeAsset tree) {
                foreach (AIAgent agent in AgentsRunning(tree)) Add(result, AnimatorOf(agent, null));
                why = result.Count > 0 ? null : $"No AI Agent with an Animator runs {tree.name} (in open scenes or prefabs): type the parameter name.";
                return result;
            }

            Animator animator = null;
            if (!string.IsNullOrEmpty(attr.animatorField)) {
                SerializedProperty field = property.serializedObject.FindProperty(attr.animatorField);
                if (field != null) animator = field.objectReferenceValue as Animator;
            }
            if (animator == null && target is Component component) animator = component.GetComponentInChildren<Animator>(true);

            AnimatorController controller = ControllerOf(animator);
            Add(result, controller);
            why = animator == null ? "No Animator on this object or its children: type the parameter name."
                : controller == null ? $"{animator.name}'s Animator has no controller: type the parameter name." : null;
            return result;
        }

        private static void Add(List<AnimatorController> list, AnimatorController controller) {
            if (controller != null && !list.Contains(controller)) list.Add(controller);
        }

        private static AnimatorController AnimatorOf(AIAgent agent, Animator fallback) {
            Animator animator = agent.animator != null ? agent.animator : agent.GetComponentInChildren<Animator>(true);
            return ControllerOf(animator != null ? animator : fallback);
        }

        //An override controller swaps clips, not parameters: read the controller it overrides
        private static AnimatorController ControllerOf(Animator animator) {
            if (animator == null) return null;
            RuntimeAnimatorController runtime = animator.runtimeAnimatorController;
            for (int guard = 0; runtime is AnimatorOverrideController over && guard < 8; guard++) runtime = over.runtimeAnimatorController;
            return runtime as AnimatorController;
        }

        //AI Agents in open scenes and in prefabs whose tree is `tree` or runs it as a subtree (cached for a moment)
        private static readonly Dictionary<BehaviorTreeAsset, (double time, List<AIAgent> agents)> s_running =
            new Dictionary<BehaviorTreeAsset, (double, List<AIAgent>)>();
        private static List<AIAgent> s_prefabAgents;

        [InitializeOnLoadMethod]
        private static void WatchProject() {
            EditorApplication.projectChanged += () => { s_prefabAgents = null; s_running.Clear(); };
            EditorApplication.hierarchyChanged += s_running.Clear;
        }

        private static List<AIAgent> AgentsRunning(BehaviorTreeAsset tree) {
            double now = EditorApplication.timeSinceStartup;
            if (s_running.TryGetValue(tree, out var cached) && now - cached.time < 2.0) return cached.agents;

            if (s_prefabAgents == null) {
                s_prefabAgents = new List<AIAgent>();
                foreach (string guid in AssetDatabase.FindAssets("t:Prefab")) {
                    var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(AssetDatabase.GUIDToAssetPath(guid));
                    if (prefab != null) s_prefabAgents.AddRange(prefab.GetComponentsInChildren<AIAgent>(true));
                }
            }

            IEnumerable<AIAgent> all = Object.FindObjectsByType<AIAgent>(FindObjectsInactive.Include, FindObjectsSortMode.None).Concat(s_prefabAgents);
            List<AIAgent> agents = all.Where(a => a != null && a.behaviorTree != null &&
                                                  (a.behaviorTree == tree || a.behaviorTree.RunsSubtree(tree))).ToList();
            s_running[tree] = (now, agents);
            return agents;
        }
    }
}
