using System;
using UnityEditor;
using UnityEngine;

namespace AIToolkit.Common.Editor {

    //Runs an overlay's DebugDraw code in the Scene view and/or the Game view, each with its own on/off switch
    //(remembered per user). Register once, from an [InitializeOnLoad] class.
    [InitializeOnLoad]
    public static class DebugDrawViews {
        private static readonly EditorPrefToggle s_scene = new EditorPrefToggle("AIToolkit.DebugDraw.SceneView", true);
        private static readonly EditorPrefToggle s_game = new EditorPrefToggle("AIToolkit.DebugDraw.GameView", false);
        private static readonly HandlesTarget s_handles = new HandlesTarget();
        private const string OcclusionKey = "AIToolkit.DebugDraw.ThroughWalls";

        static DebugDrawViews() {
            GameViewDebugDraw.Enabled = s_game.Value;
            GameViewDebugDraw.Occlusion = (DebugDrawOcclusion)EditorPrefs.GetInt(OcclusionKey, (int)DebugDrawOcclusion.Hidden);
            //Changed from game code too (e.g. a hotkey while playing)
            GameViewDebugDraw.EnabledChanged += on => s_game.Value = on;
        }

        public static bool ShowInSceneView {
            get => s_scene.Value;
            set => s_scene.Value = value;
        }

        public static bool ShowInGameView {
            get => GameViewDebugDraw.Enabled;
            set => GameViewDebugDraw.Enabled = value;
        }

        //Game view: whether walls hide the lines and shapes
        public static DebugDrawOcclusion Occlusion {
            get => GameViewDebugDraw.Occlusion;
            set {
                GameViewDebugDraw.Occlusion = value;
                EditorPrefs.SetInt(OcclusionKey, (int)value);
            }
        }

        private static readonly GUIContent[] s_occlusionNames = {
            new GUIContent("Hidden", "Walls hide debug lines, like real objects"),
            new GUIContent("Shown", "Lines always show on top")
        };

        public static event Action Changed;

        //`draw` is called for each view that's switched on; it draws with DebugDraw
        public static void Register(Action draw) {
            SceneView.duringSceneGui += view => {
                if (!ShowInSceneView) return;
                using (DebugDraw.Into(s_handles, false)) draw();
            };
            GameViewDebugDraw.Draw += draw;
        }

        //Where to draw, for a window's side panel: Game View / Scene View buttons and the Through Walls choice
        public static void ViewControls() {
            using (new GUILayout.HorizontalScope()) {
                bool game = ToggleButton(ShowInGameView, new GUIContent("Game View", "Draw the debug overlay in the Game view while playing"));
                bool scene = ToggleButton(ShowInSceneView, new GUIContent("Scene View", "Draw the debug overlay in the Scene view"));
                if (game != ShowInGameView) {
                    ShowInGameView = game;
                    Changed?.Invoke();
                }
                if (scene != ShowInSceneView) {
                    ShowInSceneView = scene;
                    Changed?.Invoke();
                }
            }
            using (new EditorGUI.DisabledScope(!ShowInGameView)) {
                float prevWidth = EditorGUIUtility.labelWidth;
                EditorGUIUtility.labelWidth = 90f;
                int occlusion = EditorGUILayout.Popup(new GUIContent("Through walls", "Game view: whether walls hide debug lines behind them"),
                                                      (int)Occlusion, s_occlusionNames);
                EditorGUIUtility.labelWidth = prevWidth;
                if (occlusion != (int)Occlusion) {
                    Occlusion = (DebugDrawOcclusion)occlusion;
                    Changed?.Invoke();
                }
            }
        }

        //An on/off button that's highlighted while on, for rows of options
        public static bool ToggleButton(bool on, GUIContent content) {
            Color prev = GUI.backgroundColor;
            if (on) GUI.backgroundColor = new Color(0.45f, 0.75f, 1f);
            bool result = GUILayout.Toggle(on, content, EditorStyles.miniButton, GUILayout.MinWidth(40f));
            GUI.backgroundColor = prev;
            return result;
        }

        //DebugDraw into the Scene view
        private sealed class HandlesTarget : IDebugDrawTarget {
            private GUIStyle m_box, m_small;

            public void Line(Vector3 a, Vector3 b, Color color, float width) {
                Handles.color = color;
                Handles.DrawLine(a, b, width);
            }

            public void DottedLine(Vector3 a, Vector3 b, Color color, float dash) {
                Handles.color = color;
                Handles.DrawDottedLine(a, b, dash);
            }

            public void Triangle(Vector3 a, Vector3 b, Vector3 c, Color color) {
                Handles.color = color;
                Handles.DrawAAConvexPolygon(a, b, c);
            }

            public void Label(Vector3 position, string richText, Color tint, bool small) {
                if (m_box == null) {
                    m_box = new GUIStyle(EditorStyles.helpBox) { richText = true, alignment = TextAnchor.MiddleCenter, fontSize = 11 };
                    m_small = new GUIStyle(EditorStyles.miniLabel) { richText = true };
                }
                Color prev = GUI.color;
                GUI.color = tint;
                Handles.Label(position, richText, small ? m_small : m_box);
                GUI.color = prev;
            }
        }
    }
}
