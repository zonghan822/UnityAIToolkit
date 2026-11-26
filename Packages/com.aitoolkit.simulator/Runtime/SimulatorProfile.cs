using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;

namespace AIToolkit.Simulation {

    //A scene's Simulation asset ("<Scene> Simulation.asset", next to the scene): the players to simulate and
    //the Simulator's settings. Edited in Tools > Simulator > Simulator Window, also while playing. Nothing about the
    //simulation is stored in the scene itself; the Simulator object is created when a simulation starts.
    public class SimulatorProfile : ScriptableObject {
        //The scene it's for. The GUID is what the Editor goes by; the path is kept up to date for builds.
        [HideInInspector] public string sceneGuid = "";
        [HideInInspector] public string scenePath = "";

        [HideInInspector] public List<SimPlayerSetup> players = new List<SimPlayerSetup>();

        [Tooltip("Simulate in a built game too. In the Editor, Simulation Mode in the Simulator window decides.")]
        public bool simulateInBuilds = false;
        [Tooltip("Keep bots' keyboard and mouse input reaching the game while the Scene view or another Editor window has focus. " +
                 "Your own keyboard then also reaches the game while you type in other windows. Used when a simulation starts.")]
        public bool inputWhenUnfocused = true;

        [Header("Hotkeys (your keyboard)")]
        public Key freeCameraKey = Key.F1;
        public Key watchNextKey = Key.F2;
        [Tooltip("Take control of the watched player, or give it back to its behavior tree")]
        public Key takeControlKey = Key.F3;
        public Key hudKey = Key.F4;
        [Tooltip("Debug drawing (paths, vision, labels...) in the Game view on / off")]
        public Key debugDrawKey = Key.F5;

        [Header("HUD")]
        [Tooltip("Show the HUD when a simulation starts")]
        public bool showHud = true;

        [Header("Free Camera")]
        [Tooltip("Metres per second; the mouse wheel changes it while flying")]
        public float freeCameraSpeed = 10f;

        public bool IsFor(Scene scene) =>
            scene.IsValid() && !string.IsNullOrEmpty(scenePath) && string.Equals(scene.path, scenePath, StringComparison.OrdinalIgnoreCase);

        //The setup with this display name (or tree name)
        public SimPlayerSetup FindSetup(string setupName) {
            if (string.IsNullOrEmpty(setupName)) return null;
            foreach (SimPlayerSetup s in players) {
                if (string.Equals(s.Name, setupName, StringComparison.OrdinalIgnoreCase)) return s;
            }
            foreach (SimPlayerSetup s in players) {
                if (s.behaviorTree != null && string.Equals(s.behaviorTree.name, setupName, StringComparison.OrdinalIgnoreCase)) return s;
            }
            return null;
        }
    }
}
