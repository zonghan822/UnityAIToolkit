using UnityEditor;
using UnityEngine;

namespace AIToolkit.Simulation.Editor {

    //The Simulator object only exists while simulating; point at where it's set up
    [CustomEditor(typeof(Simulator))]
    public class SimulatorInspector : UnityEditor.Editor {
        public override void OnInspectorGUI() {
            var sim = (Simulator)target;
            if (sim.Profile == null) {
                EditorGUILayout.HelpBox("A Simulator object from an older version. It's no longer needed: the Simulator creates itself " +
                                        "when you Play in Simulation Mode. Delete this object and set the scene up in the Simulator window.", MessageType.Warning);
            }
            else {
                EditorGUILayout.HelpBox("Created for this simulation. It goes away when Play stops.", MessageType.None);
                using (new EditorGUI.DisabledScope(true)) EditorGUILayout.ObjectField("Simulation", sim.Profile, typeof(SimulatorProfile), false);
            }
            if (GUILayout.Button("Open Simulator Window", GUILayout.Height(24f))) SimulatorWindow.Open();
        }
    }

    [CustomEditor(typeof(SimulatorProfile))]
    public class SimulatorProfileInspector : UnityEditor.Editor {
        public override void OnInspectorGUI() {
            var profile = (SimulatorProfile)target;
            string scene = string.IsNullOrEmpty(profile.scenePath) ? "(no scene)" : System.IO.Path.GetFileNameWithoutExtension(profile.scenePath);
            EditorGUILayout.HelpBox($"Simulation for the scene {scene}: {profile.players.Count} player(s). " +
                                    "Players and their instructions are set up in the Simulator window.", MessageType.None);
            if (GUILayout.Button("Open Simulator Window", GUILayout.Height(24f))) SimulatorWindow.Open();
            GUILayout.Space(6f);
            DrawDefaultInspector();
        }
    }
}
