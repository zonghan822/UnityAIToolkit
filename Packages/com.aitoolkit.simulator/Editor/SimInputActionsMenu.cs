using System;
using System.Collections.Generic;
using System.Linq;
using AIToolkit;
using AIToolkit.Editor;
using UnityEditor;
using UnityEngine;
using UnityEngine.InputSystem;

namespace AIToolkit.Simulation.Editor {

    //The game's input actions, for behavior trees: an "Input Actions" submenu in the Behavior Editor's Add menu
    //with a ready-made node per action (Press Action for buttons, Set Action Value for sticks and axes), and a
    //dropdown for action-name fields. Read from every Input Actions asset in the project (and the project-wide
    //actions), so actions a game adds show up without any code.
    [InitializeOnLoad]
    public static class SimInputActionsMenu {
        private static List<InputActionAsset> s_assets;

        static SimInputActionsMenu() {
            BehaviorEditorMenu.AddProvider(Presets);
            EditorApplication.projectChanged += () => s_assets = null;
        }

        //Project-wide actions first, then every Input Actions asset under Assets
        public static List<InputActionAsset> Assets {
            get {
                if (s_assets != null && s_assets.All(a => a != null)) return s_assets;
                var list = new List<InputActionAsset>();
                if (InputSystem.actions != null) list.Add(InputSystem.actions);
                foreach (string guid in AssetDatabase.FindAssets("t:InputActionAsset", new[] { "Assets" })) {
                    var asset = AssetDatabase.LoadAssetAtPath<InputActionAsset>(AssetDatabase.GUIDToAssetPath(guid));
                    if (asset != null && !list.Contains(asset)) list.Add(asset);
                }
                s_assets = list.Where(a => a.actionMaps.Count > 0).ToList();
                return s_assets;
            }
        }

        //Button actions get pressed; sticks, axes and other values get held
        public static bool IsButton(InputAction a) =>
            a.type == InputActionType.Button || (a.type == InputActionType.PassThrough && a.expectedControlType == "Button");

        public static string KindOf(InputAction a) =>
            IsButton(a) ? "Button" : !string.IsNullOrEmpty(a.expectedControlType) ? a.expectedControlType : a.type.ToString();

        //What a node saves: the name, or "Map/Action" when two maps in the asset share the name
        public static string SavedName(InputAction a) {
            InputActionAsset asset = a.actionMap.asset;
            int same = asset != null ? asset.actionMaps.Sum(m => m.actions.Count(o => string.Equals(o.name, a.name, StringComparison.OrdinalIgnoreCase))) : 1;
            return same > 1 ? $"{a.actionMap.name}/{a.name}" : a.name;
        }

        private static IEnumerable<BTNodePreset> Presets() {
            List<InputActionAsset> assets = Assets;
            foreach (InputActionAsset asset in assets) {
                foreach (InputActionMap map in asset.actionMaps) {
                    foreach (InputAction action in map.actions) {
                        string path = "Input Actions/";
                        if (assets.Count > 1) path += Clean(asset.name) + "/";
                        if (asset.actionMaps.Count > 1) path += Clean(map.name) + "/";
                        path += $"{Clean(action.name)}  ({KindOf(action)})";

                        string saved = SavedName(action);
                        string title = action.name;
                        if (IsButton(action)) {
                            yield return new BTNodePreset(path, typeof(PressAction), n => {
                                var p = (PressAction)n;
                                p.action = saved;
                                p.title = title;
                            });
                        }
                        else {
                            bool twoD = action.expectedControlType == "Vector2" || action.expectedControlType == "Stick" || action.expectedControlType == "Dpad";
                            yield return new BTNodePreset(path, typeof(SetActionValue), n => {
                                var v = (SetActionValue)n;
                                v.action = saved;
                                v.title = title;
                                v.value = twoD ? new Vector2(0f, 1f) : new Vector2(1f, 0f);
                            });
                        }
                    }
                }
            }
        }

        //Menu paths treat / as a submenu and & % # _ as shortcuts
        private static string Clean(string s) => (s ?? "").Replace('/', '-').Replace("&", "and").Replace("%", "").Replace("#", "");
    }


    //Dropdown of the game's input actions for fields marked [InputActionName]. Every action is listed under each
    //Input Actions asset it's in (several assets often share names like Jump); picking any saves its name.
    [CustomPropertyDrawer(typeof(InputActionNameAttribute))]
    public class InputActionNameDrawer : PropertyDrawer {
        //A choice made in the menu, applied on the next repaint (inside the inspector's change check, so
        //undo and pushing edits to running agents work as for any other field)
        private static SerializedObject s_pendingObject;
        private static string s_pendingPath, s_pendingValue;

        public override void OnGUI(Rect rect, SerializedProperty property, GUIContent label) {
            if (property.propertyType != SerializedPropertyType.String) {
                EditorGUI.PropertyField(rect, property, label);
                return;
            }

            var filter = (InputActionNameAttribute)attribute;
            List<InputActionAsset> assets = SimInputActionsMenu.Assets;
            if (assets.Count == 0) {
                EditorGUI.PropertyField(rect, property, label);   //no Input Actions in the project: type the name
                return;
            }

            label = EditorGUI.BeginProperty(rect, label, property);
            if (s_pendingObject == property.serializedObject && s_pendingPath == property.propertyPath) {
                property.stringValue = s_pendingValue;
                GUI.changed = true;
                s_pendingObject = null;
            }

            string current = property.stringValue;
            InputAction shownAction = null;
            var menu = new GenericMenu();
            menu.AddItem(new GUIContent("(none)"), string.IsNullOrEmpty(current), () => Pick(property, ""));
            menu.AddSeparator("");

            foreach (InputActionAsset asset in assets) {
                foreach (InputActionMap map in asset.actionMaps) {
                    foreach (InputAction a in map.actions) {
                        bool button = SimInputActionsMenu.IsButton(a);
                        if (filter.onlyType == InputActionType.Button && !button) continue;
                        if (filter.valuesOnly && button) continue;

                        string saved = SimInputActionsMenu.SavedName(a);
                        bool on = string.Equals(saved, current, StringComparison.OrdinalIgnoreCase);
                        if (on && shownAction == null) shownAction = a;
                        string path = (assets.Count > 1 ? Clean(asset.name) + "/" : "") + (asset.actionMaps.Count > 1 ? Clean(map.name) + "/" : "") +
                                      $"{Clean(a.name)}  ({SimInputActionsMenu.KindOf(a)})";
                        menu.AddItem(new GUIContent(path), on, () => Pick(property, saved));
                    }
                }
            }

            string shown = string.IsNullOrEmpty(current) ? "(none)"
                : shownAction != null ? $"{current}  ({SimInputActionsMenu.KindOf(shownAction)})"
                : $"{current}  (not found)";

            Rect field = EditorGUI.PrefixLabel(rect, label);
            if (EditorGUI.DropdownButton(field, new GUIContent(shown), FocusType.Keyboard)) menu.DropDown(field);
            EditorGUI.EndProperty();
        }

        private static void Pick(SerializedProperty property, string value) {
            s_pendingObject = property.serializedObject;
            s_pendingPath = property.propertyPath;
            s_pendingValue = value;
            UnityEditorInternal.InternalEditorUtility.RepaintAllViews();
        }

        //Menu paths treat / as a submenu and & % # _ as shortcuts
        private static string Clean(string s) => (s ?? "").Replace('/', '-').Replace("&", "and").Replace("%", "").Replace("#", "");
    }
}
