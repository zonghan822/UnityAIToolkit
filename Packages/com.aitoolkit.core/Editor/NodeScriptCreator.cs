using System;
using System.IO;
using System.Linq;
using System.Text;

using UnityEditor;
using UnityEngine;

namespace AIToolkit.Editor {

    //"New Node Script..." in the Behavior Editor (and Assets > Create > AI Toolkit): writes a C# behavior tree
    //node for the game from a template and opens it. Once Unity compiles it, the node is in the Add menu.
    public class NodeScriptCreator : EditorWindow {
        public enum NodeKind {
            Action,     //does something over time: Running until Success / Failure
            Condition,  //a yes / no check
            Decorator,  //wraps one child and changes how it runs or what it returns
            Composite   //runs several children in some order
        }

        private const string FolderPref = "AIToolkit.NodeScriptFolder";
        private const string DefaultFolder = "Assets/Scripts/AI";

        private string m_name = "MyAction";
        private NodeKind m_kind = NodeKind.Action;
        private string m_category = "Game";
        private string m_description = "";
        private string m_namespace = "";
        private string m_folder;

        [MenuItem("Assets/Create/AI Toolkit/Behavior Tree Node Script", priority = 81)]
        private static void FromAssetsMenu() {
            string folder = AssetDatabase.GetAssetPath(Selection.activeObject);
            if (!string.IsNullOrEmpty(folder) && !AssetDatabase.IsValidFolder(folder)) folder = Path.GetDirectoryName(folder)?.Replace('\\', '/');
            Open(AssetDatabase.IsValidFolder(folder) ? folder : null);
        }

        public static void Open(string folder = null) {
            var w = GetWindow<NodeScriptCreator>(true, "New Node Script", true);
            w.minSize = w.maxSize = new Vector2(420f, 330f);
            w.m_folder = folder ?? EditorPrefs.GetString(FolderPref, DefaultFolder);
            w.ShowUtility();
        }

        private void OnGUI() {
            if (string.IsNullOrEmpty(m_folder)) m_folder = EditorPrefs.GetString(FolderPref, DefaultFolder);
            GUILayout.Space(6f);
            EditorGUIUtility.labelWidth = 100f;

            m_name = EditorGUILayout.TextField(new GUIContent("Class Name", "The C# class, e.g. ThrowGrenade. Shown in the editor as \"Throw Grenade\"."), m_name);
            m_kind = (NodeKind)EditorGUILayout.EnumPopup(new GUIContent("Kind"), m_kind);
            EditorGUILayout.LabelField(" ", KindHelp(m_kind), EditorStyles.wordWrappedMiniLabel);
            m_category = EditorGUILayout.TextField(new GUIContent("Menu Category", "Where it goes in the Add menu, e.g. Game or Game/Combat"), m_category);
            m_description = EditorGUILayout.TextField(new GUIContent("Description", "Shown in the node's inspector and as its tooltip"), m_description);
            m_namespace = EditorGUILayout.TextField(new GUIContent("Namespace", "Optional. Empty: none, like the game's other scripts."), m_namespace);

            using (new GUILayout.HorizontalScope()) {
                m_folder = EditorGUILayout.TextField(new GUIContent("Folder"), m_folder);
                if (GUILayout.Button("...", GUILayout.Width(28f))) PickFolder();
            }

            string className = ClassName;
            GUILayout.Space(4f);
            EditorGUILayout.LabelField("Add menu", $"Add / {Category} / {BTNode.Nicify(className)}", EditorStyles.miniLabel);
            EditorGUILayout.LabelField("File", $"{m_folder}/{className}.cs", EditorStyles.miniLabel);

            string problem = Problem(className);
            if (problem != null) EditorGUILayout.HelpBox(problem, MessageType.Warning);

            GUILayout.FlexibleSpace();
            using (new GUILayout.HorizontalScope()) {
                GUILayout.FlexibleSpace();
                if (GUILayout.Button("Cancel", GUILayout.Width(80f))) Close();
                using (new EditorGUI.DisabledScope(problem != null)) {
                    if (GUILayout.Button("Create and Open", GUILayout.Width(130f))) Create(className);
                }
            }
            GUILayout.Space(8f);
        }

        private string ClassName {
            get {
                //Letters, digits and underscores, starting with a capital: "throw grenade" → ThrowGrenade
                var sb = new StringBuilder();
                bool upper = true;
                foreach (char c in m_name ?? "") {
                    if (char.IsLetterOrDigit(c) || c == '_') {
                        sb.Append(upper ? char.ToUpperInvariant(c) : c);
                        upper = false;
                    }
                    else upper = true;
                }
                return sb.ToString();
            }
        }

        private string Category => string.IsNullOrWhiteSpace(m_category) ? "Game" : m_category.Trim().Trim('/');

        private string Problem(string className) {
            if (className.Length == 0) return "Give it a class name.";
            if (char.IsDigit(className[0])) return "The class name can't start with a digit.";
            if (!m_folder.StartsWith("Assets", StringComparison.Ordinal)) return "The folder must be inside Assets.";
            if (File.Exists($"{m_folder}/{className}.cs")) return $"{m_folder}/{className}.cs already exists.";
            if (TypeCache.GetTypesDerivedFrom<BTNode>().Any(t => t.Name == className && t.Namespace == NullIfEmpty(m_namespace)))
                return $"There's already a node class called {className}.";
            if (!string.IsNullOrEmpty(m_namespace) && m_namespace.Split('.').Any(p => p.Length == 0 || !(char.IsLetter(p[0]) || p[0] == '_') || !p.All(c => char.IsLetterOrDigit(c) || c == '_')))
                return "That isn't a valid namespace.";
            return null;
        }

        private static string NullIfEmpty(string s) => string.IsNullOrEmpty(s) ? null : s;

        private void PickFolder() {
            string start = Directory.Exists(m_folder) ? m_folder : "Assets";
            string picked = EditorUtility.OpenFolderPanel("Save node scripts in", start, "");
            if (string.IsNullOrEmpty(picked)) return;
            string root = Path.GetFullPath(Application.dataPath).Replace('\\', '/');
            picked = Path.GetFullPath(picked).Replace('\\', '/');
            if (picked.StartsWith(root, StringComparison.OrdinalIgnoreCase)) m_folder = "Assets" + picked.Substring(root.Length);
            else EditorUtility.DisplayDialog("New Node Script", "Pick a folder inside the project's Assets folder.", "OK");
        }

        private void Create(string className) {
            Directory.CreateDirectory(m_folder);
            string path = $"{m_folder}/{className}.cs";
            File.WriteAllText(path, Template(className), new UTF8Encoding(false));
            EditorPrefs.SetString(FolderPref, m_folder);

            AssetDatabase.ImportAsset(path);
            var script = AssetDatabase.LoadAssetAtPath<MonoScript>(path);
            if (script != null) {
                EditorGUIUtility.PingObject(script);
                AssetDatabase.OpenAsset(script);
            }
            Debug.Log($"[AI Toolkit] Created {path}. Once Unity has compiled it, it's in the Behavior Editor under Add / {Category} / {BTNode.Nicify(className)}.");
            Close();
        }

        private static string KindHelp(NodeKind kind) {
            switch (kind) {
                case NodeKind.Condition: return "A yes / no check, e.g. Is Low On Ammo. Put it first in a Sequence to guard what follows.";
                case NodeKind.Decorator: return "Wraps one child and changes how it runs or what it returns, e.g. Retry 3 Times.";
                case NodeKind.Composite: return "Runs several children in its own order, like Selector or Sequence.";
                default: return "Does something, possibly over several frames, e.g. Throw Grenade. Returns Running until it's done.";
            }
        }


        // --------TEMPLATES-------

        private string Template(string className) {
            string body;
            switch (m_kind) {
                case NodeKind.Condition: body = ConditionBody(className); break;
                case NodeKind.Decorator: body = DecoratorBody(className); break;
                case NodeKind.Composite: body = CompositeBody(className); break;
                default: body = ActionBody(className); break;
            }

            string description = string.IsNullOrWhiteSpace(m_description) ? KindHelp(m_kind) : m_description.Trim();
            string header =
$@"[Serializable]
[BTNodeInfo(""{Escape(Category)}/{Escape(BTNode.Nicify(className))}"", ""{Escape(description)}"")]
";
            string code = header + body;

            var sb = new StringBuilder();
            sb.Append("using System;\nusing AIToolkit;\nusing UnityEngine;\n\n");
            sb.Append("// A behavior tree node for the Behavior Editor (Tools > AI Toolkit > Behavior Editor).\n");
            sb.Append("// Public fields are its settings in the editor. Keep per-run state in [NonSerialized] fields:\n");
            sb.Append("// every agent gets its own copy of the tree, so they don't share it.\n");
            sb.Append("// Agent is the AIAgent running it (Agent.Target, Agent.MoveTo, Agent.GetComponent<...>()),\n");
            sb.Append("// and Blackboard is that agent's memory (Blackboard.Get / Set).\n");
            if (string.IsNullOrEmpty(m_namespace)) sb.Append(code);
            else {
                sb.Append($"namespace {m_namespace.Trim()} {{\n\n");
                foreach (string line in code.Split('\n')) sb.Append(line.Length > 0 ? "    " + line + "\n" : "\n");
                sb.Append("}\n");
            }
            return sb.ToString().Replace("\r\n", "\n");
        }

        private static string Escape(string s) => s.Replace("\\", "\\\\").Replace("\"", "\\\"");

        private static string ActionBody(string c) =>
$@"public class {c} : ActionNode {{
    [Tooltip(""How long it takes, in seconds"")]
    public float duration = 1f;

    [NonSerialized] private bool m_done;

    //One line on the node in the editor
    public override string Summary => $""{{duration:0.##}}s"";

    //When it starts running
    protected override void OnStart() {{
        m_done = false;
    }}

    //Every tick while it runs: Running to keep going, Success or Failure when it's done
    protected override NodeState OnUpdate() {{
        if (Agent.Target == null) return NodeState.Failure;

        //TODO: what it does
        if (Time.time - startTime >= duration) m_done = true;

        return m_done ? NodeState.Success : NodeState.Running;
    }}

    //When it finishes or is interrupted: undo anything OnStart began (e.g. stop moving)
    protected override void OnStop() {{
    }}
}}
";

        private static string ConditionBody(string c) =>
$@"public class {c} : ConditionNode {{
    [Tooltip(""Example setting"")]
    public float distance = 5f;

    public override string Summary => $""within {{distance:0.#}} m"";

    //True: Success, false: Failure. Checked every tick it's reached.
    protected override bool Evaluate() {{
        //TODO: the check
        return Agent.Target != null && Agent.DistanceToTarget <= distance;
    }}
}}
";

        private static string DecoratorBody(string c) =>
$@"public class {c} : DecoratorNode {{
    //Child: the one node under this one

    protected override NodeState OnUpdate() {{
        if (Child == null) return NodeState.Failure;

        NodeState result = Child.Tick();
        //TODO: change how the child runs, or what it returns
        return result;
    }}
}}
";

        private static string CompositeBody(string c) =>
$@"public class {c} : CompositeNode {{
    //children: the nodes under this one, left to right as in the editor.
    //children[i].Tick() runs one for a tick; AbortFrom(i) stops children i and later that were running.

    [NonSerialized] private int m_current;

    protected override void OnStart() {{
        m_current = 0;
    }}

    protected override NodeState OnUpdate() {{
        //TODO: the order; this example runs them one after another, like a Sequence
        for (; m_current < children.Count; m_current++) {{
            NodeState result = children[m_current].Tick();
            if (result != NodeState.Success) return result;
        }}
        return NodeState.Success;
    }}
}}
";
    }
}
