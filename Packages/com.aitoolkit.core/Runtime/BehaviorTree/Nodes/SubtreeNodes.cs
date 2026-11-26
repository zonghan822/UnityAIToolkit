using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;

namespace AIToolkit {

    //Runs another Behavior Tree asset here, as if its nodes were part of this tree. When an agent starts, its copy of
    //the tree gets a copy of the subtree under this node, so the subtree shares the agent's blackboard, and its nodes
    //show up in the AI Debugger and the event log like any other. Edit the subtree once and every tree using it changes.
    //Overrides change some of the subtree's values for this use only, e.g. a longer range (like prefab overrides).
    //Right-click a branch in the Behavior Editor > Save as Subtree to make one.
    [Serializable]
    [BTNodeInfo("Subtree/Run Subtree", "Runs another Behavior Tree asset here and returns what it returns. The subtree uses this agent and its blackboard. Edit the subtree asset once and every tree that runs it changes; Overrides change its values for this use only.")]
    public class RunSubtree : DecoratorNode {
        [Tooltip("The Behavior Tree asset to run here")]
        public BehaviorTreeAsset subtree;

        //Values in the subtree changed for this use only. Edited in the Behavior Editor's Overrides section.
        [HideInInspector] public List<SubtreeOverride> overrides = new List<SubtreeOverride>();

        //Its child is added at runtime (the subtree's root), not in the editor
        public override int MaxChildren => 0;

        public override string DefaultName => subtree != null ? subtree.name : "Run Subtree";

        public override string Summary {
            get {
                if (subtree == null) return "No subtree set";
                int count = overrides != null ? overrides.Count : 0;
                return count > 0 ? $"Subtree, {count} override{(count == 1 ? "" : "s")}" : $"Subtree, {subtree.nodes.Count} nodes";
            }
        }

        protected override NodeState OnUpdate() => Child != null ? Child.Tick() : NodeState.Failure;

        public SubtreeOverride FindOverride(string nodeGuid, string field) {
            if (overrides == null) return null;
            foreach (SubtreeOverride o in overrides) {
                if (o != null && o.nodeGuid == nodeGuid && o.field == field) return o;
            }
            return null;
        }

        //Sets the overridden values on this node's copies of the subtree's nodes (matched by their guid in the subtree)
        public void ApplyOverrides(IEnumerable<BTNode> copies) {
            if (overrides == null || overrides.Count == 0) return;
            foreach (BTNode copy in copies) {
                if (copy == null) continue;
                foreach (SubtreeOverride o in overrides) {
                    if (o == null || o.nodeGuid != copy.sourceGuid) continue;
                    FieldInfo field = SubtreeValues.Field(copy.GetType(), o.field);
                    if (field != null && SubtreeValues.TryRead(field, o.json, out object value)) field.SetValue(copy, value);
                }
            }
        }
    }

    //One value changed for one use of a subtree
    [Serializable]
    public class SubtreeOverride {
        public string nodeGuid;     //the node, by its guid in the subtree
        public string field;        //its field, e.g. "range"
        public string json;         //the value used here instead, e.g. {"v":12.0}
    }

    //Which node settings an override can change, and turning them into text and back
    public static class SubtreeValues {
        private static readonly Dictionary<Type, List<FieldInfo>> s_fields = new Dictionary<Type, List<FieldInfo>>();

        //A node's own settings (not title, comment or links): serialized, shown in the Inspector, and plain values
        //(numbers, text, enums, vectors, curves, lists of those...). Asset and object references are left out.
        public static IReadOnlyList<FieldInfo> OverridableFields(Type nodeType) {
            if (s_fields.TryGetValue(nodeType, out List<FieldInfo> list)) return list;

            var chain = new List<Type>();
            for (Type t = nodeType; t != null && t != typeof(BTNode); t = t.BaseType) chain.Insert(0, t);

            list = new List<FieldInfo>();
            foreach (Type t in chain) {
                foreach (FieldInfo f in t.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly)) {
                    if (f.IsNotSerialized || !(f.IsPublic || f.IsDefined(typeof(SerializeField), true))) continue;
                    if (f.IsDefined(typeof(HideInInspector), true) || f.IsDefined(typeof(SerializeReference), true)) continue;
                    if (RefersToObjects(f.FieldType)) continue;
                    list.Add(f);
                }
            }
            s_fields[nodeType] = list;
            return list;
        }

        public static FieldInfo Field(Type nodeType, string name) {
            foreach (FieldInfo f in OverridableFields(nodeType)) {
                if (f.Name == name) return f;
            }
            return null;
        }

        public static string Write(FieldInfo field, object value) {
            object box = Activator.CreateInstance(typeof(Box<>).MakeGenericType(field.FieldType));
            box.GetType().GetField("v").SetValue(box, value);
            return JsonUtility.ToJson(box);
        }

        public static bool TryRead(FieldInfo field, string json, out object value) {
            value = null;
            if (string.IsNullOrEmpty(json)) return false;
            try {
                object box = JsonUtility.FromJson(json, typeof(Box<>).MakeGenericType(field.FieldType));
                value = box.GetType().GetField("v").GetValue(box);
                return true;
            }
            catch (ArgumentException) {
                return false;
            }
        }

        private static bool RefersToObjects(Type t) {
            if (typeof(UnityEngine.Object).IsAssignableFrom(t)) return true;
            if (t.IsArray) return RefersToObjects(t.GetElementType());
            if (t.IsGenericType && t.GetGenericTypeDefinition() == typeof(List<>)) return RefersToObjects(t.GetGenericArguments()[0]);
            return false;
        }

        [Serializable]
        private class Box<T> {
            public T v;
        }
    }
}
