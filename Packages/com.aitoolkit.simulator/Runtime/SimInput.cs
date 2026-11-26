using System;
using System.Collections.Generic;
using System.Text;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using Object = UnityEngine.Object;

namespace AIToolkit.Simulation {

    //A virtual keyboard, mouse and/or gamepad belonging to one simulated player.
    //Whatever is held here is sent to the Input System, so the game reads it exactly like a person
    //pressing keys on their own keyboard: the same actions fire, and anything that records input records it too.
    public sealed class SimInput : IDisposable {
        // --------STATIC: all simulated devices---------

        private static readonly List<SimInput> s_all = new List<SimInput>();
        private static readonly HashSet<InputDevice> s_simDevices = new HashSet<InputDevice>();
        private static readonly List<InputControl> s_scratch = new List<InputControl>();
        private static InputSettings s_originalSettings;
        private static InputSettings s_overrideSettings;
        private static int s_deviceCount;

        //Keep simulated keyboard and mouse input reaching the game while another Editor window
        //(Scene view, Simulator window) has focus. Applied while any simulated devices exist.
        public static bool InputWhenUnfocused = true;

        //Statics survive entering Play Mode when domain reload is off, so start each session clean
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics() {
            s_all.Clear();
            s_simDevices.Clear();
            s_originalSettings = null;
            s_overrideSettings = null;
            InputWhenUnfocused = true;
        }

        public static bool IsSimulated(InputDevice device) => device != null && s_simDevices.Contains(device);

        //Your own devices, never a simulated one
        public static Keyboard RealKeyboard => FindReal<Keyboard>();
        public static Mouse RealMouse => FindReal<Mouse>();
        public static Gamepad RealGamepad => FindReal<Gamepad>();

        public static T FindReal<T>() where T : InputDevice {
            foreach (InputDevice d in InputSystem.devices) {
                if (d is T t && d.enabled && !s_simDevices.Contains(d)) return t;
            }
            return null;
        }

        //A simulated device becomes Keyboard.current / Mouse.current when it's used, which would make
        //game code that reads Keyboard.current read a bot's keys. Hand "current" back to the real ones.
        private static void KeepRealDevicesCurrent() {
            if (IsSimulated(Keyboard.current)) RealKeyboard?.MakeCurrent();
            if (IsSimulated(Mouse.current)) RealMouse?.MakeCurrent();
            if (IsSimulated(Gamepad.current)) RealGamepad?.MakeCurrent();
        }

        private static void ApplySettingsOverride() {
            if (!InputWhenUnfocused || s_overrideSettings != null || InputSystem.settings == null) return;

            //A copy, so the project's Input System settings asset is never changed
            s_originalSettings = InputSystem.settings;
            s_overrideSettings = Object.Instantiate(s_originalSettings);
            s_overrideSettings.name = "Simulator Input Settings";
            s_overrideSettings.hideFlags = HideFlags.HideAndDontSave;
            s_overrideSettings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
            s_overrideSettings.editorInputBehaviorInPlayMode = InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
            InputSystem.settings = s_overrideSettings;
        }

        private static void RestoreSettings() {
            if (s_overrideSettings == null) return;
            if (InputSystem.settings == s_overrideSettings && s_originalSettings != null) InputSystem.settings = s_originalSettings;
            if (Application.isPlaying) Object.Destroy(s_overrideSettings);
            else Object.DestroyImmediate(s_overrideSettings);
            s_overrideSettings = null;
            s_originalSettings = null;
        }


        // --------VARIABLES AND DECLARATIONS---------

        private struct Held {
            public Vector2 value;
            public float releaseTime;   //+inf: until released
            public int releaseFrame;    //held for at least this many frames, so the game can see a tap
            public bool thisFrameOnly;  //e.g. mouse movement
            public bool persistent;     //kept by ReleaseAll, e.g. the mouse position
        }

        public readonly string Owner;
        public readonly List<InputDevice> Devices = new List<InputDevice>();
        public Keyboard Keyboard { get; }
        public Mouse Mouse { get; }
        public Gamepad Gamepad { get; }

        //What was sent last, in words, e.g. "W, Left Button, Delta (12, -3)"
        public string LastSent { get; private set; } = "";

        private readonly Dictionary<InputControl, Held> m_held = new Dictionary<InputControl, Held>();
        private readonly List<InputControl> m_toZero = new List<InputControl>();
        private readonly HashSet<InputDevice> m_dirty = new HashSet<InputDevice>();
        private readonly StringBuilder m_text = new StringBuilder();
        private bool m_disposed;


        // --------METHODS-------

        public SimInput(string owner, bool keyboard, bool mouse, bool gamepad) {
            Owner = owner;
            if (s_all.Count == 0) {
                InputSystem.onAfterUpdate += KeepRealDevicesCurrent;
                ApplySettingsOverride();
            }
            s_all.Add(this);

            string tag = "Sim" + (++s_deviceCount);
            if (keyboard) Keyboard = Add<Keyboard>(tag + "Keyboard");
            if (mouse) Mouse = Add<Mouse>(tag + "Mouse");
            if (gamepad) Gamepad = Add<Gamepad>(tag + "Gamepad");
            KeepRealDevicesCurrent();

            //The cursor sits in the middle of the screen, like a locked mouse in a shooter
            if (Mouse != null) {
                Set(Mouse.position, new Vector2(Screen.width * 0.5f, Screen.height * 0.5f), float.PositiveInfinity, false);
                Held h = m_held[Mouse.position];
                h.persistent = true;
                m_held[Mouse.position] = h;
            }
        }

        private T Add<T>(string deviceName) where T : InputDevice {
            T device = InputSystem.AddDevice<T>(deviceName);
            s_simDevices.Add(device);
            Devices.Add(device);
            return device;
        }

        public void Dispose() {
            if (m_disposed) return;
            m_disposed = true;

            foreach (InputDevice d in Devices) {
                s_simDevices.Remove(d);
                if (d.added) InputSystem.RemoveDevice(d);
            }
            Devices.Clear();
            m_held.Clear();

            s_all.Remove(this);
            if (s_all.Count == 0) {
                InputSystem.onAfterUpdate -= KeepRealDevicesCurrent;
                RestoreSettings();
            }
        }

        public bool Owns(InputControl control) => control != null && !m_disposed && Devices.Contains(control.device);

        //Holds a button or axis. seconds < 0: until Release. Otherwise for that long, and at least two frames.
        public void Press(InputControl control, float seconds = -1f, float value = 1f) {
            Set(control, new Vector2(value, 0f), seconds < 0f ? float.PositiveInfinity : seconds, false);
        }

        //Sets a stick (held until changed) or, with thisFrameOnly, a movement such as the mouse's delta
        public void SetVector(InputControl control, Vector2 value, bool thisFrameOnly = false) {
            Set(control, value, float.PositiveInfinity, thisFrameOnly);
        }

        private void Set(InputControl control, Vector2 value, float seconds, bool thisFrameOnly) {
            if (!Owns(control)) return;

            bool had = m_held.TryGetValue(control, out Held old);
            float release = float.IsPositiveInfinity(seconds) ? float.PositiveInfinity : Time.time + seconds;
            //A repeated press of something already held keeps its frame count, so it isn't held forever
            int releaseFrame = had && !old.thisFrameOnly ? old.releaseFrame : Time.frameCount + 2;

            m_held[control] = new Held { value = value, releaseTime = release, releaseFrame = releaseFrame, thisFrameOnly = thisFrameOnly, persistent = had && old.persistent };
            if (!had || old.value != value || thisFrameOnly) m_dirty.Add(control.device);
        }

        public void Release(InputControl control) {
            if (control == null || !m_held.TryGetValue(control, out Held h) || h.persistent) return;
            m_held.Remove(control);
            m_toZero.Add(control);
            m_dirty.Add(control.device);
        }

        public void ReleaseAll() {
            s_scratch.Clear();
            foreach (KeyValuePair<InputControl, Held> kv in m_held) {
                if (!kv.Value.persistent) s_scratch.Add(kv.Key);
            }
            foreach (InputControl c in s_scratch) Release(c);
        }

        public bool IsHeld(InputControl control) => control != null && m_held.TryGetValue(control, out Held h) && !h.persistent;

        public float ValueOf(InputControl control) => control != null && m_held.TryGetValue(control, out Held h) ? h.value.x : 0f;

        public Vector2 VectorOf(InputControl control) => control != null && m_held.TryGetValue(control, out Held h) ? h.value : Vector2.zero;

        //Everything held right now (not counting the mouse position)
        public IEnumerable<InputControl> HeldControls {
            get {
                foreach (KeyValuePair<InputControl, Held> kv in m_held) {
                    if (!kv.Value.persistent) yield return kv.Key;
                }
            }
        }

        //Sends this frame's changes to the Input System. The game sees them on its next input update.
        public void Flush() {
            if (m_disposed) return;

            //Timed presses that are over
            s_scratch.Clear();
            foreach (KeyValuePair<InputControl, Held> kv in m_held) {
                Held h = kv.Value;
                if (!h.persistent && !h.thisFrameOnly && Time.time >= h.releaseTime && Time.frameCount >= h.releaseFrame) s_scratch.Add(kv.Key);
            }
            foreach (InputControl c in s_scratch) Release(c);

            DescribeHeld();

            foreach (InputDevice device in Devices) {
                if (!m_dirty.Contains(device) || !device.added) continue;

                //Starts from the device's current state, so anything not mentioned stays as it is
                using (StateEvent.From(device, out InputEventPtr eventPtr)) {
                    foreach (InputControl c in m_toZero) {
                        if (c.device == device) Write(c, Vector2.zero, eventPtr);
                    }
                    foreach (KeyValuePair<InputControl, Held> kv in m_held) {
                        if (kv.Key.device == device) Write(kv.Key, kv.Value.value, eventPtr);
                    }
                    InputSystem.QueueEvent(eventPtr);
                }
            }
            m_toZero.Clear();
            m_dirty.Clear();

            //One-frame values (mouse movement) go back to zero next time
            s_scratch.Clear();
            foreach (KeyValuePair<InputControl, Held> kv in m_held) {
                if (kv.Value.thisFrameOnly) s_scratch.Add(kv.Key);
            }
            foreach (InputControl c in s_scratch) Release(c);
        }

        private static void Write(InputControl control, Vector2 value, InputEventPtr eventPtr) {
            if (control is InputControl<Vector2>) control.WriteValueIntoEvent(value, eventPtr);
            else if (control is InputControl<float>) control.WriteValueIntoEvent(value.x, eventPtr);
        }

        private void DescribeHeld() {
            m_text.Clear();
            foreach (KeyValuePair<InputControl, Held> kv in m_held) {
                if (kv.Value.persistent) continue;
                if (kv.Key is InputControl<Vector2> && kv.Value.value.sqrMagnitude < 0.0001f) continue;

                if (m_text.Length > 0) m_text.Append(", ");
                m_text.Append(NameOf(kv.Key));
                if (kv.Key is InputControl<Vector2>) m_text.Append($" ({kv.Value.value.x:0.##}, {kv.Value.value.y:0.##})");
                else if (Mathf.Abs(kv.Value.value.x - 1f) > 0.001f) m_text.Append($" {kv.Value.value.x:0.##}");
            }
            LastSent = m_text.ToString();
        }

        //"Space", "Mouse Left Button", "Gamepad Left Stick"
        public static string NameOf(InputControl control) {
            string n = string.IsNullOrEmpty(control.displayName) ? control.name : control.displayName;
            if (control.device is Keyboard) return n;
            if (control.device is Mouse) return "Mouse " + n;
            return "Pad " + n;
        }
    }
}
