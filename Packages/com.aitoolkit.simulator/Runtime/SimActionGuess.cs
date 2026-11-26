using System;
using UnityEngine.InputSystem;

namespace AIToolkit.Simulation {

    //Finds a game's move and look actions without being told: the two-axis actions named (or bound) like them.
    //"Move" / "Look" win outright; then names like Locomotion or Aim; then what they're bound to (WASD or the
    //left stick for moving, the mouse or the right stick for looking).
    public static class SimActionGuess {
        public static InputAction Move(InputActionAsset actions) => Best(actions, MoveScore);
        public static InputAction Look(InputActionAsset actions) => Best(actions, LookScore);

        //"Map/Action", which FindAction always resolves to this action
        public static string PathOf(InputAction action) => action == null ? "" : $"{action.actionMap.name}/{action.name}";

        private static InputAction Best(InputActionAsset actions, Func<InputAction, int> score) {
            if (actions == null) return null;
            InputAction best = null;
            int bestScore = 0;
            foreach (InputActionMap map in actions.actionMaps) {
                foreach (InputAction a in map.actions) {
                    if (!IsTwoAxis(a)) continue;
                    int s = score(a);
                    if (s > bestScore) {
                        bestScore = s;
                        best = a;
                    }
                }
            }
            return best;
        }

        private static int MoveScore(InputAction a) {
            string n = a.name.ToLowerInvariant();
            if (n == "move") return 100;
            if (n.Contains("move") || n.Contains("locomotion") || n.Contains("walk")) return 80;
            if (BoundTo(a, "leftStick") || BoundTo(a, "<Keyboard>/w")) return 50;
            return 0;
        }

        private static int LookScore(InputAction a) {
            string n = a.name.ToLowerInvariant();
            if (n == "look") return 100;
            if (n.Contains("look")) return 80;
            if (n.Contains("aim") || n.Contains("camera") || n.Contains("view")) return 60;
            if (BoundTo(a, "<Mouse>/delta") || BoundTo(a, "rightStick")) return 50;
            return 0;
        }

        private static bool IsTwoAxis(InputAction a) {
            string t = a.expectedControlType;
            if (t == "Vector2" || t == "Stick" || t == "Dpad") return true;
            if (a.type == InputActionType.Button) return false;
            foreach (InputBinding b in a.bindings) {
                if (b.isComposite && (b.path == "2DVector" || b.path == "Dpad")) return true;
            }
            return false;
        }

        private static bool BoundTo(InputAction a, string pathPart) {
            foreach (InputBinding b in a.bindings) {
                if (!string.IsNullOrEmpty(b.path) && b.path.IndexOf(pathPart, StringComparison.OrdinalIgnoreCase) >= 0) return true;
            }
            return false;
        }
    }
}
