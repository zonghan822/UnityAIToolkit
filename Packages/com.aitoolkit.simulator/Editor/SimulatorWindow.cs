using System.Collections.Generic;
using System.Linq;
using AIToolkit;
using AIToolkit.Editor;
using AIToolkit.Common.Editor;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;

namespace AIToolkit.Simulation.Editor {

    //Tools > Simulator > Simulator Window
    //The one place to set up the simulation: which players the Simulator plays, their instructions
    //(behavior trees) and settings, kept in the scene's Simulation asset. Nothing simulator-related is put in
    //the scene: the Simulator creates itself when Play starts with Simulation Mode on, and adds what it needs
    //to each player as it joins. While playing: change any of it, see what each bot is doing and pressing,
    //take control or hand it back, and fly a free camera.
    public class SimulatorWindow : EditorWindow {
        // --------VARIABLES AND DECLARATIONS---------

        private const float ListWidth = 230f;
        private static readonly Color SimModeColor = new Color(0.35f, 0.85f, 0.55f);

        //One line in the player list: a setup, and (while simulating) one of the players it's playing
        private struct Row {
            public int setup;               //index in Simulator.players, -1 for a player simulated from code
            public SimulatedPlayer live;
        }

        [SerializeField] private int m_selectedSetup;
        [SerializeField] private GameObject m_selectedLive;
        [SerializeField] private bool m_followWatched = true;
        [SerializeField] private bool m_showSettings;
        [SerializeField] private bool m_showPerception;
        [SerializeField] private bool m_showGeneral;

        private Vector2 m_listScroll, m_detailScroll;
        private PlayModeRepaintTimer m_repaintTimer;
        private readonly List<Row> m_rows = new List<Row>();
        private static GUIStyle s_nameStyle, s_subStyle, s_badgeStyle, s_bigStyle;


        // --------OPENING-------

        [MenuItem("Tools/Simulator/Simulator Window", priority = 0)]
        public static SimulatorWindow Open() {
            var window = GetWindow<SimulatorWindow>();
            window.titleContent = new GUIContent("Simulator");
            window.minSize = new Vector2(640f, 380f);
            window.Show();
            return window;
        }

        private void OnEnable() {
            titleContent = new GUIContent("Simulator");
            EditorApplication.update += OnEditorUpdate;
            SimulatedPlayer.ModeChanged += OnModeChanged;
            EditorApplication.playModeStateChanged += OnPlayModeChanged;
        }

        private void OnDisable() {
            EditorApplication.update -= OnEditorUpdate;
            SimulatedPlayer.ModeChanged -= OnModeChanged;
            EditorApplication.playModeStateChanged -= OnPlayModeChanged;
        }

        private void OnModeChanged(SimulatedPlayer _) => Repaint();

        private void OnPlayModeChanged(PlayModeStateChange state) {
            if (state == PlayModeStateChange.EnteredPlayMode) m_followWatched = true;
        }

        private void OnEditorUpdate() {
            if (m_repaintTimer.Tick(0.1)) Repaint();
        }


        // --------GUI-------

        private void OnGUI() {
            InitStyles();
            SimulatorProfile profile = CurrentProfile();
            DrawToolbar();

            float top = EditorStyles.toolbar.fixedHeight;
            if (profile == null) {
                DrawNoProfile(new Rect(0f, top, position.width, position.height - top));
                return;
            }

            BuildRows(profile);
            int selected = SelectedRow();

            Rect listRect = new Rect(0f, top, ListWidth, position.height - top);
            Rect detailRect = new Rect(ListWidth, top, position.width - ListWidth, position.height - top);
            DrawPlayerList(listRect, profile, m_showGeneral ? -1 : selected);
            EditorGUI.DrawRect(new Rect(ListWidth - 1f, top, 1f, position.height - top), new Color(0f, 0f, 0f, 0.3f));
            if (m_showGeneral) DrawGeneral(detailRect, profile);
            else DrawDetails(detailRect, profile, selected >= 0 ? m_rows[selected] : (Row?)null);
        }

        //The running simulation's, else the active scene's
        private static SimulatorProfile CurrentProfile() {
            if (Simulator.Active != null) return Simulator.Active.Profile;
            return SimulatorProfiles.ForScene(SceneManager.GetActiveScene());
        }

        //Something in the setup changed while playing: the running simulation picks it up
        private static void ApplyLive(SimPlayerSetup setup) {
            if (Simulator.Active == null) return;
            if (setup != null) Simulator.Active.Refresh(setup);
            else Simulator.Active.Rescan();
        }

        //Edit mode: one row per setup. Simulating: one per live player, plus setups still waiting for theirs.
        private void BuildRows(SimulatorProfile profile) {
            m_rows.Clear();
            bool live = Application.isPlaying && Simulator.IsSimulating;
            for (int i = 0; i < profile.players.Count; i++) {
                SimPlayerSetup setup = profile.players[i];
                int before = m_rows.Count;
                if (live) {
                    foreach (SimulatedPlayer p in SimulatedPlayer.All) {
                        if (p != null && p.IsStarted && p.Setup == setup) m_rows.Add(new Row { setup = i, live = p });
                    }
                }
                if (m_rows.Count == before) m_rows.Add(new Row { setup = i });
            }
            if (live) {
                foreach (SimulatedPlayer p in SimulatedPlayer.All) {
                    if (p != null && p.IsStarted && (p.Setup == null || !profile.players.Contains(p.Setup))) m_rows.Add(new Row { setup = -1, live = p });
                }
            }
        }

        private int SelectedRow() {
            if (m_rows.Count == 0) return -1;

            if (m_followWatched && Simulator.Watched != null) {
                for (int i = 0; i < m_rows.Count; i++) {
                    if (m_rows[i].live == Simulator.Watched) return Select(i);
                }
            }
            for (int i = 0; i < m_rows.Count; i++) {
                if (m_rows[i].setup == m_selectedSetup && (m_rows[i].live != null ? m_rows[i].live.gameObject : null) == m_selectedLive) return i;
            }
            for (int i = 0; i < m_rows.Count; i++) {
                if (m_rows[i].setup == m_selectedSetup) return Select(i);
            }
            return Select(0);
        }

        private int Select(int row) {
            m_selectedSetup = m_rows[row].setup;
            m_selectedLive = m_rows[row].live != null ? m_rows[row].live.gameObject : null;
            return row;
        }

        private void DrawToolbar() {
            GUILayout.BeginHorizontal(EditorStyles.toolbar);

            //Simulation Mode: does Play simulate?
            Color prev = GUI.backgroundColor;
            if (Simulator.SimulationMode) GUI.backgroundColor = SimModeColor;
            bool mode = GUILayout.Toggle(Simulator.SimulationMode,
                new GUIContent(Simulator.SimulationMode ? "● Simulation Mode" : "○ Simulation Mode",
                    "On: pressing Play (here or Unity's Play button) simulates the players set up here. Off: Play runs the game as normal."),
                EditorStyles.toolbarButton, GUILayout.Width(120f));
            GUI.backgroundColor = prev;
            if (mode != Simulator.SimulationMode) Simulator.SimulationMode = mode;

            bool playing = GUILayout.Toggle(EditorApplication.isPlaying, Application.isPlaying ? "■ Stop" : "▶ Play", EditorStyles.toolbarButton, GUILayout.Width(56f));
            if (playing != EditorApplication.isPlaying) EditorApplication.isPlaying = playing;

            using (new EditorGUI.DisabledScope(!Application.isPlaying)) {
                bool paused = GUILayout.Toggle(EditorApplication.isPaused, "Pause", EditorStyles.toolbarButton, GUILayout.Width(46f));
                if (paused != EditorApplication.isPaused) EditorApplication.isPaused = paused;
                if (GUILayout.Button("Step", EditorStyles.toolbarButton, GUILayout.Width(38f))) EditorApplication.Step();

                GUILayout.Space(6f);
                GUILayout.Label("Speed", EditorStyles.miniLabel);
                float scale = GUILayout.HorizontalSlider(Time.timeScale, 0f, 3f, GUILayout.Width(60f));
                if (!Mathf.Approximately(scale, Time.timeScale)) Time.timeScale = scale;
                GUILayout.Label($"{Time.timeScale:0.0}x", EditorStyles.miniLabel, GUILayout.Width(28f));
            }

            using (new EditorGUI.DisabledScope(!Simulator.IsSimulating)) {
                Simulator active = Simulator.Active;
                bool free = GUILayout.Toggle(active != null && active.FreeCameraOn,
                    new GUIContent("Free Camera", "Fly a camera in the Game view: hold right mouse to look, WASD / QE to move (hotkey F1)"), EditorStyles.toolbarButton);
                if (active != null && free != active.FreeCameraOn) active.SetFreeCamera(free);
                bool hud = GUILayout.Toggle(active != null && active.ShowHud, "HUD", EditorStyles.toolbarButton);
                if (active != null) active.ShowHud = hud;
            }

            GUILayout.FlexibleSpace();
            if (GUILayout.Button("AI Debugger", EditorStyles.toolbarButton)) AIDebuggerWindow.Open();

            GUILayout.EndHorizontal();
        }

        private static void DrawNoProfile(Rect rect) {
            GUILayout.BeginArea(new Rect(rect.x + 12f, rect.y + 12f, rect.width - 24f, rect.height - 24f));
            Scene scene = SceneManager.GetActiveScene();

            //A Simulator object saved in the scene by an older version
            Simulator old = Application.isPlaying ? null : FindAnyObjectByType<Simulator>();
            if (old != null) {
                EditorGUILayout.HelpBox("This scene has a Simulator object from an older version. It's no longer needed: the Simulator " +
                                        "creates itself when a simulation starts, and the setup lives in a Simulation asset instead.", MessageType.Warning);
                if (GUILayout.Button("Delete the Old Simulator Object")) Undo.DestroyObjectImmediate(old.gameObject);
                GUILayout.Space(8f);
            }

            EditorGUILayout.HelpBox($"The scene {(string.IsNullOrEmpty(scene.name) ? "(untitled)" : scene.name)} isn't set up for simulation yet.\n\n" +
                "The setup (which players to simulate, their instructions and settings) is kept in a Simulation asset next to the scene. " +
                "Nothing is added to the scene: when you press Play with Simulation Mode on, the Simulator creates itself and gives each player a bot.", MessageType.Info);

            if (string.IsNullOrEmpty(scene.path)) {
                EditorGUILayout.HelpBox("Save the scene first.", MessageType.Warning);
                using (new EditorGUI.DisabledScope(Application.isPlaying)) {
                    if (GUILayout.Button("Save Scene", GUILayout.Height(28f))) EditorSceneManager.SaveScene(scene);
                }
            }
            else if (GUILayout.Button("Set Up This Scene for Simulation", GUILayout.Height(28f))) {
                EditorGUIUtility.PingObject(SimulatorProfiles.Create(scene));
            }
            GUILayout.EndArea();
        }


        //Playing, but not simulating (Simulation Mode was off when Play started)
        private static void DrawNotSimulating() {
            if (!Application.isPlaying || Simulator.IsSimulating) return;
            EditorGUILayout.HelpBox("Playing without simulation, so the game runs as normal. Start simulating now to give the players " +
                                    "set up here their bots, or turn on Simulation Mode to simulate whenever you press Play.", MessageType.Info);
            if (GUILayout.Button("Start Simulating Now", GUILayout.Height(26f))) {
                Simulator.StartSimulating(SceneManager.GetActiveScene());
            }
            GUILayout.Space(6f);
        }

        //The Simulator's own settings, from the Simulation asset
        private void DrawGeneral(Rect rect, SimulatorProfile profile) {
            GUILayout.BeginArea(new Rect(rect.x + 10f, rect.y + 6f, rect.width - 20f, rect.height - 6f));
            m_detailScroll = GUILayout.BeginScrollView(m_detailScroll);
            DrawNotSimulating();

            GUILayout.Label("Simulator Settings", s_bigStyle);
            using (new EditorGUI.DisabledScope(true)) EditorGUILayout.ObjectField("Saved In", profile, typeof(SimulatorProfile), false);

            var so = new SerializedObject(profile);
            SerializedProperty it = so.GetIterator();
            bool enter = true;
            while (it.NextVisible(enter)) {
                enter = false;
                if (it.name == "m_Script") continue;
                EditorGUILayout.PropertyField(it, true);
            }
            so.ApplyModifiedProperties();

            if (Application.isPlaying) {
                GUILayout.Space(4f);
                GUILayout.Label("Hotkeys and free camera speed take effect straight away; Input When Unfocused and Show Hud next time a simulation starts.", EditorStyles.wordWrappedMiniLabel);
            }
            GUILayout.EndScrollView();
            GUILayout.EndArea();
        }


        // --------PLAYER LIST-------

        private void DrawPlayerList(Rect rect, SimulatorProfile profile, int selected) {
            GUILayout.BeginArea(rect);
            m_listScroll = GUILayout.BeginScrollView(m_listScroll);
            GUILayout.Space(4f);

            if (m_rows.Count == 0) GUILayout.Label("No players set up yet.", EditorStyles.wordWrappedMiniLabel);

            for (int i = 0; i < m_rows.Count; i++) {
                Row row = m_rows[i];
                SimPlayerSetup setup = row.setup >= 0 ? profile.players[row.setup] : row.live.Setup;
                SimulatedPlayer live = row.live;
                bool included = setup == null || setup.include;

                Rect r = GUILayoutUtility.GetRect(10f, 44f, GUILayout.ExpandWidth(true));
                if (i == selected) EditorGUI.DrawRect(r, new Color(0.24f, 0.48f, 0.9f, 0.35f));

                SimControl mode = live != null ? live.Mode : setup != null ? setup.startAs : SimControl.Bot;
                Color modeColor = included ? SimulatorSceneOverlay.ModeColor(mode) : ToolGUI.Neutral;
                EditorGUI.DrawRect(new Rect(r.x + 4f, r.y + 6f, 4f, r.height - 12f), modeColor);

                Color prevColor = GUI.color;
                bool waiting = live == null && Application.isPlaying && Simulator.IsSimulating;
                if (!included || waiting) GUI.color = new Color(1f, 1f, 1f, 0.5f);
                string title = live != null ? live.DisplayName : setup.Name;
                if (live != null && live == Simulator.Watched) title += "  ◉";
                GUI.Label(new Rect(r.x + 14f, r.y + 4f, r.width - 70f, 18f), title, s_nameStyle);
                GUI.Label(new Rect(r.x + 14f, r.y + 22f, r.width - 20f, 16f), Subtitle(setup, live), s_subStyle);

                GUI.color = modeColor;
                string badge = !included ? "off" : waiting ? "…" : live != null ? ModeName(mode) : ModeName(mode).ToLowerInvariant();
                GUI.Label(new Rect(r.xMax - 56f, r.y + 5f, 50f, 16f), badge, s_badgeStyle);
                GUI.color = prevColor;

                if (Event.current.type == EventType.MouseDown && r.Contains(Event.current.mousePosition)) {
                    Select(i);
                    m_showGeneral = false;
                    m_followWatched = false;
                    if (live != null) AIDebugContext.SelectedAgent = live.Agent;
                    GameObject go = live != null ? live.gameObject : setup != null && !setup.IsSpawned ? SimulatorProfiles.Resolve(setup.player) : null;
                    if (Event.current.clickCount == 2 && go != null) {
                        Selection.activeGameObject = go;
                        SceneView.lastActiveSceneView?.FrameSelected();
                    }
                    Event.current.Use();
                    Repaint();
                }
            }

            GUILayout.Space(10f);
            DrawSetupButtons(profile);

            GUILayout.EndScrollView();
            GUILayout.EndArea();
        }

        private static string Subtitle(SimPlayerSetup setup, SimulatedPlayer live) {
            if (live == null) {
                if (Application.isPlaying && Simulator.IsSimulating && setup != null && setup.include) return "Waiting for " + setup.Describe();
                string tree = setup != null && setup.behaviorTree != null ? setup.behaviorTree.name : "(no instructions)";
                return setup != null && setup.IsSpawned ? $"{setup.Describe()} · {tree}" : tree;
            }
            if (live.Mode == SimControl.Human) return "You are playing";
            BehaviorTreeRunner r = live.Agent != null ? live.Agent.Runner : null;
            if (r == null) return "(no instructions)";
            return r.ActiveAction != null ? $"{(r.ActiveBranch != null ? r.ActiveBranch.DisplayName : "-")} › {r.ActiveAction.DisplayName}" : "-";
        }

        private static string ModeName(SimControl mode) => mode == SimControl.Human ? "YOU" : mode == SimControl.Bot ? "BOT" : "IDLE";

        private void DrawSetupButtons(SimulatorProfile profile) {
            ToolGUI.Section("Add players");

            var known = new HashSet<string>(profile.players.Where(s => s.target == SimTarget.SceneObject && s.player.IsSet).Select(s => s.player.path));
            GameObject[] chosen = Selection.gameObjects.Where(g => g.scene.IsValid() && g.GetComponent<PlayerInput>() != null && !known.Contains(SimSceneRef.PathOf(g.transform))).ToArray();
            using (new EditorGUI.DisabledScope(chosen.Length == 0)) {
                if (GUILayout.Button(new GUIContent("Add Selected", "Adds the selected scene objects that have a PlayerInput"))) AddScenePlayers(profile, chosen);
            }

            GameObject[] all = FindObjectsByType<PlayerInput>().Select(p => p.gameObject)
                .Where(g => g.GetComponent<SimulatedPlayer>() == null && !known.Contains(SimSceneRef.PathOf(g.transform))).ToArray();
            using (new EditorGUI.DisabledScope(all.Length == 0)) {
                if (GUILayout.Button(new GUIContent($"Add All Players in Scene ({all.Length})", "Adds every scene object with a PlayerInput that isn't in the list yet"))) AddScenePlayers(profile, all);
            }

            if (GUILayout.Button(new GUIContent("Add Spawned Player", "For a player the game creates while playing. Matched by player number (join order) or by name."))) AddSpawnedPlayer(profile);

            ToolGUI.Section("Simulation");
            Color prev = GUI.backgroundColor;
            if (m_showGeneral) GUI.backgroundColor = SimModeColor;
            if (GUILayout.Button(new GUIContent("Settings", "Hotkeys, HUD, free camera speed, builds"))) m_showGeneral = true;
            GUI.backgroundColor = prev;
            if (GUILayout.Button(new GUIContent("Select Asset", "The Simulation asset this setup is saved in"))) {
                Selection.activeObject = profile;
                EditorGUIUtility.PingObject(profile);
            }
            using (new EditorGUI.DisabledScope(Application.isPlaying)) {
                if (GUILayout.Button(new GUIContent("Add Sim Point", "A named spot for Move To Point, at the centre of the Scene view"))) AddSimPoint();
            }

            DrawDebugDrawing();
        }

        //Where the debug overlay draws, and what it shows
        private static void DrawDebugDrawing() {
            ToolGUI.Section("Debug Drawing");
            DebugDrawViews.ViewControls();

            GUILayout.Label("Show", EditorStyles.miniLabel);
            using (new GUILayout.HorizontalScope()) {
                SimulatorSceneOverlay.ShowInputLabels = DebugDrawViews.ToggleButton(SimulatorSceneOverlay.ShowInputLabels, new GUIContent("Input", "Who plays each character and what it's pressing"));
                SimulatorSceneOverlay.ShowAimLines = DebugDrawViews.ToggleButton(SimulatorSceneOverlay.ShowAimLines, new GUIContent("Aim", "Where each bot is turning its view to (green: on target)"));
                SimulatorSceneOverlay.ShowPoints = DebugDrawViews.ToggleButton(SimulatorSceneOverlay.ShowPoints, new GUIContent("Points", "Sim Points and their names"));
            }
            GUILayout.Label("AI Toolkit drawing (paths, vision, ranges) is set in the AI Debugger.", EditorStyles.wordWrappedMiniLabel);
            GUILayout.Space(8f);
        }

        private void AddScenePlayers(SimulatorProfile profile, GameObject[] objects) {
            Undo.RecordObject(profile, "Add Simulated Players");
            foreach (GameObject g in objects) {
                var setup = new SimPlayerSetup { player = SimulatorProfiles.RefTo(g) };
                //A camera under the player is a good guess for where it looks from
                Camera cam = g.GetComponentInChildren<Camera>(true);
                if (cam != null) setup.settings.view = SimulatorProfiles.RefTo(cam.gameObject);
                profile.players.Add(setup);
            }
            EditorUtility.SetDirty(profile);
            m_selectedSetup = profile.players.Count - 1;
            m_selectedLive = null;
            m_showGeneral = false;
            ApplyLive(null);
        }

        private void AddSpawnedPlayer(SimulatorProfile profile) {
            Undo.RecordObject(profile, "Add Spawned Player");
            //The next player number nobody uses yet
            int number = 0;
            while (profile.players.Any(s => s.target == SimTarget.PlayerNumber && s.playerNumber == number)) number++;
            profile.players.Add(new SimPlayerSetup { target = SimTarget.PlayerNumber, playerNumber = number });
            EditorUtility.SetDirty(profile);
            m_selectedSetup = profile.players.Count - 1;
            m_selectedLive = null;
            m_showGeneral = false;
            ApplyLive(null);
        }

        private static void AddSimPoint() {
            SceneView view = SceneView.lastActiveSceneView;
            Vector3 at = view != null ? view.pivot : Vector3.zero;
            if (view != null && Physics.Raycast(view.pivot + Vector3.up * 50f, Vector3.down, out RaycastHit hit, 200f)) at = hit.point;

            int n = FindObjectsByType<SimPoint>().Length;
            var go = new GameObject("Point " + (char)('A' + n % 26), typeof(SimPoint));
            go.transform.position = at;
            Undo.RegisterCreatedObjectUndo(go, "Add Sim Point");
            Selection.activeGameObject = go;
        }


        // --------DETAILS-------

        private void DrawDetails(Rect rect, SimulatorProfile profile, Row? row) {
            GUILayout.BeginArea(new Rect(rect.x + 10f, rect.y + 6f, rect.width - 20f, rect.height - 6f));
            m_detailScroll = GUILayout.BeginScrollView(m_detailScroll);

            DrawNotSimulating();

            if (row == null) {
                EditorGUILayout.HelpBox("The Simulator plays characters for you so you can test a multiplayer scene alone.\n\n" +
                    "1. Add players with the buttons on the left: scene objects with a PlayerInput, or players the game spawns.\n" +
                    "2. Give each one instructions: a behavior tree (New... creates an example).\n" +
                    "3. Turn on Simulation Mode and press Play. Watch, take control (F3), fly the free camera (F1).", MessageType.Info);
                GUILayout.EndScrollView();
                GUILayout.EndArea();
                return;
            }

            SimulatedPlayer live = row.Value.live;
            SimPlayerSetup setup = row.Value.setup >= 0 ? profile.players[row.Value.setup] : live != null ? live.Setup : null;

            GUILayout.Label(live != null ? live.DisplayName : setup != null ? setup.Name : "-", s_bigStyle);
            if (live == null && setup != null && setup.IsSpawned) {
                GUILayout.Label(Application.isPlaying && Simulator.IsSimulating ? $"Waiting for {setup.Describe()} to join." : $"Simulates {setup.Describe()} when it joins.", EditorStyles.miniLabel);
            }
            if (live != null) DrawControl(live);
            if (setup != null || live != null) DrawInstructions(profile, setup, live);
            if (live != null) DrawLive(live);
            if (setup != null) {
                DrawWarnings(setup);
                if (row.Value.setup >= 0) DrawSetup(profile, row.Value.setup, setup);
                else GUILayout.Label("Simulated from code (Simulator.Simulate) with a setup that isn't in this list.", EditorStyles.wordWrappedMiniLabel);
            }

            GUILayout.EndScrollView();
            GUILayout.EndArea();
        }

        private static void DrawControl(SimulatedPlayer p) {
            ToolGUI.Section("Control");
            using (new GUILayout.HorizontalScope()) {
                SimControl mode = p.Mode;
                if (ModeButton("Bot", "Its behavior tree plays it", mode == SimControl.Bot, SimulatorSceneOverlay.BotColor)) p.SetMode(SimControl.Bot);
                if (ModeButton("Take Control", "You play it with your keyboard / mouse / gamepad (hotkey F3)", mode == SimControl.Human, SimulatorSceneOverlay.HumanColor)) p.SetMode(SimControl.Human);
                if (ModeButton("Idle", "Nobody plays it", mode == SimControl.Idle, SimulatorSceneOverlay.IdleColor)) p.SetMode(SimControl.Idle);

                GUILayout.Space(10f);
                using (new EditorGUI.DisabledScope(p == Simulator.Watched)) {
                    if (GUILayout.Button(new GUIContent("Watch", "Cameras and HUD follow this player (hotkey F2 cycles)"), GUILayout.Width(60f))) Simulator.Watch(p);
                }
                if (GUILayout.Button(new GUIContent("Frame", "Centre the Scene view on it"), GUILayout.Width(60f))) SceneView.lastActiveSceneView?.LookAt(p.transform.position);
            }
            if (p.Mode == SimControl.Human) {
                EditorGUILayout.HelpBox("You're playing this character. Click in the Game view so it gets your mouse. Press Bot (or F3) to give it back.", MessageType.None);
            }
        }

        private static bool ModeButton(string label, string tooltip, bool on, Color color) {
            Color prev = GUI.backgroundColor;
            if (on) GUI.backgroundColor = color;
            bool clicked = GUILayout.Toggle(on, new GUIContent(label, tooltip), "Button", GUILayout.Height(24f), GUILayout.MinWidth(70f));
            GUI.backgroundColor = prev;
            return clicked && !on;
        }

        private static void DrawInstructions(SimulatorProfile profile, SimPlayerSetup setup, SimulatedPlayer live) {
            ToolGUI.Section("Instructions");
            BehaviorTreeAsset current = setup != null ? setup.behaviorTree : live.Agent.behaviorTree;

            using (new GUILayout.HorizontalScope()) {
                EditorGUI.BeginChangeCheck();
                var tree = (BehaviorTreeAsset)EditorGUILayout.ObjectField("Behavior Tree", current, typeof(BehaviorTreeAsset), false);
                if (EditorGUI.EndChangeCheck()) SetTree(profile, setup, live, tree);

                if (GUILayout.Button(new GUIContent("New...", "Create a tree with example instructions"), GUILayout.Width(50f))) {
                    string name = live != null ? live.DisplayName : setup.Name;
                    string path = EditorUtility.SaveFilePanelInProject("New Instructions", name + " Instructions", "asset", "Save the behavior tree");
                    if (!string.IsNullOrEmpty(path)) {
                        BehaviorTreeAsset created = SimTreeBuilder.CreateStarter(path);
                        SetTree(profile, setup, live, created);
                        BehaviorEditorWindow.Open(created);
                    }
                }
                using (new EditorGUI.DisabledScope(current == null)) {
                    if (GUILayout.Button("Edit", GUILayout.Width(44f))) BehaviorEditorWindow.Open(current);
                }
            }
            if (Application.isPlaying && Simulator.IsSimulating) GUILayout.Label("Changing the tree while playing restarts it from the top, and is kept after Play.", EditorStyles.wordWrappedMiniLabel);
        }

        //Changes the setup (so every player it plays, now and next time). A player simulated from code with
        //its own setup changes only itself.
        private static void SetTree(SimulatorProfile profile, SimPlayerSetup setup, SimulatedPlayer live, BehaviorTreeAsset tree) {
            if (setup == null || !profile.players.Contains(setup)) {
                if (live != null) live.Agent.SetBehaviorTree(tree);
                return;
            }
            Undo.RecordObject(profile, "Set Behavior Tree");
            setup.behaviorTree = tree;
            EditorUtility.SetDirty(profile);
            ApplyLive(setup);
        }

        private static void DrawLive(SimulatedPlayer p) {
            ToolGUI.Section("Now");
            AIAgent agent = p.Agent;
            BehaviorTreeRunner r = agent.Runner;

            if (p.Mode == SimControl.Bot && r != null) {
                EditorGUILayout.LabelField("Doing", $"{(r.ActiveBranch != null ? r.ActiveBranch.DisplayName : "-")} › {(r.ActiveAction != null ? r.ActiveAction.DisplayName : "-")}");
            }
            EditorGUILayout.LabelField("Target", agent.Target != null
                ? $"{agent.Target.name}  ({(agent.TargetVisible ? "in sight" : "not in sight")}, {agent.DistanceToTarget:0.0} m)" : "none");
            EditorGUILayout.LabelField("Control scheme", string.IsNullOrEmpty(p.CurrentScheme) ? "-" : p.CurrentScheme);
            if (p.PlayerInput != null) EditorGUILayout.LabelField("Player number", (p.PlayerInput.playerIndex + 1).ToString());

            ToolGUI.Section("Input");
            if (p.Mode != SimControl.Bot) {
                GUILayout.Label(p.Mode == SimControl.Human ? "Your devices drive it." : "No input.", EditorStyles.miniLabel);
                return;
            }

            using (new GUILayout.HorizontalScope()) {
                DrawStick("Move", p.MoveSent, 1f);
                GUILayout.Space(10f);
                DrawStick("Look", p.LookSent, Mathf.Max(1f, p.LookSent.magnitude));
                GUILayout.Space(10f);

                using (new GUILayout.VerticalScope()) {
                    GUILayout.Label(p.OnTarget ? "View on target" : p.HasLookGoal ? "Turning view" : "View free", EditorStyles.miniBoldLabel);
                    GUILayout.Label("Held:", EditorStyles.miniLabel);
                    string held = string.Join(", ", p.Input.HeldControls.Where(c => !(c is InputControl<Vector2>)).Select(SimInput.NameOf));
                    GUILayout.Label(string.IsNullOrEmpty(held) ? "-" : held, EditorStyles.wordWrappedLabel);
                }
            }
            GUILayout.Label("Sent last frame: " + (string.IsNullOrEmpty(p.Input.LastSent) ? "-" : p.Input.LastSent), EditorStyles.wordWrappedMiniLabel);
        }

        //A little stick diagram: the circle is full deflection
        private static void DrawStick(string label, Vector2 value, float scale) {
            using (new GUILayout.VerticalScope(GUILayout.Width(70f))) {
                GUILayout.Label(label, EditorStyles.miniBoldLabel);
                Rect r = GUILayoutUtility.GetRect(64f, 64f, GUILayout.Width(64f), GUILayout.Height(64f));
                if (Event.current.type != EventType.Repaint) return;

                Vector2 c = r.center;
                Handles.color = new Color(1f, 1f, 1f, 0.25f);
                Handles.DrawWireDisc(c, Vector3.forward, 30f);
                Handles.DrawLine(new Vector2(c.x - 30f, c.y), new Vector2(c.x + 30f, c.y));
                Handles.DrawLine(new Vector2(c.x, c.y - 30f), new Vector2(c.x, c.y + 30f));

                Vector2 v = Vector2.ClampMagnitude(value / scale, 1f) * 30f;
                Vector2 tip = new Vector2(c.x + v.x, c.y - v.y);
                Handles.color = SimulatorSceneOverlay.BotColor;
                Handles.DrawLine(c, tip, 2f);
                Handles.DrawSolidDisc(tip, Vector3.forward, 3f);
            }
        }

        //Checked against the scene object, or the prefab of a spawned player if one is set
        private static void DrawWarnings(SimPlayerSetup setup) {
            GameObject source = setup.IsSpawned ? setup.prefab : SimulatorProfiles.Resolve(setup.player);
            if (source == null) {
                if (!setup.IsSpawned) EditorGUILayout.HelpBox(setup.player.IsSet ? $"Can't find \"{setup.player.path}\" in the scene. Pick the player object below." : "Pick the player object below.", MessageType.Warning);
                else if (setup.target == SimTarget.NameContains && string.IsNullOrEmpty(setup.nameContains)) EditorGUILayout.HelpBox("Set the name to look for below.", MessageType.Warning);
                else EditorGUILayout.HelpBox("Set its Prefab (optional) to check the action names and pick the View from its children.", MessageType.None);
                return;
            }
            PlayerInput pi = source.GetComponent<PlayerInput>();
            if (pi == null) {
                EditorGUILayout.HelpBox($"{source.name} has no PlayerInput, so there is no input to press.", MessageType.Warning);
                return;
            }
            if (pi.actions == null) {
                EditorGUILayout.HelpBox("Its PlayerInput has no Actions asset.", MessageType.Warning);
                return;
            }

            SimPlayerSettings s = setup.settings;
            var missing = new List<string>();
            foreach (string a in new[] { s.moveAction, s.lookAction }) {
                if (!string.IsNullOrEmpty(a) && pi.actions.FindAction(a) == null) missing.Add(a);
            }
            if (missing.Count > 0) {
                EditorGUILayout.HelpBox($"No action named {string.Join(", ", missing)} in {pi.actions.name}. Pick another under Bot Settings, or Automatic.", MessageType.Warning);
            }
            if (string.IsNullOrEmpty(s.moveAction) && SimActionGuess.Move(pi.actions) == null) {
                EditorGUILayout.HelpBox($"Couldn't find a move action in {pi.actions.name}, so the bot can't walk paths. Pick one as Move Action under Bot Settings.", MessageType.Warning);
            }
            if (string.IsNullOrEmpty(s.lookAction) && SimActionGuess.Look(pi.actions) == null) {
                EditorGUILayout.HelpBox($"Couldn't find a look action in {pi.actions.name}, so the bot can't turn its view. Pick one as Look Action under Bot Settings.", MessageType.Warning);
            }
            if (!string.IsNullOrEmpty(s.controlScheme) && pi.actions.FindControlScheme(s.controlScheme) == null) {
                EditorGUILayout.HelpBox($"No control scheme \"{s.controlScheme}\" in {pi.actions.name}.", MessageType.Warning);
            }
            if (!string.IsNullOrEmpty(s.viewChild) && source.transform.Find(s.viewChild) == null) {
                EditorGUILayout.HelpBox($"{source.name} has no child \"{s.viewChild}\" for View Child.", MessageType.Warning);
            }
            if (!s.view.IsSet && string.IsNullOrEmpty(s.viewChild) && pi.camera == null) {
                EditorGUILayout.HelpBox("No View set: move and look input are worked out from the character's own facing. " +
                                        $"Set {(setup.IsSpawned ? "View Child" : "View")} to the camera (or camera pivot) this player looks through.", MessageType.Info);
            }
        }

        //The setup fields, saved in the Simulation asset (undoable). Edits while playing take effect straight away and are kept.
        private void DrawSetup(SimulatorProfile profile, int index, SimPlayerSetup setup) {
            var so = new SerializedObject(profile);
            SerializedProperty list = so.FindProperty(nameof(SimulatorProfile.players));
            if (index >= list.arraySize) return;
            SerializedProperty entry = list.GetArrayElementAtIndex(index);

            ToolGUI.Section("Setup");
            EditorGUI.BeginChangeCheck();
            {
                EditorGUILayout.PropertyField(entry.FindPropertyRelative(nameof(SimPlayerSetup.include)));
                EditorGUILayout.PropertyField(entry.FindPropertyRelative(nameof(SimPlayerSetup.target)));
                switch (setup.target) {
                    case SimTarget.SceneObject:
                        EditorGUILayout.PropertyField(entry.FindPropertyRelative(nameof(SimPlayerSetup.player)));
                        break;
                    case SimTarget.PlayerNumber:
                        DrawPlayerNumber(entry.FindPropertyRelative(nameof(SimPlayerSetup.playerNumber)));
                        break;
                    default:
                        EditorGUILayout.PropertyField(entry.FindPropertyRelative(nameof(SimPlayerSetup.nameContains)));
                        break;
                }
                if (setup.IsSpawned) EditorGUILayout.PropertyField(entry.FindPropertyRelative(nameof(SimPlayerSetup.prefab)));
                EditorGUILayout.PropertyField(entry.FindPropertyRelative(nameof(SimPlayerSetup.startAs)));
                EditorGUILayout.PropertyField(entry.FindPropertyRelative(nameof(SimPlayerSetup.waypoints)), true);
            }

            GUILayout.Space(4f);
            m_showSettings = EditorGUILayout.Foldout(m_showSettings, "Bot Settings (input, view, movement)", true);
            if (m_showSettings) DrawChildren(entry.FindPropertyRelative(nameof(SimPlayerSetup.settings)), setup);
            m_showPerception = EditorGUILayout.Foldout(m_showPerception, "Perception (targets, vision)", true);
            if (m_showPerception) DrawChildren(entry.FindPropertyRelative(nameof(SimPlayerSetup.perception)), setup);

            bool changed = EditorGUI.EndChangeCheck() | so.hasModifiedProperties;
            if (changed) {
                so.ApplyModifiedProperties();
                ApplyLive(setup);
            }
            if (Application.isPlaying) {
                GUILayout.Space(4f);
                GUILayout.Label($"Saved in {profile.name}: changes made while playing take effect straight away and are kept after Play. " +
                                "Start As takes effect next Play.", EditorStyles.wordWrappedMiniLabel);
            }

            if (!Application.isPlaying) {
                GUILayout.Space(10f);
                Color prev = GUI.backgroundColor;
                GUI.backgroundColor = ToolGUI.Danger;
                if (GUILayout.Button("Remove From Simulation", GUILayout.Width(170f))) {
                    Undo.RecordObject(profile, "Remove Simulated Player");
                    profile.players.RemoveAt(index);
                    EditorUtility.SetDirty(profile);
                    m_selectedSetup = Mathf.Max(0, index - 1);
                    GUIUtility.ExitGUI();
                }
                GUI.backgroundColor = prev;
            }
        }

        //Shown counting from 1, like people do; stored from 0, like PlayerInput.playerIndex
        private static void DrawPlayerNumber(SerializedProperty prop) {
            var label = new GUIContent("Player Number", "1 = the first player to join (PlayerInput.playerIndex 0), placed in the scene or spawned");
            int shown = EditorGUILayout.IntField(label, prop.intValue + 1);
            prop.intValue = Mathf.Max(0, shown - 1);
        }

        private static void DrawChildren(SerializedProperty parent, SimPlayerSetup setup) {
            EditorGUI.indentLevel++;
            SerializedProperty it = parent.Copy();
            //Hidden properties count too: the player list is [HideInInspector], so Unity counts everything inside it
            //as hidden (NextVisible would skip every field, and the end would land past the following players)
            SerializedProperty end = parent.GetEndProperty(true);
            int depth = parent.depth + 1;
            InputActionAsset actions = ActionsFor(setup);
            bool enter = true;
            while (it.Next(enter) && !SerializedProperty.EqualContents(it, end) && it.depth >= depth) {
                enter = false;
                if (it.depth > depth) continue;
                //Scene references mean nothing for spawned players, and child paths nothing for scene ones
                if (setup.IsSpawned && (it.name == nameof(SimPlayerSettings.view) || it.name == nameof(SimPlayerSettings.watchOnly))) continue;
                if (!setup.IsSpawned && (it.name == nameof(SimPlayerSettings.viewChild) || it.name == nameof(SimPlayerSettings.watchOnlyChildren))) continue;

                if (it.name == nameof(SimPlayerSettings.viewChild) && setup.prefab != null) ChildPathPopup(it, setup.prefab.transform);
                else if (actions != null && it.name == nameof(SimPlayerSettings.moveAction)) ActionPopup(it, actions, AutomaticLabel(SimActionGuess.Move(actions)));
                else if (actions != null && it.name == nameof(SimPlayerSettings.lookAction)) ActionPopup(it, actions, AutomaticLabel(SimActionGuess.Look(actions)));
                else if (actions != null && actions.controlSchemes.Count > 0 && it.name == nameof(SimPlayerSettings.controlScheme)) SchemePopup(it, actions, "(PlayerInput's default)");
                else if (actions != null && actions.controlSchemes.Count > 0 && it.name == nameof(SimPlayerSettings.humanControlScheme)) SchemePopup(it, actions, "(whatever fits your devices)");
                else EditorGUILayout.PropertyField(it, true);
            }
            EditorGUI.indentLevel--;
        }

        //The actions this player reads: its PlayerInput's (the scene object's, or the prefab's for a spawned
        //player), else the project-wide actions. Null: unknown, so the names are typed in.
        private static InputActionAsset ActionsFor(SimPlayerSetup setup) {
            GameObject source = setup.IsSpawned ? setup.prefab : SimulatorProfiles.Resolve(setup.player);
            PlayerInput pi = source != null ? source.GetComponent<PlayerInput>() : null;
            if (pi != null && pi.actions != null) return pi.actions;
            return InputSystem.actions;
        }

        private static string AutomaticLabel(InputAction found) => found != null ? $"Automatic ({found.name})" : "Automatic (none found)";

        //Pick one of the player's actions. Saved as its name, or "Map/Action" when two maps share the name.
        private static void ActionPopup(SerializedProperty prop, InputActionAsset actions, string emptyLabel) {
            var all = new List<InputAction>();
            foreach (InputActionMap map in actions.actionMaps) all.AddRange(map.actions);
            bool oneMap = actions.actionMaps.Count <= 1;

            var values = new List<string> { "" };
            var labels = new List<GUIContent> { new GUIContent(emptyLabel) };
            foreach (InputAction a in all) {
                bool shared = all.Count(o => string.Equals(o.name, a.name, System.StringComparison.OrdinalIgnoreCase)) > 1;
                values.Add(shared ? $"{a.actionMap.name}/{a.name}" : a.name);
                string kind = a.type == InputActionType.Button ? "Button" : !string.IsNullOrEmpty(a.expectedControlType) ? a.expectedControlType : a.type.ToString();
                labels.Add(new GUIContent(oneMap ? $"{a.name}  ({kind})" : $"{a.actionMap.name}/{a.name}  ({kind})"));
            }

            string saved = prop.stringValue;
            int current = string.IsNullOrEmpty(saved) ? 0 : -1;
            if (current < 0) {
                InputAction found = actions.FindAction(saved);
                if (found != null) current = all.IndexOf(found) + 1;
            }
            if (current < 0) {
                values.Add(saved);
                labels.Add(new GUIContent($"{saved}  (not in {actions.name})"));
                current = values.Count - 1;
            }

            int picked = EditorGUILayout.Popup(new GUIContent(prop.displayName, prop.tooltip), current, labels.ToArray());
            if (picked != current) prop.stringValue = values[picked];
        }

        private static void SchemePopup(SerializedProperty prop, InputActionAsset actions, string emptyLabel) {
            var values = new List<string> { "" };
            var labels = new List<GUIContent> { new GUIContent(emptyLabel) };
            foreach (InputControlScheme scheme in actions.controlSchemes) {
                values.Add(scheme.name);
                labels.Add(new GUIContent(scheme.name));
            }

            int current = values.FindIndex(v => string.Equals(v, prop.stringValue, System.StringComparison.OrdinalIgnoreCase));
            if (current < 0) {
                values.Add(prop.stringValue);
                labels.Add(new GUIContent($"{prop.stringValue}  (not in {actions.name})"));
                current = values.Count - 1;
            }

            int picked = EditorGUILayout.Popup(new GUIContent(prop.displayName, prop.tooltip), current, labels.ToArray());
            if (picked != current) prop.stringValue = values[picked];
        }

        //Pick a child of the prefab by path, e.g. "CameraRoot/Pivot"
        private static void ChildPathPopup(SerializedProperty prop, Transform root) {
            var paths = new List<string> { "(none)" };
            foreach (Transform t in root.GetComponentsInChildren<Transform>(true)) {
                if (t != root) paths.Add(AnimationUtility.CalculateTransformPath(t, root));
            }
            int current = Mathf.Max(0, paths.IndexOf(prop.stringValue));
            if (current == 0 && !string.IsNullOrEmpty(prop.stringValue)) {
                paths.Add(prop.stringValue + " (missing)");
                current = paths.Count - 1;
            }

            int picked = EditorGUILayout.Popup(new GUIContent(prop.displayName, prop.tooltip), current, paths.ToArray());
            if (picked != current) prop.stringValue = picked == 0 ? "" : paths[picked];
        }


        // --------STYLES-------

        private static void InitStyles() {
            if (s_nameStyle != null) return;
            s_nameStyle = new GUIStyle(EditorStyles.boldLabel) { clipping = TextClipping.Clip };
            s_subStyle = new GUIStyle(EditorStyles.miniLabel) { clipping = TextClipping.Clip };
            s_badgeStyle = new GUIStyle(EditorStyles.miniBoldLabel) { alignment = TextAnchor.MiddleRight };
            s_bigStyle = new GUIStyle(EditorStyles.boldLabel) { fontSize = 15 };
        }
    }
}
