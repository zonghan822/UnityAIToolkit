using System;
using UnityEditor;
using UnityEngine;

namespace AIToolkit.Common.Editor {

    //A horizontal timeline for anything recorded over time: coloured tracks, event markers,
    //a cursor, a legend, and click-and-drag scrubbing.
    //Keep one instance per window (it remembers whether a drag is in progress), set Start/End
    //each repaint, then call the Draw methods with the rects you want.
    public class TimelineView {
        public enum LegendShape { Square, Line }

        public float Start;
        public float End;

        private bool m_dragging;

        private float Span => Mathf.Max(0.01f, End - Start);

        public float TimeToX(Rect strip, float time) => strip.x + (time - Start) / Span * strip.width;

        public float XToTime(Rect strip, float x) => Start + Mathf.Clamp01((x - strip.x) / strip.width) * Span;

        //One block per sample: sample i's colour fills from its time to the next sample's time
        //(the last one runs to the end of the strip). Return null from colorAt to leave a gap.
        public void DrawTrack(Rect strip, int count, Func<int, float> timeAt, Func<int, Color?> colorAt) {
            for (int i = 0; i < count; i++) {
                Color? color = colorAt(i);
                if (color == null) continue;

                float xa = TimeToX(strip, timeAt(i));
                float xb = i + 1 < count ? TimeToX(strip, timeAt(i + 1)) : strip.xMax;
                EditorGUI.DrawRect(new Rect(xa, strip.y, Mathf.Max(1f, xb - xa), strip.height), color.Value);
            }
        }

        //A thin vertical tick, e.g. for an event. Times before Start are skipped.
        public void DrawMarker(Rect strip, float time, Color color) {
            if (time < Start) return;
            float x = TimeToX(strip, time);
            EditorGUI.DrawRect(new Rect(x, strip.y - 3f, 1f, strip.height + 6f), color);
        }

        //The playhead. `extraBelow` lets it reach down over tracks drawn under the strip.
        public void DrawCursor(Rect strip, float time, float extraBelow = 12f) {
            float x = TimeToX(strip, time);
            EditorGUI.DrawRect(new Rect(x - 1f, strip.y - 4f, 3f, strip.height + 4f + extraBelow), Color.white);
        }

        //Click or drag inside `hitArea` to pick a time on `strip`. Returns true on the events that
        //moved the scrub position; the caller decides what scrubbing means (pause, seek, ...).
        public bool HandleScrub(Rect hitArea, Rect strip, out float time) {
            time = 0f;
            Event e = Event.current;

            if (e.type == EventType.MouseDown && e.button == 0 && hitArea.Contains(e.mousePosition)) {
                m_dragging = true;
                time = XToTime(strip, e.mousePosition.x);
                e.Use();
                return true;
            }
            if (e.type == EventType.MouseDrag && m_dragging) {
                time = XToTime(strip, e.mousePosition.x);
                e.Use();
                return true;
            }
            if (e.type == EventType.MouseUp && m_dragging) {
                m_dragging = false;
                e.Use();
            }
            return false;
        }

        //Draws one legend entry at (x, y) and returns the x where the next entry should start
        public static float DrawLegendItem(float x, float y, string label, Color color, LegendShape shape = LegendShape.Square) {
            float w = EditorStyles.miniLabel.CalcSize(new GUIContent(label)).x;

            if (shape == LegendShape.Square) {
                EditorGUI.DrawRect(new Rect(x, y + 4f, 9f, 9f), color);
                GUI.Label(new Rect(x + 12f, y, w + 4f, 16f), label, EditorStyles.miniLabel);
            }
            else {
                EditorGUI.DrawRect(new Rect(x, y + 7f, 12f, 3f), color);
                GUI.Label(new Rect(x + 15f, y, w + 4f, 16f), label, EditorStyles.miniLabel);
            }
            return x + w + 28f;
        }
    }
}
