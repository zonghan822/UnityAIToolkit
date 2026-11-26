using System;
using System.Text;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace AIToolkit.Simulation {

    //A scene object, named by its place in the hierarchy ("Players/Red Sniper"). A Simulation asset can't hold
    //references to scene objects, so it holds these; the Simulator window shows them as normal object fields.
    [Serializable]
    public class SimSceneRef {
        [Tooltip("Hierarchy path, e.g. Players/Red Sniper")]
        public string path = "";
        //Editor only: the object's GlobalObjectId, so the path can be fixed up after a rename or move
        public string editorId = "";

        public bool IsSet => !string.IsNullOrEmpty(path);

        //The last part of the path: the object's name
        public string Name {
            get {
                if (string.IsNullOrEmpty(path)) return "";
                int slash = path.LastIndexOf('/');
                return slash < 0 ? path : path.Substring(slash + 1);
            }
        }

        public GameObject Resolve() => Find(path);

        public Transform ResolveTransform() {
            GameObject go = Resolve();
            return go != null ? go.transform : null;
        }

        //Searches every loaded scene, inactive objects included
        public static GameObject Find(string path) {
            if (string.IsNullOrEmpty(path)) return null;
            int slash = path.IndexOf('/');
            string rootName = slash < 0 ? path : path.Substring(0, slash);
            string rest = slash < 0 ? null : path.Substring(slash + 1);

            for (int i = 0; i < SceneManager.sceneCount; i++) {
                Scene scene = SceneManager.GetSceneAt(i);
                if (!scene.isLoaded) continue;
                foreach (GameObject root in scene.GetRootGameObjects()) {
                    if (root.name != rootName) continue;
                    if (rest == null) return root;
                    Transform t = root.transform.Find(rest);
                    if (t != null) return t.gameObject;
                }
            }
            return null;
        }

        public static string PathOf(Transform t) {
            if (t == null) return "";
            var sb = new StringBuilder(t.name);
            for (Transform p = t.parent; p != null; p = p.parent) sb.Insert(0, p.name + "/");
            return sb.ToString();
        }

        public static SimSceneRef To(GameObject go) => new SimSceneRef { path = go != null ? PathOf(go.transform) : "" };

        public static Transform[] ResolveAll(SimSceneRef[] refs) {
            if (refs == null) return new Transform[0];
            var list = new System.Collections.Generic.List<Transform>(refs.Length);
            foreach (SimSceneRef r in refs) {
                Transform t = r != null ? r.ResolveTransform() : null;
                if (t != null) list.Add(t);
            }
            return list.ToArray();
        }
    }
}
