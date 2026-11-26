using System;
using UnityEngine;

namespace AIToolkit.Common {

    //Where DebugDraw calls end up: the Scene view (Handles, in the Editor) or the Game view (GameViewDebugDraw)
    public interface IDebugDrawTarget {
        void Line(Vector3 a, Vector3 b, Color color, float width);
        void DottedLine(Vector3 a, Vector3 b, Color color, float dash);
        void Triangle(Vector3 a, Vector3 b, Vector3 c, Color color);
        void Label(Vector3 position, string richText, Color tint, bool small);
    }

    //Immediate-mode debug drawing (lines, discs, arcs, labels) that works in both the Scene view and the
    //Game view, so one overlay can draw into either. Calls outside a draw pass do nothing.
    public static class DebugDraw {
        public static Color color = Color.white;

        //Game view: what's drawn while this is on is always hidden by walls in front of it, whatever the
        //Through Walls setting (e.g. shapes lying on the floor, which would otherwise be painted onto walls)
        public static bool depthTested;

        public static IDebugDrawTarget Target { get; private set; }
        //Drawing into the Game view rather than the Scene view
        public static bool InGameView { get; private set; }

        //Sends drawing to a target until disposed
        public static Scope Into(IDebugDrawTarget target, bool gameView) {
            var scope = new Scope(Target, InGameView, color, depthTested);
            Target = target;
            InGameView = gameView;
            return scope;
        }

        public readonly struct Scope : IDisposable {
            private readonly IDebugDrawTarget m_target;
            private readonly bool m_gameView;
            private readonly Color m_color;
            private readonly bool m_depthTested;

            public Scope(IDebugDrawTarget target, bool gameView, Color color, bool depthTested) {
                m_target = target;
                m_gameView = gameView;
                m_color = color;
                m_depthTested = depthTested;
            }

            public void Dispose() {
                Target = m_target;
                InGameView = m_gameView;
                color = m_color;
                depthTested = m_depthTested;
            }
        }

        public static void Line(Vector3 a, Vector3 b, float width = 1f) => Target?.Line(a, b, color, width);

        //`dash`: dash length in pixels
        public static void DottedLine(Vector3 a, Vector3 b, float dash = 4f) => Target?.DottedLine(a, b, color, dash);

        public static void WireDisc(Vector3 centre, Vector3 normal, float radius, float width = 1f) =>
            WireArc(centre, normal, Perpendicular(normal), 360f, radius, width);

        //Like Handles.DrawWireArc: starts at `from` and turns `angle` degrees around `normal`
        public static void WireArc(Vector3 centre, Vector3 normal, Vector3 from, float angle, float radius, float width = 1f) {
            if (Target == null || radius <= 0f) return;
            int segments = Segments(angle);
            Vector3 start = from.normalized * radius;
            Vector3 prev = centre + start;
            for (int i = 1; i <= segments; i++) {
                Vector3 next = centre + Quaternion.AngleAxis(angle * i / segments, normal) * start;
                Target.Line(prev, next, color, width);
                prev = next;
            }
        }

        public static void Triangle(Vector3 a, Vector3 b, Vector3 c) => Target?.Triangle(a, b, c, color);

        public static void SolidDisc(Vector3 centre, Vector3 normal, float radius) =>
            SolidArc(centre, normal, Perpendicular(normal), 360f, radius);

        public static void SolidArc(Vector3 centre, Vector3 normal, Vector3 from, float angle, float radius) {
            if (Target == null || radius <= 0f) return;
            int segments = Segments(angle);
            Vector3 start = from.normalized * radius;
            Vector3 prev = centre + start;
            for (int i = 1; i <= segments; i++) {
                Vector3 next = centre + Quaternion.AngleAxis(angle * i / segments, normal) * start;
                Target.Triangle(centre, prev, next, color);
                prev = next;
            }
        }

        //Rich-text label at a point in the world. Dimmed unless emphasised; small = plain text with no box.
        public static void Label(Vector3 position, string richText, bool emphasise = true, bool small = false) =>
            Target?.Label(position, richText, new Color(1f, 1f, 1f, emphasise ? 1f : 0.75f), small);

        private static int Segments(float angle) => Mathf.Clamp(Mathf.CeilToInt(Mathf.Abs(angle) / 7.5f), 2, 64);

        private static Vector3 Perpendicular(Vector3 normal) {
            Vector3 n = normal.normalized;
            Vector3 other = Mathf.Abs(n.y) < 0.99f ? Vector3.up : Vector3.right;
            return Vector3.Cross(n, other).normalized;
        }
    }
}
