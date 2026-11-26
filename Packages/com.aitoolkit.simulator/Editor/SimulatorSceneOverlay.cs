using AIToolkit.Common;
using AIToolkit.Common.Editor;
using UnityEditor;
using UnityEngine;

namespace AIToolkit.Simulation.Editor {

    //Debug drawing for the Simulator, in the Scene view and/or Game view (DebugDrawViews): who plays each character, what it's pressing, where it's
    //looking, and the named Sim Points. Sits on top of the AI Toolkit's overlay (paths, vision, ranges).
    [InitializeOnLoad]
    public static class SimulatorSceneOverlay {
        private const string PrefPrefix = "AIToolkit.Simulator.";

        internal static readonly Color HumanColor = new Color(1f, 0.83f, 0.3f);
        internal static readonly Color BotColor = new Color(0.5f, 0.83f, 1f);
        internal static readonly Color IdleColor = new Color(0.6f, 0.6f, 0.6f);

        private static readonly EditorPrefToggle s_labels = new EditorPrefToggle(PrefPrefix + "InputLabels");
        private static readonly EditorPrefToggle s_aim = new EditorPrefToggle(PrefPrefix + "AimLines");
        private static readonly EditorPrefToggle s_points = new EditorPrefToggle(PrefPrefix + "Points");

        public static bool ShowInputLabels { get => s_labels.Value; set => s_labels.Value = value; }
        public static bool ShowAimLines { get => s_aim.Value; set => s_aim.Value = value; }
        public static bool ShowPoints { get => s_points.Value; set => s_points.Value = value; }

        static SimulatorSceneOverlay() {
            DebugDrawViews.Register(Draw);
        }

        internal static Color ModeColor(SimControl mode) =>
            mode == SimControl.Human ? HumanColor : mode == SimControl.Bot ? BotColor : IdleColor;

        private static void Draw() {
            if (ShowPoints) DrawPoints();
            if (!Application.isPlaying) {
                if (ShowInputLabels) DrawSetups();
                return;
            }

            foreach (SimulatedPlayer p in SimulatedPlayer.All) {
                if (p == null || !p.IsStarted) continue;
                Vector3 feet = p.transform.position;
                Color c = ModeColor(p.Mode);
                bool watched = p == Simulator.Watched;

                DebugDraw.color = c;
                DebugDraw.WireDisc(feet + Vector3.up * 0.03f, Vector3.up, 0.7f, watched ? 3f : 1.5f);

                //In the Game view, the line from the watched player's own eyes would just be a dot
                bool ownView = DebugDraw.InGameView && watched;
                if (ShowAimLines && !ownView && p.Mode == SimControl.Bot && p.HasLookGoal) {
                    DebugDraw.color = p.OnTarget ? new Color(0.3f, 1f, 0.4f) : new Color(1f, 0.85f, 0.2f);
                    Vector3 from = p.View.position;
                    DebugDraw.DottedLine(from, p.LookGoalPoint, 3f);
                    DebugDraw.Line(from, from + p.View.forward * 1.5f, 2f);
                }

                if (ShowInputLabels) SceneDraw.Label(feet, Label(p), watched, 3.2f);
            }
        }

        private static string Label(SimulatedPlayer p) {
            string mode = p.Mode == SimControl.Human ? "YOU" : p.Mode == SimControl.Bot ? "BOT" : "IDLE";
            string colour = ColorUtility.ToHtmlStringRGB(ModeColor(p.Mode));
            string text = $"<b>{p.DisplayName}</b> <color=#{colour}>[{mode}]</color>";
            if (p.Mode == SimControl.Bot) {
                string sent = p.Input.LastSent;
                text += "\n" + (string.IsNullOrEmpty(sent) ? "<i>no input</i>" : sent);
            }
            return text;
        }

        //Edit mode: which players the Simulator will play, and with what instructions
        private static void DrawSetups() {
            SimulatorProfile profile = SimulatorProfiles.ForScene(UnityEngine.SceneManagement.SceneManager.GetActiveScene());
            if (profile == null) return;
            foreach (SimPlayerSetup s in profile.players) {
                if (s.target != SimTarget.SceneObject || !s.include) continue;
                GameObject go = SimulatorProfiles.Resolve(s.player);
                if (go == null) continue;
                string colour = ColorUtility.ToHtmlStringRGB(ModeColor(s.startAs));
                string tree = s.behaviorTree != null ? s.behaviorTree.name : "no instructions";
                SceneDraw.Label(go.transform.position, $"<color=#{colour}>SIM</color> {tree}", false, 2.6f);
            }
        }

        private static void DrawPoints() {
            //Edit mode: points aren't registered yet, so find them
            var points = Application.isPlaying ? null : Object.FindObjectsByType<SimPoint>();
            int count = points != null ? points.Length : SimPoint.All.Count;
            for (int i = 0; i < count; i++) {
                SimPoint p = points != null ? points[i] : SimPoint.All[i];
                if (p == null) continue;
                DebugDraw.color = p.color;
                DebugDraw.WireDisc(p.transform.position + Vector3.up * 0.05f, Vector3.up, 0.5f);
                DebugDraw.Label(p.transform.position + Vector3.up * 1.7f, $"<b>{p.PointName}</b>", true, small: true);
            }
        }
    }
}
