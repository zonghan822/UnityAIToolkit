using UnityEditor;
using UnityEngine;

namespace AIToolkit.Common.Editor {

    //Small IMGUI building blocks shared by the team's editor tools, so they look and behave alike.
    public static class ToolGUI {

        public static readonly Color Neutral = new Color(0.35f, 0.35f, 0.35f);
        public static readonly Color Danger = new Color(0.95f, 0.32f, 0.32f);

        //A stable, distinct colour per category index (branch, slot, team...). Negative = Neutral.
        public static Color CategoryColor(int index) {
            if (index < 0) return Neutral;
            float hue = (0.33f + index * 0.13f) % 1f;
            return Color.HSVToRGB(hue, 0.6f, 0.9f);
        }

        //Outline drawn just outside `r`
        public static void DrawBorder(Rect r, float thickness, Color color) {
            EditorGUI.DrawRect(new Rect(r.x - thickness, r.y - thickness, r.width + thickness * 2f, thickness), color);
            EditorGUI.DrawRect(new Rect(r.x - thickness, r.yMax, r.width + thickness * 2f, thickness), color);
            EditorGUI.DrawRect(new Rect(r.x - thickness, r.y, thickness, r.height), color);
            EditorGUI.DrawRect(new Rect(r.xMax, r.y, thickness, r.height), color);
        }

        //Bold heading with a faint rule underneath, for GUILayout panels
        public static void Section(string title) {
            GUILayout.Space(8f);
            EditorGUILayout.LabelField(title, EditorStyles.boldLabel);
            Rect r = GUILayoutUtility.GetRect(10f, 1f);
            EditorGUI.DrawRect(r, new Color(1f, 1f, 1f, 0.1f));
            GUILayout.Space(2f);
        }
    }

    //An on/off setting remembered per user (EditorPrefs), e.g. a Scene view overlay toggle.
    //Changing it repaints the Scene view so overlays update straight away.
    public sealed class EditorPrefToggle {
        private readonly string m_key;
        private readonly bool m_default;

        public EditorPrefToggle(string key, bool defaultValue = true) {
            m_key = key;
            m_default = defaultValue;
        }

        public bool Value {
            get => EditorPrefs.GetBool(m_key, m_default);
            set {
                if (Value == value) return;
                EditorPrefs.SetBool(m_key, value);
                SceneView.RepaintAll();
            }
        }
    }

    //Limits how often a window repaints itself while the game is playing.
    //Call Tick from EditorApplication.update; it returns true when a repaint is due.
    public struct PlayModeRepaintTimer {
        private double m_last;

        public bool Tick(double intervalSeconds) {
            if (!Application.isPlaying || EditorApplication.timeSinceStartup - m_last <= intervalSeconds) return false;
            m_last = EditorApplication.timeSinceStartup;
            return true;
        }
    }
}
