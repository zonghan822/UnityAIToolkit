using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEditor;
using UnityEngine;

namespace AIToolkit.Editor {

    //The Overrides section of a Run Subtree node in the Behavior Editor: every setting of every node in its subtree,
    //each with a tick box. Ticked values are used for this Run Subtree only; the rest follow the subtree asset.
    internal static class SubtreeOverridesGUI {
        private class Scratch {
            public SubtreeOverrideScratch holder;
            public SerializedObject so;
        }

        private static readonly Dictionary<string, Scratch> s_scratch = new Dictionary<string, Scratch>();
        private static readonly Dictionary<string, bool> s_open = new Dictionary<string, bool>();
        private static GUIStyle s_changedLabel;

        //`runProp`: the Run Subtree node's property in the open tree's SerializedObject. Edits go through it,
        //so they get Undo and are pushed to playing agents like any other parameter.
        public static void Draw(RunSubtree run, SerializedProperty runProp) {
            GUILayout.Space(6f);
            EditorGUILayout.LabelField(new GUIContent("Overrides", "Change the subtree's values for this use only. Everything you leave unticked follows the subtree asset."), EditorStyles.boldLabel);
            if (run.subtree == null) {
                EditorGUILayout.HelpBox("Pick a subtree first.", MessageType.None);
                return;
            }
            if (s_changedLabel == null) s_changedLabel = new GUIStyle(EditorStyles.foldout) { fontStyle = FontStyle.Bold };

            SerializedProperty list = runProp.FindPropertyRelative("overrides");
            GUILayout.Label("Tick a value to change it here only. Unticked values follow the subtree.", EditorStyles.wordWrappedMiniLabel);

            var listed = new HashSet<string>();
            foreach (BTNode source in InTreeOrder(run.subtree)) {
                IReadOnlyList<FieldInfo> fields = SubtreeValues.OverridableFields(source.GetType());
                if (fields.Count == 0) continue;
                listed.Add(source.guid);

                int changed = 0;
                foreach (FieldInfo f in fields) if (IndexOf(list, source.guid, f.Name) >= 0) changed++;

                string key = run.guid + "/" + source.guid;
                if (!s_open.TryGetValue(key, out bool open)) open = changed > 0;
                string title = source.DisplayName + (changed > 0 ? $"  ({changed} changed)" : "");
                open = EditorGUILayout.Foldout(open, title, true, changed > 0 ? s_changedLabel : EditorStyles.foldout);
                s_open[key] = open;
                if (!open) continue;

                Scratch scratch = ScratchFor(key, source, run);
                EditorGUI.indentLevel++;
                foreach (FieldInfo f in fields) DrawField(list, source, f, scratch);
                EditorGUI.indentLevel--;
            }

            DrawUnused(run, list, listed);
        }

        private static void DrawField(SerializedProperty list, BTNode source, FieldInfo field, Scratch scratch) {
            SerializedProperty value = scratch.so.FindProperty("node." + field.Name);
            if (value == null) return;

            int index = IndexOf(list, source.guid, field.Name);
            bool on = index >= 0;

            bool changed;
            bool nowOn;
            using (new GUILayout.HorizontalScope()) {
                nowOn = EditorGUILayout.Toggle(on, GUILayout.Width(28f));
                using (new EditorGUI.DisabledScope(!on)) {
                    EditorGUI.BeginChangeCheck();
                    EditorGUILayout.PropertyField(value, new GUIContent(ObjectNames.NicifyVariableName(field.Name), Tooltip(field)), true);
                    changed = EditorGUI.EndChangeCheck();
                }
            }

            if (nowOn && !on) {
                //Starts from the subtree's value
                list.arraySize++;
                SerializedProperty added = list.GetArrayElementAtIndex(list.arraySize - 1);
                added.FindPropertyRelative("nodeGuid").stringValue = source.guid;
                added.FindPropertyRelative("field").stringValue = field.Name;
                added.FindPropertyRelative("json").stringValue = SubtreeValues.Write(field, field.GetValue(source));
            }
            else if (!nowOn && on) {
                list.DeleteArrayElementAtIndex(index);
            }
            else if (on && changed) {
                scratch.so.ApplyModifiedPropertiesWithoutUndo();
                list.GetArrayElementAtIndex(index).FindPropertyRelative("json").stringValue =
                    SubtreeValues.Write(field, field.GetValue(scratch.holder.node));
            }
        }

        //Overrides for nodes or settings no longer in the subtree (deleted or renamed there)
        private static void DrawUnused(RunSubtree run, SerializedProperty list, HashSet<string> listed) {
            int unused = 0;
            for (int i = 0; i < list.arraySize; i++) {
                if (!IsUsed(run, list.GetArrayElementAtIndex(i), listed)) unused++;
            }
            if (unused == 0) return;

            EditorGUILayout.HelpBox($"{unused} override(s) are for nodes or settings that are no longer in the subtree.", MessageType.Warning);
            if (GUILayout.Button("Remove Unused Overrides")) {
                for (int i = list.arraySize - 1; i >= 0; i--) {
                    if (!IsUsed(run, list.GetArrayElementAtIndex(i), listed)) list.DeleteArrayElementAtIndex(i);
                }
            }
        }

        private static bool IsUsed(RunSubtree run, SerializedProperty entry, HashSet<string> listed) {
            string guid = entry.FindPropertyRelative("nodeGuid").stringValue;
            BTNode node = listed.Contains(guid) ? run.subtree.FindNode(guid) : null;
            return node != null && SubtreeValues.Field(node.GetType(), entry.FindPropertyRelative("field").stringValue) != null;
        }

        //A copy of the subtree node with this use's overrides applied, refreshed every draw
        private static Scratch ScratchFor(string key, BTNode source, RunSubtree run) {
            if (!s_scratch.TryGetValue(key, out Scratch scratch) || scratch.holder == null || scratch.holder.node == null
                || scratch.holder.node.GetType() != source.GetType()) {
                var holder = ScriptableObject.CreateInstance<SubtreeOverrideScratch>();
                holder.hideFlags = HideFlags.HideAndDontSave;
                holder.node = (BTNode)Activator.CreateInstance(source.GetType());
                scratch = new Scratch { holder = holder, so = new SerializedObject(holder) };
                s_scratch[key] = scratch;
            }

            BTNode copy = scratch.holder.node;
            JsonUtility.FromJsonOverwrite(JsonUtility.ToJson(source), copy);
            copy.sourceGuid = source.guid;
            run.ApplyOverrides(new[] { copy });
            scratch.so.Update();
            return scratch;
        }

        private static int IndexOf(SerializedProperty list, string nodeGuid, string field) {
            for (int i = 0; i < list.arraySize; i++) {
                SerializedProperty e = list.GetArrayElementAtIndex(i);
                if (e.FindPropertyRelative("nodeGuid").stringValue == nodeGuid && e.FindPropertyRelative("field").stringValue == field) return i;
            }
            return -1;
        }

        //Root first, then down each branch left to right, as they run
        private static IEnumerable<BTNode> InTreeOrder(BehaviorTreeAsset tree) {
            var seen = new HashSet<BTNode>();
            var stack = new Stack<BTNode>();
            if (tree.Root != null) stack.Push(tree.Root);
            while (stack.Count > 0) {
                BTNode n = stack.Pop();
                if (n == null || !seen.Add(n)) continue;
                yield return n;
                for (int i = n.childGuids.Count - 1; i >= 0; i--) stack.Push(tree.FindNode(n.childGuids[i]));
            }
        }

        private static string Tooltip(FieldInfo field) {
            var attribute = (TooltipAttribute)Attribute.GetCustomAttribute(field, typeof(TooltipAttribute));
            return attribute != null ? attribute.tooltip : "";
        }
    }
}
