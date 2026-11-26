using System;
using AIToolkit;
using UnityEngine;
using UnityEngine.InputSystem;

namespace AIToolkit.Simulation {

    //Which player a setup is for
    public enum SimTarget {
        SceneObject,    //an object placed in the scene
        PlayerNumber,   //the Nth player to join (PlayerInput.playerIndex), placed or spawned
        NameContains    //spawned players whose name contains some text (all of them)
    }

    //One player the Simulator plays, set up in the Simulator window and stored in the scene's Simulation asset.
    //Nothing is added to the player object until a simulation starts.
    [Serializable]
    public class SimPlayerSetup {
        [Tooltip("Off: left out of the simulation")]
        public bool include = true;
        [Tooltip("Scene Object: one placed in the scene. Player Number: the Nth player to join while playing, placed or spawned. " +
                 "Name Contains: every spawned player whose name contains some text.")]
        public SimTarget target = SimTarget.SceneObject;
        [Tooltip("A scene object with a PlayerInput")]
        public SimSceneRef player = new SimSceneRef();
        [Tooltip("0 = the first player to join (PlayerInput.playerIndex)")]
        [Min(0)] public int playerNumber = 0;
        [Tooltip("Part of the spawned object's name, e.g. Ghost")]
        public string nameContains = "";
        [Tooltip("Optional: the prefab this player is spawned from. Only used in the Editor, to check the setup and to pick child objects (View Child).")]
        public GameObject prefab;
        [Tooltip("Its instructions")]
        public BehaviorTreeAsset behaviorTree;
        [Tooltip("Who plays it when the game starts. Bot: its behavior tree. Human: your keyboard and mouse. Idle: nobody.")]
        public SimControl startAs = SimControl.Bot;
        [Tooltip("Route for Patrol To Next Waypoint")]
        public SimSceneRef[] waypoints = new SimSceneRef[0];

        public SimPlayerSettings settings = new SimPlayerSettings();
        public SimAgentSettings perception = new SimAgentSettings();

        public bool IsSpawned => target != SimTarget.SceneObject;

        public bool Matches(PlayerInput input) {
            if (input == null) return false;
            switch (target) {
                case SimTarget.SceneObject: return player.IsSet && SimSceneRef.PathOf(input.transform) == player.path;
                case SimTarget.PlayerNumber: return input.playerIndex == playerNumber;
                default:
                    return !string.IsNullOrEmpty(nameContains) &&
                           input.gameObject.name.IndexOf(nameContains, StringComparison.OrdinalIgnoreCase) >= 0;
            }
        }

        //"Player 2", "Spawned \"Ghost\"", or the scene object's name
        public string Describe() {
            switch (target) {
                case SimTarget.SceneObject: return player.IsSet ? player.Name : "(no player object)";
                case SimTarget.PlayerNumber: return $"Player {playerNumber + 1}";
                default: return string.IsNullOrEmpty(nameContains) ? "(no name set)" : $"Spawned \"{nameContains}\"";
            }
        }

        //Display name if set, else what it targets
        public string Name => !string.IsNullOrEmpty(settings.displayName) ? settings.displayName : Describe();
    }

    //How the bot presses this player's input
    [Serializable]
    public class SimPlayerSettings {
        [Tooltip("Shown in the Simulator window and HUD. Empty: the object's name.")]
        public string displayName = "";

        [Header("Input")]
        [Tooltip("Control scheme the bot plays with, e.g. KeyboardMouse or Gamepad. Empty: the PlayerInput's default scheme, else the first one.")]
        public string controlScheme = "";
        [Tooltip("Control scheme used when you take over. Empty: whichever scheme your connected devices fit.")]
        public string humanControlScheme = "";
        [Tooltip("The action the bot walks with (Move To Point, Chase Target, Patrol...). Empty: found automatically, e.g. an action named Move.")]
        public string moveAction = "";
        [Tooltip("The action the bot turns its view with (Face Target, Aim At Target, Turn View...). Empty: found automatically, e.g. an action named Look.")]
        public string lookAction = "";

        [Header("View")]
        [Tooltip("Where this player looks from: its camera, or the pivot its camera follows. Move input is relative to it, and look input turns it. Empty: the PlayerInput's camera, else the player object.")]
        public SimSceneRef view = new SimSceneRef();
        [Tooltip("For spawned players: the View, as a child of the player found by path (e.g. CameraRoot/Pivot). Used when View is empty.")]
        public string viewChild = "";
        [Tooltip("Only active while this is the player being watched, e.g. its own camera rig and HUD")]
        public SimSceneRef[] watchOnly = new SimSceneRef[0];
        [Tooltip("Same, for spawned players: children of the player found by path")]
        public string[] watchOnlyChildren = new string[0];
        [Tooltip("Turn the view to where it walks while not aiming at anything, like a person playing")]
        public bool lookWhereMoving = true;
        [Tooltip("Degrees off that still count as on target")]
        public float aimTolerance = 2.5f;
        [Tooltip("Share of the remaining turn taken each frame. Lower is smoother, higher is snappier.")]
        [Range(0.05f, 1f)] public float lookResponsiveness = 0.35f;

        [Header("Movement")]
        [Tooltip("Within this distance of a path corner it heads for the next one")]
        public float cornerRadius = 0.5f;
        [Tooltip("Seconds between NavMesh path updates")]
        public float repathInterval = 0.25f;
        [Tooltip("For movement bound to keys (WASD): how far the stick must lean before a key is pressed")]
        [Range(0.1f, 0.9f)] public float keyThreshold = 0.38f;
        [Tooltip("How close counts as arrived")]
        public float stoppingDistance = 0.6f;
    }

    //What the bot notices: copied onto the AIAgent the Simulator adds
    [Serializable]
    public class SimAgentSettings {
        [Tooltip("Goes after the nearest visible object on these layers. Nothing: a fixed Target Tag instead (or the game sets AIAgent.target).")]
        public LayerMask targetLayers = 0;
        [Tooltip("Used when Target Layers is Nothing. Empty: no target unless the game sets one.")]
        public string targetTag = "";
        public float viewDistance = 25f;
        [Range(10f, 360f)] public float viewAngle = 120f;
        [Tooltip("How far up/down it can see, in degrees. 180 = no limit. Only used with Target Layers.")]
        [Range(10f, 180f)] public float verticalViewAngle = 180f;
        public float eyeHeight = 1.6f;
        [Tooltip("Target is always noticed inside this radius, even from behind")]
        public float proximityRadius = 2f;
        public LayerMask obstacleMask = ~0;
        [Tooltip("Tree ticks per second. 0 = every frame.")]
        public float tickRate = 0f;

        public void ApplyTo(AIAgent agent) {
            agent.targetLayers = targetLayers;
            agent.targetTag = targetTag;
            agent.viewDistance = viewDistance;
            agent.viewAngle = viewAngle;
            agent.verticalViewAngle = verticalViewAngle;
            agent.eyeHeight = eyeHeight;
            agent.proximityRadius = proximityRadius;
            agent.obstacleMask = obstacleMask;
            agent.tickRate = tickRate;
        }
    }
}
