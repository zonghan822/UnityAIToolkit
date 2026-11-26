using System;
using AIToolkit;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;

namespace AIToolkit.Simulation {

    //On a string field that names an input action: the Behavior Editor shows a dropdown of the game's actions
    public class InputActionNameAttribute : PropertyAttribute {
        //Only list actions of this kind (null: all)
        public readonly InputActionType? onlyType;
        public readonly bool valuesOnly;

        public InputActionNameAttribute() { }

        //buttons: Button actions only. values: Value / Pass Through actions (sticks, axes) only.
        public InputActionNameAttribute(bool buttons, bool values) {
            if (buttons && !values) onlyType = InputActionType.Button;
            valuesOnly = values && !buttons;
        }
    }

    //Base for nodes that play a Simulated Player. They fail on agents without one.
    [Serializable]
    public abstract class SimActionNode : ActionNode {
        [NonSerialized] private SimulatedPlayer m_player;
        [NonSerialized] private bool m_looked;

        protected SimulatedPlayer Player {
            get {
                if (!m_looked) {
                    m_player = Agent.GetComponent<SimulatedPlayer>();
                    m_looked = true;
                }
                return m_player != null && m_player.IsStarted ? m_player : null;
            }
        }
    }


    // --------KEY PRESSES-------

    //Presses one control on the player's virtual devices
    [Serializable]
    public abstract class PressInputNode : SimActionNode {
        [Tooltip("Seconds to hold it. 0: a quick tap. Below 0: hold until this node is interrupted.")]
        public float holdSeconds = 0f;

        [NonSerialized] private InputControl m_control;
        [NonSerialized] private bool m_warned;

        protected abstract string What { get; }
        protected abstract InputControl Resolve(SimulatedPlayer player);

        public override string Summary =>
            holdSeconds < 0f ? $"Hold {What}" : holdSeconds == 0f ? $"Tap {What}" : $"Hold {What} {holdSeconds:0.##}s";

        protected override void OnStart() {
            m_control = Player != null ? Resolve(Player) : null;
            if (m_control != null) Player.Input.Press(m_control, holdSeconds < 0f ? -1f : holdSeconds);
        }

        protected override NodeState OnUpdate() {
            if (Player == null || m_control == null) {
                if (!m_warned) {
                    m_warned = true;
                    string why = Player == null ? "has no Simulated Player" : $"has no virtual device for {What} (check its Control Scheme)";
                    Debug.LogWarning($"[Simulator] \"{DisplayName}\" can't press: {Agent.name} {why}", Agent);
                }
                return NodeState.Failure;
            }
            if (holdSeconds < 0f) return NodeState.Running;
            return Player.Input.IsHeld(m_control) ? NodeState.Running : NodeState.Success;
        }

        //Finished or interrupted: let go
        protected override void OnStop() {
            if (m_control != null && Player != null && Player.Input.IsHeld(m_control)) Player.Input.Release(m_control);
        }
    }

    [Serializable]
    [BTNodeInfo("Input/Press Key", "Presses a key on the player's virtual keyboard: a tap, held for some seconds, or held until interrupted. Succeeds once released. Needs a scheme with a keyboard.")]
    public class PressKey : PressInputNode {
        public Key key = Key.Space;
        protected override string What => key.ToString();
        protected override InputControl Resolve(SimulatedPlayer player) => player.Input.Keyboard != null && key != Key.None ? player.Input.Keyboard[key] : null;
    }

    [Serializable]
    [BTNodeInfo("Input/Press Mouse Button", "Clicks or holds a button on the player's virtual mouse. Needs a scheme with a mouse.")]
    public class PressMouseButton : PressInputNode {
        public MouseButton button = MouseButton.Left;
        protected override string What => $"Mouse {button}";

        protected override InputControl Resolve(SimulatedPlayer player) {
            Mouse m = player.Input.Mouse;
            if (m == null) return null;
            switch (button) {
                case MouseButton.Right: return m.rightButton;
                case MouseButton.Middle: return m.middleButton;
                case MouseButton.Forward: return m.forwardButton;
                case MouseButton.Back: return m.backButton;
                default: return m.leftButton;
            }
        }
    }

    [Serializable]
    [BTNodeInfo("Input/Press Gamepad Button", "Presses a button on the player's virtual gamepad. Needs a scheme with a gamepad.")]
    public class PressGamepadButton : PressInputNode {
        public GamepadButton button = GamepadButton.South;
        protected override string What => $"Pad {button}";
        protected override InputControl Resolve(SimulatedPlayer player) => player.Input.Gamepad != null ? player.Input.Gamepad[button] : null;
    }

    [Serializable]
    [BTNodeInfo("Input/Press Action", "Presses whatever the named input action (e.g. Jump) is bound to in the player's control scheme. Keeps working if the key is rebound or the scheme changes.")]
    public class PressAction : PressInputNode {
        [InputActionName]
        public string action = "Jump";
        protected override string What => string.IsNullOrEmpty(action) ? "(no action)" : action;
        protected override InputControl Resolve(SimulatedPlayer player) => player.FindButton(action);
    }


    [Serializable]
    [BTNodeInfo("Input/Set Action Value", "Holds a value on a stick- or axis-type input action (e.g. Lean, Throttle, Aim) for a while: whatever it's bound to in the " +
                                          "player's control scheme (a stick, a trigger, or keys). x is the axis for 1D actions. On the Move action it acts like Move Input.")]
    public class SetActionValue : SimActionNode {
        [InputActionName(false, true)]
        public string action = "";
        [Tooltip("x, y for a Vector2 action (-1 to 1 for a stick); x alone for a 1D axis or trigger")]
        public Vector2 value = new Vector2(0f, 1f);
        [Tooltip("Seconds. 0: until interrupted.")]
        public float duration = 1f;

        [NonSerialized] private bool m_warned;

        public override string Summary {
            get {
                string what = string.IsNullOrEmpty(action) ? "(no action)" : action;
                string time = duration > 0f ? $"{duration:0.##}s" : "until interrupted";
                return $"{what} ({value.x:0.##}, {value.y:0.##}) {time}";
            }
        }

        protected override NodeState OnUpdate() {
            if (Player == null || Player.FindAction(action) == null) {
                if (!m_warned) {
                    m_warned = true;
                    Debug.LogWarning($"[Simulator] \"{DisplayName}\" can't set {action}: " +
                                     (Player == null ? $"{Agent.name} has no Simulated Player" : $"{Agent.name}'s input has no action named \"{action}\""), Agent);
                }
                return NodeState.Failure;
            }
            Player.SetActionValue(action, value);
            return duration > 0f && Time.time - startTime >= duration ? NodeState.Success : NodeState.Running;
        }

        protected override void OnStop() {
            if (Player != null) Player.ClearActionValue(action);
        }
    }


    // --------MOVE AND LOOK-------

    [Serializable]
    [BTNodeInfo("Input/Move Input", "Pushes the move input in a direction for a while, relative to where the player looks (x = right, y = forward). For scripted movement without a NavMesh.")]
    public class MoveInput : SimActionNode {
        public Vector2 input = new Vector2(0f, 1f);
        [Tooltip("Seconds. 0: until interrupted.")]
        public float duration = 1f;

        public override string Summary => $"({input.x:0.##}, {input.y:0.##}) {(duration > 0f ? $"{duration:0.##}s" : "until interrupted")}";

        protected override NodeState OnUpdate() {
            if (Player == null) return NodeState.Failure;
            Player.MoveRaw(input);
            return duration > 0f && Time.time - startTime >= duration ? NodeState.Success : NodeState.Running;
        }
    }

    [Serializable]
    [BTNodeInfo("Input/Turn View", "Turns the player's view with look input, then succeeds. Yaw: degrees to the right of where it faces when the node starts. Pitch: degrees up (negative looks down).")]
    public class TurnView : SimActionNode {
        public float yaw = 90f;
        public float pitch = 0f;
        [Tooltip("Gives up and succeeds after this many seconds")]
        public float timeout = 3f;

        [NonSerialized] private float m_goalYaw;

        public override string Summary => $"{yaw:+0;-0;0}° yaw, {pitch:0}° pitch";

        protected override void OnStart() {
            if (Player != null) m_goalYaw = Player.ViewYaw + yaw;
        }

        protected override NodeState OnUpdate() {
            if (Player == null) return NodeState.Failure;
            Player.TurnTo(m_goalYaw, pitch);
            if (Player.IsViewAt(m_goalYaw, pitch) || Time.time - startTime >= timeout) return NodeState.Success;
            return NodeState.Running;
        }
    }

    [Serializable]
    [BTNodeInfo("Input/Aim At Target", "Turns the player's view onto the target's body with look input. Succeeds once on target, or keeps aiming until interrupted. Fails with no target.")]
    public class AimAtTarget : SimActionNode {
        [Tooltip("Keep aiming after reaching the target, e.g. next to a Cooldown so it stays on target between shots")]
        public bool keepAiming = false;
        [Tooltip("Without Keep Aiming: succeed anyway after this many seconds, so e.g. a shot after it isn't held up forever. 0: no limit.")]
        public float timeout = 0f;

        public override string Summary => keepAiming ? "keep aiming" : timeout > 0f ? $"until on target (max {timeout:0.##}s)" : "until on target";

        protected override NodeState OnUpdate() {
            if (Player == null || Agent.Target == null) return NodeState.Failure;
            Vector3 point = Agent.TargetAimPoint;
            Player.AimAt(point);
            if (!keepAiming && (Player.IsAimedAt(point) || (timeout > 0f && Time.time - startTime >= timeout))) return NodeState.Success;
            return NodeState.Running;
        }
    }


    // --------SIMULATION-------

    [Serializable]
    [BTNodeInfo("Simulation/Move To Point", "Walks (or runs) to the Sim Point with this name, following the NavMesh if there is one. Fails if there is no such point.")]
    public class MoveToPoint : ActionNode {
        public string point = "";
        public bool run = false;

        public override string Summary => string.IsNullOrEmpty(point) ? "(no point set)" : $"→ {point}{(run ? " (run)" : "")}";

        protected override NodeState OnUpdate() {
            SimPoint target = SimPoint.Find(point);
            if (target == null) return NodeState.Failure;

            Agent.MoveTo(target.transform.position, run);
            return Agent.HasArrived ? NodeState.Success : NodeState.Running;
        }

        protected override void OnStop() {
            Agent.StopMoving();
        }
    }

    [Serializable]
    [BTNodeInfo("Simulation/Is Watched", "Succeeds while this player is the one the Simulator is watching (camera and HUD follow it).")]
    public class IsWatched : ConditionNode {
        protected override bool Evaluate() => Simulator.Watched != null && Simulator.Watched.gameObject == Agent.gameObject;
    }
}
