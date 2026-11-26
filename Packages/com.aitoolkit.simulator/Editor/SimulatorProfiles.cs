using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace AIToolkit.Simulation.Editor {

    //Finds each scene's Simulation asset (matched by the scene's GUID, so moving or renaming the scene is fine),
    //and tells the Simulator how to find them while playing in the Editor.
    [InitializeOnLoad]
    public static class SimulatorProfiles {
        private static readonly Dictionary<string, SimulatorProfile> s_byScene = new Dictionary<string, SimulatorProfile>();
        private static bool s_stale = true;

        static SimulatorProfiles() {
            Simulator.ProfileFinder = ForScene;
            EditorApplication.projectChanged += () => s_stale = true;
        }

        public static SimulatorProfile ForScene(Scene scene) => scene.IsValid() ? ForScenePath(scene.path) : null;

        public static SimulatorProfile ForScenePath(string scenePath) {
            if (string.IsNullOrEmpty(scenePath)) return null;
            string guid = AssetDatabase.AssetPathToGUID(scenePath);
            if (string.IsNullOrEmpty(guid)) return null;

            if (s_stale) Rebuild();
            if (s_byScene.TryGetValue(guid, out SimulatorProfile p) && p == null) {
                Rebuild();   //deleted since
                s_byScene.TryGetValue(guid, out p);
            }
            if (p != null && p.scenePath != scenePath) {
                p.scenePath = scenePath;
                EditorUtility.SetDirty(p);
            }
            return p;
        }

        public static IEnumerable<SimulatorProfile> All() {
            if (s_stale) Rebuild();
            return s_byScene.Values.Where(p => p != null);
        }

        private static void Rebuild() {
            s_byScene.Clear();
            foreach (string guid in AssetDatabase.FindAssets("t:" + nameof(SimulatorProfile))) {
                var p = AssetDatabase.LoadAssetAtPath<SimulatorProfile>(AssetDatabase.GUIDToAssetPath(guid));
                if (p != null && !string.IsNullOrEmpty(p.sceneGuid) && !s_byScene.ContainsKey(p.sceneGuid)) s_byScene.Add(p.sceneGuid, p);
            }
            s_stale = false;
        }

        //"<Scene> Simulation.asset", next to the scene
        public static SimulatorProfile Create(Scene scene) {
            if (!scene.IsValid() || string.IsNullOrEmpty(scene.path)) return null;
            string folder = Path.GetDirectoryName(scene.path).Replace('\\', '/');
            string path = AssetDatabase.GenerateUniqueAssetPath($"{folder}/{scene.name} Simulation.asset");

            var profile = ScriptableObject.CreateInstance<SimulatorProfile>();
            profile.sceneGuid = AssetDatabase.AssetPathToGUID(scene.path);
            profile.scenePath = scene.path;
            AssetDatabase.CreateAsset(profile, path);
            AssetDatabase.SaveAssets();
            s_stale = true;
            return profile;
        }

        //Scene objects an asset can't point at directly: remember the path, plus an ID to follow renames
        public static SimSceneRef RefTo(GameObject go) {
            var r = SimSceneRef.To(go);
            if (go != null && !Application.isPlaying) r.editorId = GlobalObjectId.GetGlobalObjectIdSlow(go).ToString();
            return r;
        }

        private static readonly Dictionary<string, double> s_lastRepair = new Dictionary<string, double>();

        //Edit mode: the object, fixing the path if it was renamed or moved. False if the path changed.
        public static GameObject Resolve(SimSceneRef r, out bool pathChanged) {
            pathChanged = false;
            if (r == null || !r.IsSet) return null;
            GameObject go = r.Resolve();
            if (go != null || Application.isPlaying || string.IsNullOrEmpty(r.editorId)) return go;

            //Looking an object up by ID is slow, so not every repaint
            double now = EditorApplication.timeSinceStartup;
            if (s_lastRepair.TryGetValue(r.editorId, out double last) && now - last < 2.0) return null;
            s_lastRepair[r.editorId] = now;

            if (!GlobalObjectId.TryParse(r.editorId, out GlobalObjectId id)) return null;
            go = GlobalObjectId.GlobalObjectIdentifierToObjectSlow(id) as GameObject;
            if (go == null || !go.scene.IsValid()) return null;
            r.path = SimSceneRef.PathOf(go.transform);
            pathChanged = true;
            return go;
        }

        public static GameObject Resolve(SimSceneRef r) => Resolve(r, out _);

        //After a scene is saved for the first time its objects get stable IDs; record them
        public static void FillIds(SimulatorProfile profile) {
            foreach (SimPlayerSetup s in profile.players) {
                Fill(s.player);
                Fill(s.settings.view);
                foreach (SimSceneRef r in s.waypoints) Fill(r);
                foreach (SimSceneRef r in s.settings.watchOnly) Fill(r);
            }
            EditorUtility.SetDirty(profile);
        }

        private static void Fill(SimSceneRef r) {
            GameObject go = r != null ? r.Resolve() : null;
            if (go != null) r.editorId = GlobalObjectId.GetGlobalObjectIdSlow(go).ToString();
        }
    }

    //A scene object field for SimSceneRef
    [CustomPropertyDrawer(typeof(SimSceneRef))]
    public class SimSceneRefDrawer : PropertyDrawer {
        public override float GetPropertyHeight(SerializedProperty property, GUIContent label) => EditorGUIUtility.singleLineHeight;

        public override void OnGUI(Rect rect, SerializedProperty property, GUIContent label) {
            SerializedProperty path = property.FindPropertyRelative(nameof(SimSceneRef.path));
            SerializedProperty id = property.FindPropertyRelative(nameof(SimSceneRef.editorId));
            var r = new SimSceneRef { path = path.stringValue, editorId = id.stringValue };
            GameObject current = SimulatorProfiles.Resolve(r, out bool moved);
            if (moved) path.stringValue = r.path;

            label = EditorGUI.BeginProperty(rect, label, property);
            bool missing = current == null && r.IsSet;
            var content = new GUIContent(missing ? label.text + " (missing)" : label.text,
                missing ? $"Can't find \"{r.path}\" in the open scenes. {label.tooltip}" : $"{r.path}\n{label.tooltip}");

            EditorGUI.BeginChangeCheck();
            var picked = EditorGUI.ObjectField(rect, content, current, typeof(GameObject), true) as GameObject;
            if (EditorGUI.EndChangeCheck()) {
                if (picked != null && !picked.scene.IsValid()) {
                    Debug.LogWarning("[Simulator] Pick an object in the scene, not a prefab asset.");
                }
                else {
                    SimSceneRef set = SimulatorProfiles.RefTo(picked);
                    path.stringValue = set.path;
                    id.stringValue = set.editorId;
                }
            }
            EditorGUI.EndProperty();
        }
    }

    //Builds include the Simulation assets that have Simulate In Builds on (as preloaded assets, for the build only)
    internal class SimulatorBuildStep : IPreprocessBuildWithReport, IPostprocessBuildWithReport {
        public int callbackOrder => 0;

        public void OnPreprocessBuild(BuildReport report) {
            List<Object> preloaded = WithoutProfiles();
            foreach (SimulatorProfile p in SimulatorProfiles.All()) {
                string scenePath = AssetDatabase.GUIDToAssetPath(p.sceneGuid);
                if (!string.IsNullOrEmpty(scenePath) && p.scenePath != scenePath) {
                    p.scenePath = scenePath;
                    EditorUtility.SetDirty(p);
                }
                if (p.simulateInBuilds) preloaded.Add(p);
            }
            PlayerSettings.SetPreloadedAssets(preloaded.ToArray());
        }

        public void OnPostprocessBuild(BuildReport report) => PlayerSettings.SetPreloadedAssets(WithoutProfiles().ToArray());

        private static List<Object> WithoutProfiles() =>
            PlayerSettings.GetPreloadedAssets().Where(a => a != null && !(a is SimulatorProfile)).ToList();
    }
}
