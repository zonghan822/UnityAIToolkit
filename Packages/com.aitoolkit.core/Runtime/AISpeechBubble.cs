using UnityEngine;

namespace AIToolkit {

    //A speech bubble above a character: the behavior tree's Say node shows it, or game code with
    //  AISpeechBubble.For(gameObject).Show("Reloading!", 1.5f);
    //Drawn in the Game view (and in builds) over everything else. Added by itself the first time something is said,
    //or add it yourself to change its look.
    [AddComponentMenu("AI Toolkit/AI Speech Bubble")]
    [DisallowMultipleComponent]
    public class AISpeechBubble : MonoBehaviour {
        [Tooltip("Metres above the character's feet. Below 0: just above the AI Agent's eyes (Eye Height + 0.9).")]
        public float height = -1f;
        public int fontSize = 16;
        [Tooltip("Longer messages wrap onto more lines at this width (pixels)")]
        [Min(60f)] public float maxWidth = 280f;
        [Tooltip("Not shown when the camera is further away than this (metres)")]
        [Min(1f)] public float maxDistance = 40f;
        public Color background = new Color(1f, 1f, 1f, 0.95f);
        public Color textColor = new Color(0.1f, 0.1f, 0.1f);

        private const float FadeIn = 0.1f;
        private const float FadeOut = 0.25f;
        private const float TailSize = 10f;

        private string m_text;
        private float m_shownAt;
        private float m_until;
        private AIAgent m_agent;

        private static Texture2D s_box;
        private static Texture2D s_tail;
        private GUIStyle m_style;

        public bool IsShowing => !string.IsNullOrEmpty(m_text) && Time.time < m_until;
        public string Text => IsShowing ? m_text : null;

        //The bubble on this object, added if it hasn't got one
        public static AISpeechBubble For(GameObject go) {
            if (go == null) return null;
            return go.TryGetComponent(out AISpeechBubble bubble) ? bubble : go.AddComponent<AISpeechBubble>();
        }

        //Shows the message for `seconds`, replacing whatever it was saying
        public void Show(string text, float seconds) {
            bool wasShowing = IsShowing;
            m_text = text;
            m_until = Time.time + Mathf.Max(0.1f, seconds);
            if (!wasShowing) m_shownAt = Time.time;   //saying something new while already talking doesn't fade in again
        }

        public void Hide() {
            m_text = null;
        }

        private void Awake() {
            m_agent = GetComponent<AIAgent>();
        }

        private void OnGUI() {
            if (Event.current.type != EventType.Repaint || !IsShowing) return;
            Camera cam = Camera.main;
            if (cam == null) return;

            float up = height >= 0f ? height : (m_agent != null ? m_agent.eyeHeight : 1.5f) + 0.9f;
            Vector3 world = transform.position + Vector3.up * up;
            Vector3 screen = cam.WorldToScreenPoint(world);
            if (screen.z <= 0f || screen.z > maxDistance) return;

            EnsureStyle();
            var content = new GUIContent(m_text);
            float width = Mathf.Min(m_style.CalcSize(content).x, maxWidth);
            float boxHeight = m_style.CalcHeight(content, width);

            //the tail's tip sits on the point above the head; the box sits on top of the tail
            Vector2 tip = new Vector2(screen.x, Screen.height - screen.y);
            var box = new Rect(tip.x - width * 0.5f, tip.y - TailSize - boxHeight, width, boxHeight);

            float alpha = Mathf.Min(Mathf.Clamp01((Time.time - m_shownAt) / FadeIn), Mathf.Clamp01((m_until - Time.time) / FadeOut));
            Color oldColor = GUI.color, oldBackground = GUI.backgroundColor;

            //the tail is a plain texture (tinted by GUI.color); the box's background by GUI.backgroundColor, its text by the style
            GUI.color = new Color(background.r, background.g, background.b, background.a * alpha);
            GUI.DrawTexture(new Rect(tip.x - TailSize, tip.y - TailSize - 1f, TailSize * 2f, TailSize + 1f), s_tail);

            GUI.color = new Color(1f, 1f, 1f, alpha);
            GUI.backgroundColor = new Color(background.r, background.g, background.b, background.a);
            m_style.normal.textColor = textColor;
            GUI.Box(box, content, m_style);

            GUI.color = oldColor;
            GUI.backgroundColor = oldBackground;
        }

        private void EnsureStyle() {
            if (s_box == null) s_box = RoundedBox(32, 10);
            if (s_tail == null) s_tail = Tail(20, 11);

            if (m_style == null) {
                m_style = new GUIStyle {
                    alignment = TextAnchor.MiddleCenter,
                    wordWrap = true,
                    richText = true,
                    padding = new RectOffset(12, 12, 8, 8),
                    border = new RectOffset(10, 10, 10, 10),
                };
                m_style.normal.background = s_box;
            }
            m_style.fontSize = fontSize;
        }

        //White rounded rectangle, 9-sliced by the style's border so corners keep their shape at any size
        private static Texture2D RoundedBox(int size, int radius) {
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false) { hideFlags = HideFlags.HideAndDontSave, wrapMode = TextureWrapMode.Clamp };
            for (int y = 0; y < size; y++) {
                for (int x = 0; x < size; x++) {
                    float cx = Mathf.Clamp(x + 0.5f, radius, size - radius);
                    float cy = Mathf.Clamp(y + 0.5f, radius, size - radius);
                    float d = Vector2.Distance(new Vector2(x + 0.5f, y + 0.5f), new Vector2(cx, cy));
                    tex.SetPixel(x, y, new Color(1f, 1f, 1f, Mathf.Clamp01(radius - d + 0.5f)));
                }
            }
            tex.Apply();
            return tex;
        }

        //White triangle pointing down (its tip at the bottom middle)
        private static Texture2D Tail(int width, int heightPx) {
            var tex = new Texture2D(width, heightPx, TextureFormat.RGBA32, false) { hideFlags = HideFlags.HideAndDontSave, wrapMode = TextureWrapMode.Clamp };
            for (int y = 0; y < heightPx; y++) {
                float half = width * 0.5f * (y + 0.5f) / heightPx;   //y = 0 is the bottom row: narrowest
                for (int x = 0; x < width; x++) {
                    float fromMiddle = Mathf.Abs(x + 0.5f - width * 0.5f);
                    tex.SetPixel(x, y, new Color(1f, 1f, 1f, Mathf.Clamp01(half - fromMiddle + 0.5f)));
                }
            }
            tex.Apply();
            return tex;
        }
    }
}
