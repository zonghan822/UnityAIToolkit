using System;
using System.Collections.Generic;
using AIToolkit;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Users;

namespace AIToolkit.Simulation {

    //Who is playing a simulated player right now
    public enum SimControl {
        Bot,    //its AIAgent's behavior tree, pressing virtual keys
        Human,  //you, with your real keyboard / mouse / gamepad
        Idle    //nobody: no input at all
    }

    //Added to a player character (one with a PlayerInput) by the Simulator when Play starts in Simulation Mode;
    //set it up in the Simulator window, not by hand. It gives the character its own virtual keyboard / mouse /
    //gamepad and lets the AIAgent's behavior tree play it by pressing them, so the game can't tell a bot from
    //a person. You can take over at any time (Simulator window, or the Simulator's hotkey) and hand it back.
    //Movement nodes (Move To Point, Chase Target, Patrol...) become move input and turning nodes (Face Target,
    //Look Around...) become look input, on the game's move and look actions (found automatically unless set).
    //Any other action (jump, sprint, shoot...) is pressed by Input nodes in the tree, e.g. Press Action.
    [DisallowMultipleComponent]
    [DefaultExecutionOrder(-90)]
    [RequireComponent(typeof(PlayerInput), typeof(AIAgent))]
    [AddComponentMenu("")]
    public class SimulatedPlayer : AIMotor {
        // --------VARIABLES AND DECLARATIONS---------

        public static readonly List<SimulatedPlayer> All = new List<SimulatedPlayer>();
        public static event Action<SimulatedPlayer> ModeChanged;

        //Statics survive entering Play Mode when domain reload is off, so start each session clean
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics() {
            All.Clear();
            ModeChanged = null;
        }

        //Set by the Simulator from this player's setup in the Simulator window
        public SimPlayerSettings Settings { get; private set; } = new SimPlayerSettings();
        //The setup it came from (several spawned players can share one)
        public SimPlayerSetup Setup { get; private set; }
        private SimControl m_startAs = SimControl.Bot;
        private Transform m_view;
        private readonly List<GameObject> m_watchOnly = new List<GameObject>();

        public SimControl Mode { get; private set; } = SimControl.Bot;
        public bool IsStarted => Input != null;
        public SimInput Input { get; private set; }
        public PlayerInput PlayerInput { get; private set; }
        public AIAgent Agent { get; private set; }

        public string DisplayName => string.IsNullOrEmpty(Settings.displayName) ? name : Settings.displayName;
        public Transform View => m_view != null ? m_view : PlayerInput != null && PlayerInput.camera != null ? PlayerInput.camera.transform : transform;
        public string CurrentScheme => PlayerInput != null && PlayerInput.user.valid ? PlayerInput.currentControlScheme : null;

        //Where the view is turning to this frame, if anywhere (for the Scene view)
        public bool HasLookGoal { get; private set; }
        public Vector3 LookGoalPoint { get; private set; }
        //The view is within Aim Tolerance of where it's turning to
        public bool OnTarget { get; private set; }
        //Last move / look input sent, in the action's own units
        public Vector2 MoveSent { get; private set; }
        public Vector2 LookSent { get; private set; }

        //Goals set by tree nodes; each lasts a moment so trees that tick slower than the frame rate still work
        private const float GoalLifetime = 0.15f;
        private Vector3 m_aimPoint, m_facePoint;
        private float m_aimTime = -1f, m_faceTime = -1f, m_turnTime = -1f, m_rawMoveTime = -1f, m_driveTime = -1f;
        private float m_turnYaw, m_turnPitch;
        private Vector2 m_rawMove;
        private Vector3 m_moveWorld;

        //How far the view turns per unit of look input, learned while playing (any game, any sensitivity)
        private float m_gainYaw, m_gainPitch;
        private float m_obsYaw, m_obsPitch, m_sentYaw, m_sentPitch;
        private int m_flipVotesYaw, m_flipVotesPitch;
        private float m_lastYaw, m_lastPitch;
        private bool m_haveLastView;
        private bool m_lookKindKnown, m_lookIsDelta;

        private NavMeshPath m_navPath;
        private readonly Vector3[] m_corners = new Vector3[64];
        private int m_cornerCount, m_corner;
        private Vector3 m_pathDestination;
        private float m_nextRepath;

        private Vector3 m_lastPosition;
        private float m_speed;
        private bool m_warnedActions;
        private int m_moveNotHeardFrames;


        // --------UNITY-------

        private void Awake() {
            PlayerInput = GetComponent<PlayerInput>();
            Agent = GetComponent<AIAgent>();
        }

        //Called by the Simulator straight after adding this component. `spare`: devices the Simulator made
        //for this setup before the player existed, used if they fit its control scheme.
        internal void Configure(SimPlayerSetup setup, SimInput spare) {
            if (Input != null) return;
            Setup = setup;
            Settings = setup != null ? setup.settings : new SimPlayerSettings();
            m_startAs = setup != null ? setup.startAs : SimControl.Bot;
            FindSceneObjects();

            NeededDevices(BotScheme(), out bool keyboard, out bool mouse, out bool gamepad);
            if (spare != null && (!keyboard || spare.Keyboard != null) && (!mouse || spare.Mouse != null) && (!gamepad || spare.Gamepad != null)) {
                Input = spare;
            }
            else {
                spare?.Dispose();
                Input = new SimInput(DisplayName, keyboard, mouse, gamepad);
            }
        }

        //The move and look actions it drives: the ones set under Bot Settings, else found in the game's actions
        public string MoveActionName { get; private set; } = "";
        public string LookActionName { get; private set; } = "";

        private void FindActions() {
            InputActionAsset actions = PlayerInput != null ? PlayerInput.actions : null;
            MoveActionName = !string.IsNullOrEmpty(Settings.moveAction) ? Settings.moveAction : SimActionGuess.PathOf(SimActionGuess.Move(actions));
            LookActionName = !string.IsNullOrEmpty(Settings.lookAction) ? Settings.lookAction : SimActionGuess.PathOf(SimActionGuess.Look(actions));
            m_lookKindKnown = false;
        }

        //The View and Watch Only objects, found from their paths, and the move and look actions.
        //Again after they're changed in the Simulator window.
        internal void FindSceneObjects() {
            FindActions();
            m_view = null;
            if (Settings.view != null && Settings.view.IsSet) {
                m_view = Settings.view.ResolveTransform();
                if (m_view == null) Debug.LogWarning($"[Simulator] Can't find \"{Settings.view.path}\" for {name}'s View", this);
            }
            if (m_view == null && !string.IsNullOrEmpty(Settings.viewChild)) {
                m_view = transform.Find(Settings.viewChild);
                if (m_view == null) Debug.LogWarning($"[Simulator] \"{name}\" has no child \"{Settings.viewChild}\" for its View", this);
            }

            m_watchOnly.Clear();
            if (Settings.watchOnly != null) {
                foreach (SimSceneRef r in Settings.watchOnly) {
                    GameObject go = r != null ? r.Resolve() : null;
                    if (go != null) m_watchOnly.Add(go);
                }
            }
            if (Settings.watchOnlyChildren != null) {
                foreach (string path in Settings.watchOnlyChildren) {
                    Transform t = string.IsNullOrEmpty(path) ? null : transform.Find(path);
                    if (t != null) m_watchOnly.Add(t.gameObject);
                }
            }
        }

        private void OnEnable() {
            if (!All.Contains(this)) All.Add(this);
        }

        private void OnDisable() {
            All.Remove(this);
            if (Input != null) {
                Input.ReleaseAll();
                Input.Flush();
            }
        }

        private void OnDestroy() {
            Input?.Dispose();
            Input = null;
            //Destroyed while you were playing it (e.g. it died): give your keyboard back to the rest of the game
            if (Mode == SimControl.Human) Simulator.HumanLeft(this);
        }

        private void Start() {
            m_lastPosition = transform.position;

            //Added by hand rather than by the Simulator: do nothing
            if (Input == null) {
                Debug.LogWarning($"\"{name}\" has a Simulated Player that the Simulator didn't set up. Add the player in the Simulator window instead.", this);
                enabled = false;
                return;
            }

            if (PlayerInput != null) PlayerInput.neverAutoSwitchControlSchemes = true;

            //Starts as a bot (virtual devices, brain running), then switches if told to start otherwise
            Mode = SimControl.Bot;
            PairVirtualDevices();
            SetMode(m_startAs);

            WarnAboutMissingActions();
            Simulator.PlayerStarted(this);
        }

        private void LateUpdate() {
            UpdateSpeed();
            if (Input == null) return;

            if (Mode != SimControl.Bot) {
                Input.Flush();
                return;
            }

            LearnLookGain();

            MoveSent = ComputeMove();
            if (MoveNotHeard()) {
                //Let go of everything for a frame; next frame it's all pressed again, as fresh presses
                Input.ReleaseAll();
                Input.Flush();
                return;
            }
            ApplyVector(MoveActionName, MoveSent, false);

            LookSent = ComputeLook();
            ApplyVector(LookActionName, LookSent, true);
            ApplyActionValues();

            Input.Flush();
        }

        private void UpdateSpeed() {
            float dt = Time.deltaTime;
            if (dt <= 0f) return;
            Vector3 delta = transform.position - m_lastPosition;
            delta.y = 0f;
            m_speed = Mathf.Lerp(m_speed, delta.magnitude / dt, 0.3f);
            m_lastPosition = transform.position;
        }


        // --------CONTROL-------

        //Bot: the tree plays. Human: you play with your real devices. Idle: nobody.
        public void SetMode(SimControl mode) {
            if (Input == null) {
                m_startAs = mode;
                return;
            }
            if (mode == Mode) return;

            SimControl old = Mode;
            Mode = mode;
            Input.ReleaseAll();
            Input.Flush();
            ClearGoals();

            if (mode == SimControl.Human) {
                Agent.SetBrainPaused(true);
                Simulator.HumanTakingOver(this);
                PairRealDevices();
            }
            else {
                if (old == SimControl.Human) PairVirtualDevices();
                Agent.SetBrainPaused(mode == SimControl.Idle);
                if (old == SimControl.Human) Simulator.HumanLeft(this);
            }

            ModeChanged?.Invoke(this);
        }

        private void ClearGoals() {
            m_aimTime = m_faceTime = m_turnTime = m_rawMoveTime = m_driveTime = -1f;
            m_moveWorld = Vector3.zero;
            m_cornerCount = 0;
            HasLookGoal = false;
            OnTarget = false;
            MoveSent = LookSent = Vector2.zero;
            m_actionValues.Clear();
        }


        // --------OTHER ACTIONS-------

        //Values held on any stick- or axis-type action by Set Action Value nodes: action → (value, when last set)
        private readonly Dictionary<string, KeyValuePair<Vector2, float>> m_actionValues = new Dictionary<string, KeyValuePair<Vector2, float>>();
        private static readonly List<string> s_staleActions = new List<string>();

        //Holds a value on the named action (its stick, axis or keys). Call every tick; it lets go a moment after the
        //calls stop. The Move action goes through Move Input instead, so the bot's own movement doesn't fight it.
        public void SetActionValue(string actionName, Vector2 value) {
            if (string.IsNullOrEmpty(actionName)) return;
            InputAction target = FindAction(actionName);
            if (target != null && target == FindAction(MoveActionName)) {
                MoveRaw(value);
                return;
            }
            m_actionValues[actionName] = new KeyValuePair<Vector2, float>(value, Time.time);
        }

        public void ClearActionValue(string actionName) {
            if (actionName == null || !m_actionValues.Remove(actionName)) return;
            if (Mode == SimControl.Bot && Input != null) ApplyVector(actionName, Vector2.zero, false);
        }

        private void ApplyActionValues() {
            if (m_actionValues.Count == 0) return;
            s_staleActions.Clear();
            foreach (KeyValuePair<string, KeyValuePair<Vector2, float>> kv in m_actionValues) {
                bool fresh = Fresh(kv.Value.Value);
                ApplyVector(kv.Key, fresh ? kv.Value.Key : Vector2.zero, false);
                if (!fresh) s_staleActions.Add(kv.Key);
            }
            foreach (string name in s_staleActions) m_actionValues.Remove(name);
        }


        // --------DEVICES-------

        private InputControlScheme? BotScheme() => FindScheme(!string.IsNullOrEmpty(Settings.controlScheme) ? Settings.controlScheme
            : PlayerInput != null ? PlayerInput.defaultControlScheme : null, true);

        //The named scheme, else (if allowed) the first one. Null when the actions have no schemes.
        private InputControlScheme? FindScheme(string schemeName, bool firstIfMissing) {
            InputActionAsset actions = PlayerInput != null ? PlayerInput.actions : null;
            if (actions == null || actions.controlSchemes.Count == 0) return null;

            if (!string.IsNullOrEmpty(schemeName)) {
                InputControlScheme? found = actions.FindControlScheme(schemeName);
                if (found.HasValue) return found;
                Debug.LogWarning($"Simulated player \"{DisplayName}\": no control scheme \"{schemeName}\" in {actions.name}", this);
            }
            return firstIfMissing ? actions.controlSchemes[0] : (InputControlScheme?)null;
        }

        //Which virtual devices the scheme needs. No scheme: all of them.
        internal static void NeededDevices(InputControlScheme? scheme, out bool keyboard, out bool mouse, out bool gamepad) {
            if (scheme == null) {
                keyboard = mouse = gamepad = true;
                return;
            }

            keyboard = mouse = gamepad = false;
            foreach (InputControlScheme.DeviceRequirement r in scheme.Value.deviceRequirements) {
                string path = r.controlPath ?? "";
                if (path.Contains("Keyboard")) keyboard = true;
                else if (path.Contains("Mouse") || path.Contains("Pointer")) mouse = true;
                else gamepad = true;
            }
        }

        private void PairVirtualDevices() {
            if (PlayerInput == null || !EnsureUser()) {
                if (PlayerInput != null && PlayerInput.actions != null) PlayerInput.actions.devices = Input.Devices.ToArray();
                return;
            }

            InputControlScheme? scheme = BotScheme();
            if (scheme.HasValue) PlayerInput.SwitchCurrentControlScheme(scheme.Value.name, Input.Devices.ToArray());
            else PairOnly(Input.Devices);
        }

        private void PairRealDevices() {
            var real = new List<InputDevice>();
            Keyboard keyboard = SimInput.RealKeyboard;
            Mouse mouse = SimInput.RealMouse;
            Gamepad gamepad = SimInput.RealGamepad;
            if (keyboard != null) real.Add(keyboard);
            if (mouse != null) real.Add(mouse);
            if (gamepad != null) real.Add(gamepad);

            if (PlayerInput == null || !EnsureUser()) {
                if (PlayerInput != null && PlayerInput.actions != null) PlayerInput.actions.devices = real.ToArray();
                return;
            }

            InputActionAsset actions = PlayerInput.actions;
            if (actions == null || actions.controlSchemes.Count == 0) {
                PairOnly(real);
                return;
            }

            InputControlScheme? scheme = FindScheme(Settings.humanControlScheme, false);
            if (scheme == null) scheme = InputControlScheme.FindControlSchemeForDevices(real, actions.controlSchemes);
            if (scheme == null) {
                Debug.LogWarning($"Simulated player \"{DisplayName}\": none of your devices fit its control schemes", this);
                PairOnly(real);
                return;
            }

            var devices = new List<InputDevice>();
            foreach (InputDevice d in real) {
                if (scheme.Value.SupportsDevice(d)) devices.Add(d);
            }
            PlayerInput.SwitchCurrentControlScheme(scheme.Value.name, devices.ToArray());
        }

        private void PairOnly(List<InputDevice> devices) {
            InputUser user = PlayerInput.user;
            user.UnpairDevices();
            foreach (InputDevice d in devices) InputUser.PerformPairingWithDevice(d, user);
        }

        //A PlayerInput that found no free devices when it started has no user. Restart it now that its devices exist.
        private bool EnsureUser() {
            if (PlayerInput.user.valid) return true;
            if (!PlayerInput.isActiveAndEnabled) return false;

            PlayerInput.enabled = false;
            PlayerInput.enabled = true;
            if (PlayerInput.user.valid) return true;

            Debug.LogWarning($"Simulated player \"{DisplayName}\": its PlayerInput has no input user, so devices are set on its actions directly. " +
                             "Give the PlayerInput a Default Scheme to fix this.", this);
            return false;
        }


        // --------ACTIONS-------

        public InputAction FindAction(string actionName) {
            if (string.IsNullOrEmpty(actionName) || PlayerInput == null || PlayerInput.actions == null) return null;
            return PlayerInput.actions.FindAction(actionName);
        }

        //The action's first button (or trigger) on this player's virtual devices
        public InputControl FindButton(string actionName) {
            InputAction action = FindAction(actionName);
            if (action == null || Input == null) return null;

            InputControl any = null;
            foreach (InputControl c in action.controls) {
                if (!Input.Owns(c) || !(c is InputControl<float>)) continue;
                if (CompositePart(action, c) == null) return c;
                if (any == null) any = c;
            }
            return any;
        }

        //Presses an action's button. seconds < 0: until released. Returns false if it has no binding on this player's devices.
        public bool PressAction(string actionName, float seconds) {
            InputControl c = FindButton(actionName);
            if (c == null) return false;
            Input.Press(c, seconds);
            return true;
        }

        //Drives a Vector2 action: a stick or mouse delta if it has one, else its direction keys (WASD)
        //A press sent before the game's actions were listening to this bot's devices is missed, and a key that
        //stays held is never sent again, so the character wouldn't move until something changed. True when the
        //move keys have been held for a few frames but the Move action still reads nothing.
        private bool MoveNotHeard() {
            InputAction move = FindAction(MoveActionName);
            if (move == null || !move.enabled || !HoldingAny(move) || move.ReadValue<Vector2>().sqrMagnitude > 0.0001f) {
                m_moveNotHeardFrames = 0;
                return false;
            }
            if (++m_moveNotHeardFrames < 5) return false;
            m_moveNotHeardFrames = 0;
            return true;
        }

        private bool HoldingAny(InputAction action) {
            foreach (InputControl c in action.controls) {
                if (!Input.Owns(c) || !Input.IsHeld(c)) continue;
                if (c is InputControl<Vector2> && Input.VectorOf(c).sqrMagnitude < 0.0001f) continue;
                return true;
            }
            return false;
        }

        private void ApplyVector(string actionName, Vector2 value, bool isLook) {
            InputAction action = FindAction(actionName);
            if (action == null) return;

            foreach (InputControl c in action.controls) {
                if (!Input.Owns(c) || !(c is InputControl<Vector2>)) continue;
                bool delta = IsDelta(c);
                Input.SetVector(c, delta ? value : Vector2.ClampMagnitude(value, 1f), delta);
                return;
            }

            float threshold = isLook ? 0.1f : Settings.keyThreshold;
            foreach (InputControl c in action.controls) {
                if (!Input.Owns(c)) continue;
                bool on;
                switch (CompositePart(action, c)) {
                    case "up": on = value.y > threshold; break;
                    case "down": on = value.y < -threshold; break;
                    case "left": on = value.x < -threshold; break;
                    case "right": on = value.x > threshold; break;
                    case "positive": on = value.x > threshold; break;     //1D axis composite
                    case "negative": on = value.x < -threshold; break;
                    case null:
                        //A plain axis (e.g. a trigger), not part of a composite: hold the value itself
                        if (!(c is InputControl<float>) || isLook) continue;
                        if (Mathf.Abs(value.x) > 0.001f) Input.Press(c, -1f, value.x);
                        else Input.Release(c);
                        continue;
                    default: continue;
                }
                if (on) Input.Press(c);
                else Input.Release(c);
            }
        }

        private static bool IsDelta(InputControl c) => c.name == "delta" || (c.parent != null && c.parent.name == "delta");

        private static string CompositePart(InputAction action, InputControl control) {
            int index = action.GetBindingIndexForControl(control);
            if (index < 0) return null;
            InputBinding b = action.bindings[index];
            return b.isPartOfComposite && b.name != null ? b.name.ToLowerInvariant() : null;
        }

        private void WarnAboutMissingActions() {
            if (m_warnedActions || PlayerInput == null || PlayerInput.actions == null) return;
            m_warnedActions = true;
            var missing = new List<string>();
            if (FindAction(MoveActionName) == null) missing.Add(string.IsNullOrEmpty(Settings.moveAction) ? "a move action" : $"\"{Settings.moveAction}\"");
            if (FindAction(LookActionName) == null) missing.Add(string.IsNullOrEmpty(Settings.lookAction) ? "a look action" : $"\"{Settings.lookAction}\"");
            if (missing.Count > 0) {
                Debug.LogWarning($"Simulated player \"{DisplayName}\": can't find {string.Join(" or ", missing)} in {PlayerInput.actions.name}, " +
                                 "so it can't walk paths or turn its view. Pick them under Bot Settings in the Simulator window.", this);
            }
        }


        // --------CALLED BY TREE NODES-------

        //Aim the view at a point (yaw and pitch). Call every frame while aiming.
        public void AimAt(Vector3 point) {
            m_aimPoint = point;
            m_aimTime = Time.time;
        }

        //Turn the view to an absolute yaw (degrees, 0 = world forward) and pitch (degrees up). Call every frame.
        public void TurnTo(float yaw, float pitch) {
            m_turnYaw = yaw;
            m_turnPitch = pitch;
            m_turnTime = Time.time;
        }

        //Raw move input this frame, relative to the view (x = right, y = forward). Overrides walking to a destination.
        public void MoveRaw(Vector2 input) {
            m_rawMove = input;
            m_rawMoveTime = Time.time;
        }

        public float ViewYaw => View.eulerAngles.y;
        public float ViewPitch {
            get {
                Vector3 f = View.forward;
                return Mathf.Atan2(f.y, new Vector2(f.x, f.z).magnitude) * Mathf.Rad2Deg;
            }
        }

        public bool IsViewAt(float yaw, float pitch) =>
            Mathf.Abs(Mathf.DeltaAngle(ViewYaw, yaw)) <= Settings.aimTolerance && Mathf.Abs(pitch - ViewPitch) <= Settings.aimTolerance;

        public bool IsAimedAt(Vector3 point) {
            AnglesTo(point, out float yaw, out float pitch);
            return IsViewAt(yaw, pitch);
        }

        private void AnglesTo(Vector3 point, out float yaw, out float pitch) {
            Vector3 d = point - View.position;
            yaw = Mathf.Atan2(d.x, d.z) * Mathf.Rad2Deg;
            pitch = Mathf.Atan2(d.y, new Vector2(d.x, d.z).magnitude) * Mathf.Rad2Deg;
        }



        // --------AIMOTOR (the AIAgent moves and turns through this)-------

        public override void Drive(AIAgent agent) {
            m_driveTime = Time.time;
            if (!agent.HasDestination || agent.HasArrived) {
                m_moveWorld = Vector3.zero;
                m_cornerCount = 0;
                return;
            }

            Vector3 position = transform.position;
            Vector3 destination = agent.Destination;
            if (Time.time >= m_nextRepath || (destination - m_pathDestination).sqrMagnitude > 0.25f) Repath(position, destination);

            Vector3 next = destination;
            if (m_cornerCount >= 2) {
                while (m_corner < m_cornerCount - 1 && Flat(m_corners[m_corner] - position).magnitude <= Settings.cornerRadius) m_corner++;
                next = m_corners[m_corner];
            }

            Vector3 dir = Flat(next - position);
            m_moveWorld = dir.sqrMagnitude > 0.0001f ? dir.normalized : Vector3.zero;
        }

        //A NavMesh route when there's a NavMesh, else a straight line (no route)
        private void Repath(Vector3 from, Vector3 to) {
            m_nextRepath = Time.time + Settings.repathInterval;
            m_pathDestination = to;
            m_cornerCount = 0;
            m_corner = 0;

            if (!NavMesh.SamplePosition(from, out NavMeshHit a, 2f, NavMesh.AllAreas)) return;
            if (!NavMesh.SamplePosition(to, out NavMeshHit b, 2f, NavMesh.AllAreas)) return;
            if (m_navPath == null) m_navPath = new NavMeshPath();
            if (!NavMesh.CalculatePath(a.position, b.position, NavMesh.AllAreas, m_navPath) || m_navPath.status == NavMeshPathStatus.PathInvalid) return;

            m_cornerCount = m_navPath.GetCornersNonAlloc(m_corners);
            m_corner = Mathf.Min(1, m_cornerCount - 1);
        }

        public override void Face(AIAgent agent, Vector3 point) {
            //Facing the target: look at its body, not its feet
            if (agent.Target != null && (point - agent.Target.position).sqrMagnitude < 0.01f) {
                AimAt(agent.TargetAimPoint);
                return;
            }
            m_facePoint = point;
            m_faceTime = Time.time;
        }

        public override void Stop(AIAgent agent) {
            m_moveWorld = Vector3.zero;
            m_cornerCount = 0;
        }

        public override float CurrentSpeed => m_speed;

        public override int GetPathCorners(Vector3[] corners) {
            if (Mode != SimControl.Bot || m_cornerCount < 2 || corners == null || corners.Length < 2) return 0;
            int n = 0;
            corners[n++] = transform.position;
            for (int i = m_corner; i < m_cornerCount && n < corners.Length; i++) corners[n++] = m_corners[i];
            return n;
        }

        private static Vector3 Flat(Vector3 v) => new Vector3(v.x, 0f, v.z);
        private static bool Fresh(float time) => time >= 0f && Time.time - time <= GoalLifetime;


        // --------MOVE AND LOOK INPUT-------

        private Vector2 ComputeMove() {
            if (Fresh(m_rawMoveTime)) return Vector2.ClampMagnitude(m_rawMove, 1f);
            if (!Fresh(m_driveTime) || m_moveWorld.sqrMagnitude < 0.0001f) return Vector2.zero;

            //World direction → stick direction relative to where the view faces
            Vector3 local = Quaternion.Euler(0f, -ViewYaw, 0f) * m_moveWorld;
            return new Vector2(local.x, local.z).normalized;
        }

        //Priority: Aim At > Turn View > Face > looking where it walks
        private bool TryGetLookGoal(out float yaw, out float pitch) {
            HasLookGoal = true;
            if (Fresh(m_aimTime)) {
                LookGoalPoint = m_aimPoint;
                AnglesTo(m_aimPoint, out yaw, out pitch);
                return true;
            }
            if (Fresh(m_turnTime)) {
                yaw = m_turnYaw;
                pitch = m_turnPitch;
                LookGoalPoint = View.position + Quaternion.Euler(-pitch, yaw, 0f) * Vector3.forward * 3f;
                return true;
            }
            if (Fresh(m_faceTime)) {
                LookGoalPoint = m_facePoint;
                AnglesTo(m_facePoint, out yaw, out _);
                pitch = 0f;
                return true;
            }
            if (Settings.lookWhereMoving && Fresh(m_driveTime) && m_moveWorld.sqrMagnitude > 0.0001f) {
                yaw = Mathf.Atan2(m_moveWorld.x, m_moveWorld.z) * Mathf.Rad2Deg;
                pitch = 0f;
                LookGoalPoint = View.position + m_moveWorld * 3f;
                return true;
            }

            HasLookGoal = false;
            yaw = pitch = 0f;
            return false;
        }

        private Vector2 ComputeLook() {
            if (!TryGetLookGoal(out float goalYaw, out float goalPitch)) {
                OnTarget = false;
                return Vector2.zero;
            }

            float errYaw = Mathf.DeltaAngle(ViewYaw, goalYaw);
            float errPitch = goalPitch - ViewPitch;
            OnTarget = Mathf.Abs(errYaw) <= Settings.aimTolerance && Mathf.Abs(errPitch) <= Settings.aimTolerance;

            EnsureLookKind();
            Vector2 units = new Vector2(errYaw * Settings.lookResponsiveness / m_gainYaw, errPitch * Settings.lookResponsiveness / m_gainPitch);
            float limit = m_lookIsDelta ? 400f : 1f;
            return Vector2.ClampMagnitude(units, limit);
        }

        //First guess at the look gain, by input type. Guessing high is safer (turns too little, never overshoots wildly).
        private void EnsureLookKind() {
            if (m_lookKindKnown) return;
            m_lookKindKnown = true;

            InputAction look = FindAction(LookActionName);
            m_lookIsDelta = false;
            if (look != null) {
                foreach (InputControl c in look.controls) {
                    if (Input.Owns(c) && c is InputControl<Vector2>) {
                        m_lookIsDelta = IsDelta(c);
                        break;
                    }
                }
            }
            //Degrees per unit: mouse delta per frame, or stick deflection per frame
            m_gainYaw = m_lookIsDelta ? 1f : 6f;
            m_gainPitch = m_lookIsDelta ? 1f : 6f;
        }

        //Compares how far the view turned with how much look input was sent, so the bot adapts to the
        //game's sensitivity (and inverted axes) without being told
        private void LearnLookGain() {
            EnsureLookKind();
            float yaw = ViewYaw, pitch = ViewPitch;

            if (m_haveLastView) {
                float minSent = m_lookIsDelta ? 0.5f : 0.03f;
                Learn(Mathf.DeltaAngle(m_lastYaw, yaw), LookSent.x, minSent, ref m_obsYaw, ref m_sentYaw, ref m_gainYaw, ref m_flipVotesYaw);
                Learn(pitch - m_lastPitch, LookSent.y, minSent, ref m_obsPitch, ref m_sentPitch, ref m_gainPitch, ref m_flipVotesPitch);
            }

            m_lastYaw = yaw;
            m_lastPitch = pitch;
            m_haveLastView = true;
        }

        private static void Learn(float observed, float sent, float minSent, ref float obsAvg, ref float sentAvg, ref float gain, ref int flipVotes) {
            //Averages line up the input with its effect even if the game applies it a frame later
            obsAvg = Mathf.Lerp(obsAvg, observed, 0.25f);
            sentAvg = Mathf.Lerp(sentAvg, sent, 0.25f);
            if (Mathf.Abs(sentAvg) < minSent || Mathf.Abs(obsAvg) < 0.01f) return;

            float measured = obsAvg / sentAvg;
            if (Mathf.Sign(measured) != Mathf.Sign(gain)) {
                //Only believe an inverted axis once it's been seen for a while
                if (++flipVotes < 12) return;
                gain = -gain;
            }
            flipVotes = 0;

            float magnitude = Mathf.Clamp(Mathf.Lerp(Mathf.Abs(gain), Mathf.Abs(measured), 0.2f), 0.001f, 100f);
            gain = Mathf.Sign(gain) * magnitude;
        }


        // --------WATCHING-------

        internal void SetWatched(bool watched) {
            foreach (GameObject go in m_watchOnly) {
                if (go != null && go.activeSelf != watched) go.SetActive(watched);
            }
        }
    }
}
