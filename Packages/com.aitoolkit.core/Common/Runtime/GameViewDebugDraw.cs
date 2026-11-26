using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace AIToolkit.Common {

    //How debug lines and shapes show where something is in front of them
    public enum DebugDrawOcclusion {
        Hidden,     //walls hide them, like real objects
        Shown       //always on top
    }

    //Shows DebugDraw output in the Game view while playing. Anything that wants to draw subscribes to Draw.
    //It's called twice a frame: once for lines and shapes, which become a mesh the camera renders with the scene
    //(so walls can hide them), and once for labels (OnGUI). Works with URP and the built-in pipeline.
    public static class GameViewDebugDraw {
        //Raised while drawing; draw with DebugDraw
        public static event Action Draw;
        public static event Action<bool> EnabledChanged;

        private static bool s_enabled;
        public static bool Enabled {
            get => s_enabled;
            set {
                if (s_enabled == value) return;
                s_enabled = value;
                Install();
                EnabledChanged?.Invoke(value);
            }
        }

        public static DebugDrawOcclusion Occlusion = DebugDrawOcclusion.Hidden;

        private static readonly MeshTarget s_mesh = new MeshTarget();
        private static readonly GuiTarget s_gui = new GuiTarget();
        private static GameViewDebugDrawHost s_host;
        private static Camera s_top;
        private static int s_topFrame = -1;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Boot() => Install();

        private static void Install() {
            if (!Application.isPlaying || !s_enabled || s_host != null) return;
            var go = new GameObject("Game View Debug Draw") { hideFlags = HideFlags.HideAndDontSave };
            UnityEngine.Object.DontDestroyOnLoad(go);
            s_host = go.AddComponent<GameViewDebugDrawHost>();
        }

        //The camera the player sees: the highest-depth one drawing to the screen
        private static Camera TopCamera() {
            if (s_topFrame == Time.frameCount && s_top != null) return s_top;
            s_top = null;
            foreach (Camera c in Camera.allCameras) {
                if (c.cameraType != CameraType.Game || c.targetTexture != null) continue;
                if (s_top == null || c.depth > s_top.depth) s_top = c;
            }
            s_topFrame = Time.frameCount;
            return s_top;
        }

        //From the host's LateUpdate: build this frame's mesh and hand it to the camera
        internal static void DrawShapes() {
            if (!s_enabled || Draw == null) return;
            Camera cam = TopCamera();
            if (cam == null || !s_mesh.Begin(cam)) return;
            using (DebugDraw.Into(s_mesh, true)) Invoke();
            s_mesh.End(Occlusion);
        }

        internal static void DrawLabels() {
            if (!s_enabled || Draw == null || Event.current.type != EventType.Repaint) return;
            Camera cam = TopCamera();
            if (cam == null) return;
            s_gui.Begin(cam);
            using (DebugDraw.Into(s_gui, true)) Invoke();
        }

        private static void Invoke() {
            foreach (Delegate d in Draw.GetInvocationList()) {
                try { ((Action)d)(); }
                catch (Exception e) { Debug.LogException(e); }
            }
        }


        // --------LINES AND SHAPES: a mesh in the world, depth tested against the scene-------

        private sealed class MeshTarget : IDebugDrawTarget {
            private Material m_visible, m_onTop;
            private Mesh m_meshData;
            private Camera m_cam;
            private Vector3 m_camPos, m_camForward;
            private float m_worldPerPixel;     //at 1 m in front of the camera (perspective), or anywhere (orthographic)
            private readonly List<Vector3> m_verts = new List<Vector3>();
            private readonly List<Color> m_colors = new List<Color>();
            private readonly List<int> m_fills = new List<int>();
            private readonly List<int> m_lines = new List<int>();
            private readonly List<int> m_all = new List<int>();
            //Drawn with DebugDraw.depthTested on: always hidden by walls
            private readonly List<int> m_depthFills = new List<int>();
            private readonly List<int> m_depthLines = new List<int>();
            private readonly List<int> m_depthAll = new List<int>();
            private const int MaxDashes = 400;

            public bool Begin(Camera cam) {
                if (m_visible == null) {
                    Shader shader = Shader.Find("Hidden/Internal-Colored");
                    if (shader == null) return false;
                    m_visible = MakeMaterial(shader, CompareFunction.LessEqual, 1f);
                    m_onTop = MakeMaterial(shader, CompareFunction.Always, 1f);
                    m_meshData = new Mesh { name = "Debug Draw", hideFlags = HideFlags.HideAndDontSave, indexFormat = IndexFormat.UInt32 };
                    m_meshData.MarkDynamic();
                }
                m_cam = cam;
                m_camPos = cam.transform.position;
                m_camForward = cam.transform.forward;
                float h = Mathf.Max(1f, cam.pixelHeight);
                m_worldPerPixel = cam.orthographic ? 2f * cam.orthographicSize / h : 2f * Mathf.Tan(cam.fieldOfView * 0.5f * Mathf.Deg2Rad) / h;
                m_verts.Clear();
                m_colors.Clear();
                m_fills.Clear();
                m_lines.Clear();
                m_depthFills.Clear();
                m_depthLines.Clear();
                return true;
            }

            private static Material MakeMaterial(Shader shader, CompareFunction zTest, float alpha) {
                var m = new Material(shader) { hideFlags = HideFlags.HideAndDontSave, renderQueue = 4000 };
                m.SetInt("_SrcBlend", (int)BlendMode.SrcAlpha);
                m.SetInt("_DstBlend", (int)BlendMode.OneMinusSrcAlpha);
                m.SetInt("_Cull", (int)CullMode.Off);
                m.SetInt("_ZWrite", 0);
                m.SetInt("_ZTest", (int)zTest);
                m.SetColor("_Color", new Color(1f, 1f, 1f, alpha));
                return m;
            }

            public void End(DebugDrawOcclusion occlusion) {
                if (m_verts.Count == 0) return;

                //Fills first, lines over them
                m_all.Clear();
                m_all.AddRange(m_fills);
                m_all.AddRange(m_lines);
                m_depthAll.Clear();
                m_depthAll.AddRange(m_depthFills);
                m_depthAll.AddRange(m_depthLines);
                m_meshData.Clear();
                m_meshData.subMeshCount = 2;
                m_meshData.SetVertices(m_verts);
                m_meshData.SetColors(m_colors);
                m_meshData.SetTriangles(m_all, 0, false);
                m_meshData.SetTriangles(m_depthAll, 1, false);
                m_meshData.bounds = new Bounds(m_camPos, Vector3.one * 100000f);

                //Depth-tested shapes first, so lines draw over them
                if (m_depthAll.Count > 0) Render(m_visible, 1);
                if (m_all.Count > 0) {
                    Render(occlusion == DebugDrawOcclusion.Shown ? m_onTop : m_visible, 0);
                }
                m_cam = null;
            }

            private void Render(Material material, int submesh) {
                var rp = new RenderParams(material) {
                    camera = m_cam,
                    shadowCastingMode = ShadowCastingMode.Off,
                    receiveShadows = false,
                    worldBounds = m_meshData.bounds
                };
                Graphics.RenderMesh(rp, m_meshData, submesh, Matrix4x4.identity);
            }

            public void Line(Vector3 a, Vector3 b, Color color, float width) => Segment(a, b, color, Mathf.Max(1.5f, width));

            public void DottedLine(Vector3 a, Vector3 b, Color color, float dash) {
                dash = Mathf.Max(2f, dash);
                float pixels = Vector3.Distance(a, b) / PixelSize((a + b) * 0.5f);
                int dashes = Mathf.Clamp(Mathf.CeilToInt(pixels / (dash * 2f)), 1, MaxDashes);
                for (int i = 0; i < dashes; i++) {
                    Segment(Vector3.Lerp(a, b, (float)i / dashes), Vector3.Lerp(a, b, (i + 0.5f) / dashes), color, 1.5f);
                }
            }

            public void Triangle(Vector3 a, Vector3 b, Vector3 c, Color color) {
                int i = m_verts.Count;
                m_verts.Add(a); m_verts.Add(b); m_verts.Add(c);
                m_colors.Add(color); m_colors.Add(color); m_colors.Add(color);
                List<int> fills = DebugDraw.depthTested ? m_depthFills : m_fills;
                fills.Add(i); fills.Add(i + 1); fills.Add(i + 2);
            }

            public void Label(Vector3 position, string richText, Color tint, bool small) { }

            //World size of one pixel at this point
            private float PixelSize(Vector3 p) {
                if (m_cam.orthographic) return m_worldPerPixel;
                float depth = Mathf.Max(m_cam.nearClipPlane, Vector3.Dot(p - m_camPos, m_camForward));
                return m_worldPerPixel * depth;
            }

            //A strip facing the camera, `width` pixels wide at both ends
            private void Segment(Vector3 a, Vector3 b, Color color, float width) {
                Vector3 along = b - a;
                if (along.sqrMagnitude < 1e-8f) return;
                Vector3 toCam = m_cam.orthographic ? -m_camForward : m_camPos - (a + b) * 0.5f;
                Vector3 side = Vector3.Cross(along, toCam);
                if (side.sqrMagnitude < 1e-10f) return;   //pointing straight at the camera
                side.Normalize();

                Vector3 sa = side * (PixelSize(a) * width * 0.5f), sb = side * (PixelSize(b) * width * 0.5f);
                int i = m_verts.Count;
                m_verts.Add(a - sa); m_verts.Add(a + sa); m_verts.Add(b + sb); m_verts.Add(b - sb);
                for (int k = 0; k < 4; k++) m_colors.Add(color);
                List<int> lines = DebugDraw.depthTested ? m_depthLines : m_lines;
                lines.Add(i); lines.Add(i + 1); lines.Add(i + 2);
                lines.Add(i); lines.Add(i + 2); lines.Add(i + 3);
            }
        }


        // --------LABELS: OnGUI-------

        private sealed class GuiTarget : IDebugDrawTarget {
            private Camera m_cam;
            private GUIStyle m_box, m_small;
            private readonly GUIContent m_content = new GUIContent();

            public void Begin(Camera cam) {
                m_cam = cam;
                if (m_box != null) return;
                m_box = new GUIStyle(GUI.skin.box) {
                    richText = true,
                    alignment = TextAnchor.MiddleCenter,
                    fontSize = 11,
                    padding = new RectOffset(5, 5, 2, 2),
                    wordWrap = false
                };
                m_box.normal.textColor = Color.white;
                m_small = new GUIStyle(GUI.skin.label) { richText = true, fontSize = 10, wordWrap = false };
                m_small.normal.textColor = Color.white;
            }

            public void Line(Vector3 a, Vector3 b, Color color, float width) { }
            public void DottedLine(Vector3 a, Vector3 b, Color color, float dash) { }
            public void Triangle(Vector3 a, Vector3 b, Vector3 c, Color color) { }

            public void Label(Vector3 position, string richText, Color tint, bool small) {
                Vector3 p = m_cam.WorldToScreenPoint(position);
                if (p.z < 1f) return;   //behind the camera, or right in its face (e.g. the watched player's own label)

                GUIStyle style = small ? m_small : m_box;
                m_content.text = richText;
                Vector2 size = style.CalcSize(m_content);
                var rect = new Rect(p.x - size.x * 0.5f, Screen.height - p.y - size.y, size.x, size.y);
                if (rect.xMax < 0f || rect.yMax < 0f || rect.x > Screen.width || rect.y > Screen.height) return;

                Color prev = GUI.color;
                GUI.color = tint;
                GUI.Label(rect, m_content, style);
                GUI.color = prev;
            }
        }
    }
}
