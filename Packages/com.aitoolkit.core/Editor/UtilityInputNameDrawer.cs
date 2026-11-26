using System.Linq;
using UnityEditor;
using UnityEngine;

namespace AIToolkit.Editor {

    //[UtilityInputName] string fields (a Utility Consideration's Key, Keep Distance's Distance From Input): the text field
    //plus a ▾ button listing every registered Custom input (UtilityInputs.Names), and a warning icon when the name
    //typed isn't registered (it would read 0). Inputs registered only in Play Mode show up once you press Play; mark the
    //registering method [InitializeOnLoadMethod] too to have them listed while editing.
    [CustomPropertyDrawer(typeof(UtilityInputNameAttribute))]
    public class UtilityInputNameDrawer : PropertyDrawer {
        private const float ButtonWidth = 20f;
        private const float IconWidth = 18f;

        public override void OnGUI(Rect position, SerializedProperty property, GUIContent label) {
            if (property.propertyType != SerializedPropertyType.String) {
                EditorGUI.LabelField(position, label.text, "Use [UtilityInputName] on a string");
                return;
            }

            var attr = (UtilityInputNameAttribute)attribute;
            if (attr.onlyWhenCustom && !InputIsCustom(property)) {
                EditorGUI.PropertyField(position, property, label);
                return;
            }

            string[] names = UtilityInputs.Names.OrderBy(n => n).ToArray();
            string value = property.stringValue;
            bool unknown = !string.IsNullOrEmpty(value) && names.Length > 0 && !UtilityInputs.IsRegistered(value);

            EditorGUI.BeginProperty(position, label, property);
            Rect field = new Rect(position.x, position.y, position.width - ButtonWidth - (unknown ? IconWidth : 0f), position.height);
            Rect icon = new Rect(field.xMax, position.y, IconWidth, position.height);
            Rect button = new Rect(position.xMax - ButtonWidth, position.y, ButtonWidth, position.height);

            EditorGUI.BeginChangeCheck();
            string typed = EditorGUI.TextField(field, label, value);
            if (EditorGUI.EndChangeCheck()) property.stringValue = typed;

            if (unknown) {
                GUIContent warn = EditorGUIUtility.IconContent("console.warnicon.sm");
                warn.tooltip = $"No utility input named \"{value}\" is registered, so it reads 0. Pick one from the list (▾).";
                GUI.Label(icon, warn);
            }

            var buttonContent = new GUIContent("▾", names.Length > 0 ? "Pick a registered Custom input" : "No Custom inputs registered yet");
            if (GUI.Button(button, buttonContent, EditorStyles.miniButton)) ShowMenu(property, names);
            EditorGUI.EndProperty();
        }

        //The sibling `input` field (Utility Consideration) is set to Custom
        private static bool InputIsCustom(SerializedProperty property) {
            string path = property.propertyPath;
            int dot = path.LastIndexOf('.');
            string inputPath = dot >= 0 ? path.Substring(0, dot + 1) + "input" : "input";
            SerializedProperty input = property.serializedObject.FindProperty(inputPath);
            return input == null || input.propertyType != SerializedPropertyType.Enum || input.intValue == (int)UtilityInput.Custom;
        }

        private static void ShowMenu(SerializedProperty property, string[] names) {
            var menu = new GenericMenu();
            if (names.Length == 0) {
                menu.AddDisabledItem(new GUIContent("No Custom inputs registered (UtilityInputs.Register)"));
            }
            else {
                //the callback runs after this GUI pass, so it finds the property again by path
                SerializedObject so = property.serializedObject;
                string path = property.propertyPath;
                string current = property.stringValue;
                foreach (string name in names) {
                    string picked = name;
                    //'/' would make a submenu in GenericMenu ("Distance / Range"): show it with a lookalike slash
                    menu.AddItem(new GUIContent(name.Replace("/", "∕")), name == current, () => {
                        so.Update();
                        SerializedProperty p = so.FindProperty(path);
                        if (p == null) return;
                        p.stringValue = picked;
                        so.ApplyModifiedProperties();
                    });
                }
            }
            menu.ShowAsContext();
        }
    }
}
