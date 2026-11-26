using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace AIToolkit.Common.Editor {

    //Assets > AI Toolkit > Detach Variant From Base Prefabs: turns a prefab variant into a plain prefab with the same
    //contents, so the prefabs it was built on can be deleted. Keeps a link to a model it's built on (e.g. an FBX),
    //keeps its GUID, and fixes references to objects inside it (e.g. a spawner's enemyPrefab field).
    public static class PrefabDetacher {
        private const string MenuPath = "Assets/AI Toolkit/Detach Variant From Base Prefabs";
        private static readonly string[] s_yamlExtensions = { ".unity", ".prefab", ".asset", ".controller", ".overrideController", ".playable", ".mat", ".anim" };

        [MenuItem(MenuPath, true)]
        private static bool CanDetach() => SelectedVariants().Any();

        [MenuItem(MenuPath, false, 2000)]
        private static void DetachSelected() {
            string[] paths = SelectedVariants().ToArray();
            string list = string.Join("\n", paths.Select(p => "  " + Path.GetFileName(p) + "  (built on " + BaseChain(p) + ")"));
            if (!EditorUtility.DisplayDialog("Detach From Base Prefabs",
                    "Turn these variants into plain prefabs with the same contents?\n\n" + list +
                    "\n\nThey'll no longer get changes made to the prefabs they were built on, and those can then be deleted. " +
                    "References to them are kept.", "Detach", "Cancel"))
                return;
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;

            var openScenes = EditorSceneManager.GetSceneManagerSetup();
            var rewritten = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (string path in paths) {
                try { Detach(path, rewritten); }
                catch (Exception e) { Debug.LogException(e); }
            }
            AssetDatabase.Refresh();
            //Reload open scenes whose files were fixed on disk
            if (openScenes.Length > 0 && openScenes.Any(s => rewritten.Contains(s.path))) EditorSceneManager.RestoreSceneManagerSetup(openScenes);
        }

        private static IEnumerable<string> SelectedVariants() =>
            Selection.objects.OfType<GameObject>()
                .Where(g => PrefabUtility.GetPrefabAssetType(g) == PrefabAssetType.Variant)
                .Select(AssetDatabase.GetAssetPath)
                .Where(p => p.EndsWith(".prefab", StringComparison.OrdinalIgnoreCase));

        //"MovingEnemy_JQ > MovingEnemy"
        private static string BaseChain(string path) {
            var names = new List<string>();
            GameObject source = PrefabUtility.GetCorrespondingObjectFromSource(AssetDatabase.LoadAssetAtPath<GameObject>(path));
            while (source != null && names.Count < 16) {
                names.Add(Path.GetFileName(AssetDatabase.GetAssetPath(source)));
                source = PrefabUtility.GetCorrespondingObjectFromSource(source);
            }
            return string.Join(" > ", names);
        }

        public static void Detach(string path, ISet<string> rewrittenFiles = null) {
            GameObject asset = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            if (asset == null || PrefabUtility.GetPrefabAssetType(asset) != PrefabAssetType.Variant) return;
            string guid = AssetDatabase.AssetPathToGUID(path);
            Dictionary<string, long> before = LocalIds(asset);

            var scene = EditorSceneManager.NewPreviewScene();
            try {
                var go = (GameObject)PrefabUtility.InstantiatePrefab(asset, scene);
                //Unpacking a variant's instance leaves an instance of its base: keep going down to a plain prefab or a model
                while (PrefabUtility.IsOutermostPrefabInstanceRoot(go)) {
                    GameObject source = PrefabUtility.GetCorrespondingObjectFromSource(go);
                    if (source == null || PrefabUtility.GetPrefabAssetType(source) == PrefabAssetType.Model) break;
                    PrefabUtility.UnpackPrefabInstance(go, PrefabUnpackMode.OutermostRoot, InteractionMode.AutomatedAction);
                }
                PrefabUtility.SaveAsPrefabAsset(go, path, out bool saved);
                if (!saved) throw new Exception("Couldn't save " + path);
            }
            finally {
                EditorSceneManager.ClosePreviewScene(scene);
            }

            //The objects inside got new file IDs: point references at the new ones
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);
            Dictionary<string, long> after = LocalIds(AssetDatabase.LoadAssetAtPath<GameObject>(path));
            var remap = new Dictionary<long, long>();
            foreach (var pair in before)
                if (after.TryGetValue(pair.Key, out long id) && id != pair.Value) remap[pair.Value] = id;

            int files = remap.Count == 0 ? 0 : FixReferences(guid, remap, path, rewrittenFiles);
            Debug.Log($"[Prefabs] Detached {path} from its base prefabs ({remap.Count} objects re-linked in {files} files).");
        }

        //File ID of every GameObject and component, keyed by where it is in the hierarchy
        private static Dictionary<string, long> LocalIds(GameObject root) {
            var ids = new Dictionary<string, long>();
            foreach (Transform t in root.GetComponentsInChildren<Transform>(true)) {
                string where = HierarchyKey(t, root.transform);
                Add(ids, where + "|GameObject", t.gameObject);
                var counts = new Dictionary<Type, int>();
                foreach (Component c in t.GetComponents<Component>()) {
                    if (c == null) continue;
                    counts.TryGetValue(c.GetType(), out int n);
                    counts[c.GetType()] = n + 1;
                    Add(ids, $"{where}|{c.GetType().FullName}#{n}", c);
                }
            }
            return ids;
        }

        private static void Add(Dictionary<string, long> ids, string key, UnityEngine.Object obj) {
            if (AssetDatabase.TryGetGUIDAndLocalFileIdentifier(obj, out string _, out long id)) ids[key] = id;
        }

        //Sibling indices from the root, e.g. "0/2/1": unchanged by unpacking, unlike duplicate names
        private static string HierarchyKey(Transform t, Transform root) {
            var parts = new List<int>();
            for (; t != null && t != root; t = t.parent) parts.Add(t.GetSiblingIndex());
            parts.Reverse();
            return string.Join("/", parts);
        }

        private static int FixReferences(string guid, Dictionary<long, long> remap, string skip, ISet<string> rewrittenFiles) {
            var pattern = new Regex(@"fileID: (-?\d+), guid: " + guid);
            int count = 0;
            foreach (string file in Directory.EnumerateFiles("Assets", "*", SearchOption.AllDirectories)) {
                if (!s_yamlExtensions.Contains(Path.GetExtension(file), StringComparer.OrdinalIgnoreCase)) continue;
                string unityPath = file.Replace('\\', '/');
                if (string.Equals(unityPath, skip, StringComparison.OrdinalIgnoreCase)) continue;

                string text = File.ReadAllText(file);
                if (!text.Contains(guid)) continue;
                string fixedText = pattern.Replace(text, m =>
                    remap.TryGetValue(long.Parse(m.Groups[1].Value), out long id) ? $"fileID: {id}, guid: {guid}" : m.Value);
                if (fixedText == text) continue;

                File.WriteAllText(file, fixedText, new UTF8Encoding(false));
                rewrittenFiles?.Add(unityPath);
                count++;
            }
            return count;
        }
    }
}
