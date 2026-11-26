using System;
using System.Collections.Generic;
using System.Text;
using AIToolkit;
using AIToolkit.Common;
#if UNITY_EDITOR
using UnityEditor;
#endif
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;

namespace AIToolkit.Simulation {

    //Runs a simulation. Not placed in scenes: when Play starts in Simulation Mode (or a scene with a
    //Simulation asset loads during one), it creates itself from that scene's asset and gives each player set
    //up there an AIAgent and a SimulatedPlayer, as they join. A normal Play leaves the scene untouched.
    //While simulating it tracks who you watch and control, and gives you a free camera and a HUD with hotkeys.
    [DisallowMultipleComponent]
    [DefaultExecutionOrder(-100)]
    [AddComponentMenu("")]
    public class Simulator : MonoBehaviour {
        // --------VARIABLES AND DECLARATIONS---------

        public static Simulator Active { get; private set; }

        //The player the cameras and HUD follow: the one you control, else the one you picked to watch
        public static SimulatedPlayer Watched { get; private set; }

        //Watched player, control or free camera changed, or a simulation started or ended
        public static event Action Changed;

        //A simulation is running
        public static bool IsSimulating => Active != null;

        //Editor: Play simulates only with Simulation Mode on (Simulator window). Remembered per project.
        public static bool SimulationMode {
            get {
#if UNITY_EDITOR
                return EditorPrefs.GetBool(ModePrefKey, false);
#else
                return false;
#endif
            }
            set {
#if UNITY_EDITOR
                EditorPrefs.SetBool(ModePrefKey, value);
#endif
            }
        }

        private static string ModePrefKey => "AIToolkit.Simulator.Mode." + Application.dataPath;

        //Finds a scene's Simulation asset. The Editor sets this (it looks the asset up by scene); without it,
        //the assets loaded with the game are searched (a build includes those with Simulate In Builds on).
        public static Func<Scene, SimulatorProfile> ProfileFinder;

        private static readonly List<PlayerInput> s_silenced = new List<PlayerInput>();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics() {
            Active = null;
            Watched = null;
            Changed = null;
            s_silenced.Clear();
        }

        //The settings and players, from the Simulation asset. Edits (e.g. in the window) take effect while playing.
        public SimulatorProfile Profile { get; private set; }
        public List<SimPlayerSetup> Players => Profile.players;
        public Scene Scene { get; private set; }

        public bool ShowHud { get; set; }

        public SimFreeCamera FreeCamera { get; private set; }
        public bool FreeCameraOn => FreeCamera != null && FreeCamera.enabled;

        private GUIStyle m_hudStyle;


        // --------STARTING-------

        //Before the first scene's objects wake up, so the virtual devices exist by the time its PlayerInputs look for some
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void Boot() {
            SceneManager.sceneLoaded -= OnSceneLoaded;
            SceneManager.sceneLoaded += OnSceneLoaded;
            SceneManager.sceneUnloaded -= OnSceneUnloaded;
            SceneManager.sceneUnloaded += OnSceneUnloaded;

            for (int i = 0; i < SceneManager.sceneCount && Active == null; i++) StartIfWanted(SceneManager.GetSceneAt(i));
        }

        private static void OnSceneLoaded(Scene scene, LoadSceneMode mode) {
            if (Active != null && mode == LoadSceneMode.Single && Active.Scene != scene) Active.Shutdown();
            if (Active == null) StartIfWanted(scene);
        }

        private static void OnSceneUnloaded(Scene scene) {
            if (Active != null && Active.Scene == scene) Active.Shutdown();
        }

        private static void StartIfWanted(Scene scene) {
            SimulatorProfile profile = FindProfile(scene);
            if (profile == null) return;
            bool wanted = Application.isEditor ? SimulationMode : profile.simulateInBuilds;
            if (wanted) Create(profile, scene);
        }

        //Start simulating now, e.g. from the Simulator window during a normal Play. Players already in the
        //scene get their bots straight away. Null if the scene has no Simulation asset.
        public static Simulator StartSimulating(Scene scene) {
            if (Active != null) return Active;
            SimulatorProfile profile = FindProfile(scene);
            return profile != null ? Create(profile, scene) : null;
        }

        public static SimulatorProfile FindProfile(Scene scene) {
            if (!scene.IsValid()) return null;
            if (ProfileFinder != null) return ProfileFinder(scene);
            foreach (SimulatorProfile p in Resources.FindObjectsOfTypeAll<SimulatorProfile>()) {
                if (p.IsFor(scene)) return p;
            }
            return null;
        }

        private static Simulator Create(SimulatorProfile profile, Scene scene) {
            var go = new GameObject("Simulator");
            go.SetActive(false);
            DontDestroyOnLoad(go);
            var sim = go.AddComponent<Simulator>();
            sim.Profile = profile;
            sim.Scene = scene;
            go.SetActive(true);     //Awake runs now, with the profile set
            return sim;
        }

        private void Shutdown() {
            if (Active == this) Active = null;
            Destroy(gameObject);
        }


        // --------UNITY-------

        private void Awake() {
            if (Profile == null) {
                //A Simulator object saved in a scene by an older version
                Debug.LogWarning("[Simulator] This scene has a Simulator object from an older version. It's no longer needed: " +
                                 "the Simulator creates itself when you Play in Simulation Mode. Delete the object, and set the scene up " +
                                 "again in Tools > Simulator > Simulator Window.", this);
                Destroy(this);
                return;
            }
            if (Active != null && Active != this) {
                Destroy(gameObject);
                return;
            }
            Active = this;
            ShowHud = Profile.showHud;
            SimInput.InputWhenUnfocused = Profile.inputWhenUnfocused;

            var cam = new GameObject("Simulator Free Camera");
            cam.transform.SetParent(transform, false);
            FreeCamera = cam.AddComponent<SimFreeCamera>();
            FreeCamera.enabled = false;

            //Devices for every player ahead of time, so PlayerInputs starting up find free ones instead of coming up empty
            foreach (SimPlayerSetup setup in Players) {
                if (setup.include) PrepareDevices(setup);
            }
            Changed?.Invoke();
        }

        //Players already there (scene ones, or all of them when started during Play) get their bots before their own Start
        private void Start() => ScanForNewPlayers();

        private void OnDestroy() {
            foreach (SimInput spare in m_spare.Values) spare.Dispose();
            m_spare.Clear();
            if (Active == this) {
                Active = null;
                Changed?.Invoke();
            }
        }

        private void Update() {
            if (Active != this) return;
            ScanForNewPlayers();
            if (Watched == null && SimulatedPlayer.All.Count > 0) Watch(Pick());

            Keyboard kb = SimInput.RealKeyboard;
            if (kb == null) return;
            if (Pressed(kb, Profile.freeCameraKey)) SetFreeCamera(!FreeCameraOn);
            if (Pressed(kb, Profile.watchNextKey)) WatchNext();
            if (Pressed(kb, Profile.takeControlKey) && Watched != null) ToggleControl(Watched);
            if (Pressed(kb, Profile.hudKey)) ShowHud = !ShowHud;
            if (Pressed(kb, Profile.debugDrawKey)) GameViewDebugDraw.Enabled = !GameViewDebugDraw.Enabled;
        }

        private static bool Pressed(Keyboard kb, Key key) => key != Key.None && kb[key].wasPressedThisFrame;

        //The one you control, else the first bot
        private static SimulatedPlayer Pick() {
            foreach (SimulatedPlayer p in SimulatedPlayer.All) {
                if (p.Mode == SimControl.Human) return p;
            }
            return SimulatedPlayer.All.Count > 0 ? SimulatedPlayer.All[0] : null;
        }


        // --------PLAYERS-------

        private readonly HashSet<PlayerInput> m_seen = new HashSet<PlayerInput>();
        private readonly List<PlayerInput> m_scan = new List<PlayerInput>();
        private readonly Dictionary<SimPlayerSetup, SimInput> m_spare = new Dictionary<SimPlayerSetup, SimInput>();

        //Gives one player its bot: an AIAgent (its brain) and a SimulatedPlayer (its hands on the input)
        private SimulatedPlayer Attach(SimPlayerSetup setup, GameObject go) {
            if (setup == null || go == null) return null;
            SimulatedPlayer existing = go.GetComponent<SimulatedPlayer>();
            if (existing != null) return existing;
            if (go.GetComponent<PlayerInput>() == null) {
                Debug.LogWarning($"[Simulator] \"{go.name}\" has no PlayerInput, so there is no input to press", go);
                return null;
            }

            AIAgent agent = go.GetComponent<AIAgent>();
            if (agent == null) agent = go.AddComponent<AIAgent>();
            agent.behaviorTree = setup.behaviorTree;
            ApplySettings(setup, agent);

            if (m_spare.TryGetValue(setup, out SimInput spare)) m_spare.Remove(setup);
            SimulatedPlayer player = go.AddComponent<SimulatedPlayer>();
            player.Configure(setup, spare);

            //Ready for the next one (another match, or this player respawning)
            if (setup.IsSpawned && setup.include && Players.Contains(setup)) PrepareDevices(setup);
            return player;
        }

        private static void ApplySettings(SimPlayerSetup setup, AIAgent agent) {
            setup.perception.ApplyTo(agent);
            agent.waypoints = SimSceneRef.ResolveAll(setup.waypoints);
            agent.stoppingDistance = setup.settings.stoppingDistance;
        }

        //After a setup is edited while playing: its players pick up the new tree, perception, waypoints and view
        public void Refresh(SimPlayerSetup setup) {
            foreach (SimulatedPlayer p in SimulatedPlayer.All) {
                if (p == null || p.Setup != setup || p.Agent == null) continue;
                ApplySettings(setup, p.Agent);
                if (p.Agent.behaviorTree != setup.behaviorTree) p.Agent.SetBehaviorTree(setup.behaviorTree);
                p.FindSceneObjects();
                p.SetWatched(p == Watched);
            }
            Rescan();
        }

        //Look at every player again, e.g. after a setup is added or its target changed while playing
        public void Rescan() => m_seen.Clear();

        //Virtual devices made before the player exists. A PlayerInput pairs with free devices the moment
        //it starts; with these around it doesn't come up empty (and warn) when yours are taken.
        private void PrepareDevices(SimPlayerSetup setup) {
            if (m_spare.ContainsKey(setup)) return;

            bool keyboard, mouse, gamepad;
            PlayerInput prefabInput = setup.prefab != null ? setup.prefab.GetComponent<PlayerInput>() : null;
            if (prefabInput != null && prefabInput.actions != null) {
                InputActionAsset actions = prefabInput.actions;
                string scheme = !string.IsNullOrEmpty(setup.settings.controlScheme) ? setup.settings.controlScheme : prefabInput.defaultControlScheme;
                InputControlScheme? found = actions.controlSchemes.Count == 0 ? (InputControlScheme?)null
                    : !string.IsNullOrEmpty(scheme) && actions.FindControlScheme(scheme).HasValue ? actions.FindControlScheme(scheme) : actions.controlSchemes[0];
                SimulatedPlayer.NeededDevices(found, out keyboard, out mouse, out gamepad);
            }
            else {
                //Nothing to look at yet: guess from the scheme's name (wrong guesses are replaced when the player joins)
                string scheme = (setup.settings.controlScheme ?? "").ToLowerInvariant();
                gamepad = scheme.Contains("pad") || scheme.Length == 0;
                keyboard = mouse = !scheme.Contains("pad");
            }
            m_spare[setup] = new SimInput(setup.Name, keyboard, mouse, gamepad);
        }

        //Players that joined since last frame
        private void ScanForNewPlayers() {
            m_scan.Clear();
            foreach (PlayerInput pi in PlayerInput.all) {
                if (pi != null && m_seen.Add(pi)) m_scan.Add(pi);
            }
            foreach (PlayerInput pi in m_scan) {
                if (pi.GetComponent<SimulatedPlayer>() != null) continue;
                SimPlayerSetup setup = SetupFor(pi);
                if (setup != null) Attach(setup, pi.gameObject);
            }
            if (Time.frameCount % 120 == 0) m_seen.RemoveWhere(p => p == null);
        }

        //A setup naming this exact scene object wins over a Player Number or name match
        private SimPlayerSetup SetupFor(PlayerInput input) {
            foreach (SimPlayerSetup s in Players) {
                if (s.include && s.target == SimTarget.SceneObject && s.Matches(input)) return s;
            }
            foreach (SimPlayerSetup s in Players) {
                if (s.include && s.IsSpawned && s.Matches(input)) return s;
            }
            return null;
        }

        //For game code: simulate this player with the named setup (its Display Name, or its tree's name).
        //E.g. Simulator.Simulate(spawnedPlayer, "Runner"). Does nothing unless a simulation is running.
        public static SimulatedPlayer Simulate(GameObject player, string setupName) {
            if (!IsSimulating || player == null) return null;
            SimPlayerSetup setup = Active.Profile.FindSetup(setupName);
            if (setup == null) {
                Debug.LogWarning($"[Simulator] No player setup named \"{setupName}\" for {player.name}", player);
                return null;
            }
            return Active.Attach(setup, player);
        }

        //Same, with a setup made in code
        public static SimulatedPlayer Simulate(GameObject player, SimPlayerSetup setup) {
            if (!IsSimulating || player == null || setup == null) return null;
            return Active.Attach(setup, player);
        }


        // --------WATCHING AND CONTROL-------

        public static void Watch(SimulatedPlayer player) {
            Watched = player;
            foreach (SimulatedPlayer p in SimulatedPlayer.All) p.SetWatched(p == player);
            Changed?.Invoke();
        }

        public static void WatchNext() {
            List<SimulatedPlayer> all = SimulatedPlayer.All;
            if (all.Count == 0) return;
            int i = Watched != null ? all.IndexOf(Watched) : -1;
            Watch(all[(i + 1) % all.Count]);
        }

        //You play this character (or give it back to its tree if you already do)
        public static void ToggleControl(SimulatedPlayer player) {
            if (player == null) return;
            player.SetMode(player.Mode == SimControl.Human ? SimControl.Bot : SimControl.Human);
        }

        public static SimulatedPlayer HumanControlled {
            get {
                foreach (SimulatedPlayer p in SimulatedPlayer.All) {
                    if (p.Mode == SimControl.Human) return p;
                }
                return null;
            }
        }

        //Called by SimulatedPlayer when you take it over: only one at a time, and your keyboard
        //stops driving any ordinary (not simulated) players
        internal static void HumanTakingOver(SimulatedPlayer player) {
            foreach (SimulatedPlayer p in SimulatedPlayer.All.ToArray()) {
                if (p != player && p.Mode == SimControl.Human) p.SetMode(SimControl.Bot);
            }

            foreach (PlayerInput pi in PlayerInput.all) {
                if (pi == null || pi.GetComponent<SimulatedPlayer>() != null || !pi.inputIsActive) continue;
                pi.DeactivateInput();
                s_silenced.Add(pi);
            }

            if (Active != null && Active.FreeCameraOn) Active.SetFreeCamera(false);
            Watch(player);
        }

        internal static void HumanLeft(SimulatedPlayer player) {
            if (HumanControlled == null) {
                foreach (PlayerInput pi in s_silenced) {
                    if (pi != null) pi.ActivateInput();
                }
                s_silenced.Clear();
            }
            Changed?.Invoke();
        }

        internal static void PlayerStarted(SimulatedPlayer player) {
            //Only the watched player's camera rig and HUD are on
            player.SetWatched(player == Watched);
            if (player.Mode == SimControl.Human || Watched == null) Watch(player);
            else Changed?.Invoke();
        }


        // --------FREE CAMERA-------

        public void SetFreeCamera(bool on) {
            if (FreeCamera == null || on == FreeCameraOn) return;

            //While flying, your keyboard moves the camera, not the player you control
            SimulatedPlayer human = HumanControlled;
            if (human != null && human.PlayerInput != null) {
                if (on) human.PlayerInput.DeactivateInput();
                else human.PlayerInput.ActivateInput();
            }

            FreeCamera.speed = Profile.freeCameraSpeed;
            FreeCamera.enabled = on;
            Changed?.Invoke();
        }


        // --------HUD-------

        private void OnGUI() {
            if (Active != this || !ShowHud) return;
            if (m_hudStyle == null) {
                m_hudStyle = new GUIStyle(GUI.skin.box) {
                    alignment = TextAnchor.UpperLeft,
                    richText = true,
                    fontSize = 12,
                    padding = new RectOffset(8, 8, 6, 6)
                };
            }

            var sb = new StringBuilder();
            sb.Append("<b>SIMULATOR</b>   ");
            sb.Append($"{Profile.freeCameraKey}: free camera{(FreeCameraOn ? " <color=#7fd4ff>(on)</color>" : "")} · ");
            sb.Append($"{Profile.watchNextKey}: watch next · {Profile.takeControlKey}: take / give back control · ");
            sb.Append($"{Profile.debugDrawKey}: debug draw{(GameViewDebugDraw.Enabled ? " <color=#7fd4ff>(on)</color>" : "")} · {Profile.hudKey}: hide\n");
            if (FreeCameraOn) sb.Append("<color=#7fd4ff>Free camera: hold right mouse to look, WASD / QE to fly, Shift faster, wheel for speed</color>\n");

            foreach (SimulatedPlayer p in SimulatedPlayer.All) {
                string marker = p == Watched ? "►" : "  ";
                string mode = p.Mode == SimControl.Human ? "<color=#ffd34d>YOU</color>"
                    : p.Mode == SimControl.Bot ? "<color=#7fd4ff>BOT</color>" : "<color=#999999>IDLE</color>";
                sb.Append($"{marker} <b>{p.DisplayName}</b> [{mode}]");

                BehaviorTreeRunner r = p.Agent != null ? p.Agent.Runner : null;
                if (p.Mode == SimControl.Bot && r != null) {
                    string branch = r.ActiveBranch != null ? r.ActiveBranch.DisplayName : "-";
                    string action = r.ActiveAction != null ? r.ActiveAction.DisplayName : "-";
                    sb.Append($"  {branch} › {action}");
                }
                if (p.Mode == SimControl.Bot && p.Input != null && p.Input.LastSent.Length > 0) sb.Append($"  <color=#aaaaaa>[{p.Input.LastSent}]</color>");
                sb.Append('\n');
            }

            var content = new GUIContent(sb.ToString().TrimEnd('\n'));
            float width = Mathf.Min(Screen.width - 20f, 720f);
            float height = m_hudStyle.CalcHeight(content, width);
            GUI.Box(new Rect(10f, 10f, width, height), content, m_hudStyle);
        }
    }
}
