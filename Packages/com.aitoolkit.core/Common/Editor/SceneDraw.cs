using System;
using UnityEngine;

namespace AIToolkit.Common.Editor {

    //Debug drawing for recorded characters: movement trails, a ghost outline at a past moment, a path to a
    //destination, and floating labels. Draws through DebugDraw, so it shows in whichever view is being drawn
    //(see DebugDrawViews).
    public static class SceneDraw {

        //Lines joining recorded positions 0..lastIndex, each segment in the colour of its end sample
        public static void Trail(int count, Func<int, Vector3> positionAt, Func<int, Color> colorAt, int lastIndex, float lift = 0.05f, float width = 3f) {
            Vector3 up = Vector3.up * lift;
            for (int i = 1; i <= lastIndex && i < count; i++) {
                DebugDraw.color = colorAt(i);
                DebugDraw.Line(positionAt(i - 1) + up, positionAt(i) + up, width);
            }
        }

        //A wireframe capsule with a facing line: "this is where it was"
        public static void GhostOutline(Vector3 feet, Quaternion rotation, Color color, float radius = 0.5f, float height = 2f) {
            Vector3 forward = rotation * Vector3.forward;
            Vector3 side = Vector3.right * radius;

            DebugDraw.color = color;
            DebugDraw.WireDisc(feet, Vector3.up, radius, 2f);
            DebugDraw.WireDisc(feet + Vector3.up * height, Vector3.up, radius, 2f);
            DebugDraw.Line(feet + side, feet + side + Vector3.up * height);
            DebugDraw.Line(feet - side, feet - side + Vector3.up * height);
            DebugDraw.Line(feet + Vector3.up * (height * 0.5f), feet + Vector3.up * (height * 0.5f) + forward * (radius * 2.4f), 3f);
        }

        //Dotted line from a character to where it is heading, with a ring at the destination
        public static void PathTo(Vector3 from, Vector3 destination, Color color) {
            DebugDraw.color = color;
            DebugDraw.DottedLine(from + Vector3.up * 0.1f, destination + Vector3.up * 0.1f, 4f);
            DebugDraw.WireDisc(destination, Vector3.up, 0.35f);
        }

        //A route through several corners (e.g. a NavMesh path): dotted segments, a dot at each turn,
        //and a ring at the end. Draws nothing for fewer than 2 points.
        public static void Path(Vector3[] corners, int count, Color color) {
            if (corners == null || count < 2) return;
            DebugDraw.color = color;
            Vector3 lift = Vector3.up * 0.1f;
            for (int i = 1; i < count; i++) {
                DebugDraw.DottedLine(corners[i - 1] + lift, corners[i] + lift, 4f);
                if (i < count - 1) DebugDraw.SolidDisc(corners[i] + lift, Vector3.up, 0.08f);
            }
            DebugDraw.WireDisc(corners[count - 1], Vector3.up, 0.35f);
        }

        //Rich-text label floating above a character. Dimmed unless emphasised.
        public static void Label(Vector3 feet, string richText, bool emphasise, float heightAbove = 2.4f) =>
            DebugDraw.Label(feet + Vector3.up * heightAbove, richText, emphasise);
    }
}
