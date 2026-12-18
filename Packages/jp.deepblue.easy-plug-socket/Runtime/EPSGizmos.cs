// Easy Plug Socket (EPS)
// SPDX-License-Identifier: MIT

#if UNITY_EDITOR
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace DeepBlue.EasyPlugSocket
{
    /// <summary>
    /// シーンに描く目印（エディターだけ）。
    /// 色は EPS のアイコンに合わせてある：黄緑 = プラグ、紫 = ソケット。
    /// </summary>
    internal static class EPSGizmos
    {
        /// <summary>プラグの色（アイコンの黄緑）。</summary>
        public static readonly Color PlugColor = new Color32(0xAA, 0xD8, 0x16, 0xFF);

        /// <summary>ソケットの色（アイコンの紫）。</summary>
        public static readonly Color SocketColor = new Color32(0xAE, 0x72, 0xF9, 0xFF);

        // 体などに隠れている所は、この濃さで薄く描く。
        private const float HiddenAlpha = 0.42f;

        private const float EntranceRadius = 0.025f;
        private const float HoleDepth = 0.12f;
        private const float ArrowTail = 0.115f;
        private const float ArrowNeck = 0.04f;
        private const float ArrowHead = 0.034f;

        private static GUIStyle _labelStyle;
        private static Texture2D _labelBackground;

        private static Color A(Color c, float alpha)
        {
            c.a = alpha;
            return c;
        }

        private static void Cone(Vector3 center, Vector3 direction, float size)
        {
            Handles.ConeHandleCap(0, center, Quaternion.LookRotation(direction), size, EventType.Repaint);
        }

        /// <summary>
        /// ソケットの目印。紫の輪が入口、黄緑の矢印が「プラグが入ってくる向き」（外から入口へ）。
        /// selected のときは、太く・濃く重ねて描く。
        /// </summary>
        public static void DrawSocket(EPSSocket socket, bool selected)
        {
            var t = socket.transform;
            var s = t.lossyScale.x;
            var matrix = Matrix4x4.TRS(t.position, t.rotation, Vector3.one * (Mathf.Approximately(s, 0) ? 1 : s));
            var shape = socket.ResolvedShape;
            var alpha = selected ? 1f : 0.88f;
            var thickness = selected ? 4.5f : 3f;

            var oldMatrix = Handles.matrix;
            var oldColor = Handles.color;
            var oldZTest = Handles.zTest;
            Handles.matrix = matrix;
            for (var pass = 0; pass < 2; pass++)
            {
                // 1 回目：見えている所。2 回目：物に隠れている所を薄く。
                Handles.zTest = pass == 0 ? CompareFunction.LessEqual : CompareFunction.Greater;
                var k = pass == 0 ? 1f : HiddenAlpha;

                // 入口（紫の輪）
                if (!selected)
                {
                    Handles.color = A(SocketColor, 0.16f * k);
                    Handles.DrawSolidDisc(Vector3.zero, Vector3.forward, EntranceRadius);
                }
                Handles.color = A(SocketColor, alpha * k);
                Handles.DrawWireDisc(Vector3.zero, Vector3.forward, EntranceRadius, thickness);

                // プラグが入ってくる向き（黄緑の矢印）。両側から通る輪は、両側に描く。
                Handles.color = A(PlugColor, alpha * k);
                ArrowIn(1f, thickness);
                if (shape == EPSSocketShape.Ring) ArrowIn(-1f, thickness);

                // 入口の先。穴は中へ続く線（紫）、片側から通る輪は通り抜ける先（黄緑）。
                if (shape == EPSSocketShape.Hole)
                {
                    Handles.color = A(SocketColor, (selected ? 0.8f : 0.55f) * k);
                    Handles.DrawLine(Vector3.zero, Vector3.back * HoleDepth, 2f);
                }
                else if (shape == EPSSocketShape.RingOneWay)
                {
                    Handles.color = A(PlugColor, (selected ? 0.8f : 0.55f) * k);
                    Handles.DrawLine(Vector3.zero, Vector3.back * (HoleDepth * 0.5f), 2f);
                }
            }
            Handles.matrix = oldMatrix;
            Handles.color = oldColor;
            Handles.zTest = oldZTest;

            if (selected) return;

            // 目印をクリックして選べるように、見えない形を置く（Handles で描いたものはクリックで選べないため）。
            Gizmos.matrix = matrix;
            Gizmos.color = Color.clear;
            Gizmos.DrawSphere(Vector3.zero, EntranceRadius);
            Gizmos.DrawCube(new Vector3(0, 0, (ArrowTail + ArrowNeck) * 0.5f), new Vector3(ArrowHead, ArrowHead, ArrowTail - ArrowNeck));
            Gizmos.matrix = Matrix4x4.identity;

            // 名前
            Handles.Label(matrix.MultiplyPoint3x4(new Vector3(0, 0, ArrowTail + 0.015f)), socket.MenuName, LabelStyle);
        }

        // sign が正なら +Z 側（外側）から、負なら -Z 側から、入口へ向かう矢印。
        private static void ArrowIn(float sign, float thickness)
        {
            Handles.DrawLine(Vector3.forward * (ArrowTail * sign), Vector3.forward * (ArrowNeck * sign), thickness + 1f);
            Cone(Vector3.forward * ((ArrowNeck - ArrowHead * 0.4f) * sign), Vector3.back * sign, ArrowHead);
        }

        /// <summary>
        /// プラグの目印（選んでいるときに描く）。黄緑の筒が長さと太さ、中の矢印が先端の向き。
        /// </summary>
        public static void DrawPlug(EPSPlug plug)
        {
            var t = plug.transform;
            var length = plug.length;
            var radius = plug.radius;
            if (plug.UsesShapes && plug.shapes[0] != null)
            {
                // 形の一覧を使うときは、最初の形の大きさで描く
                length = plug.shapes[0].length;
                radius = plug.shapes[0].radius;
            }
            var head = Mathf.Min(radius * 1.8f, length * 0.4f);

            var oldMatrix = Handles.matrix;
            var oldColor = Handles.color;
            var oldZTest = Handles.zTest;
            Handles.matrix = Matrix4x4.TRS(t.position, t.rotation, t.lossyScale);
            for (var pass = 0; pass < 2; pass++)
            {
                Handles.zTest = pass == 0 ? CompareFunction.LessEqual : CompareFunction.Greater;
                var k = pass == 0 ? 1f : HiddenAlpha;

                // 根元（面）
                Handles.color = A(PlugColor, 0.22f * k);
                Handles.DrawSolidDisc(Vector3.zero, Vector3.forward, radius);

                // 筒（長さと太さ）
                Handles.color = A(PlugColor, k);
                Handles.DrawWireDisc(Vector3.zero, Vector3.forward, radius, 3f);
                Handles.DrawWireDisc(Vector3.forward * length, Vector3.forward, radius, 2f);
                for (var i = 0; i < 4; i++)
                {
                    var angle = i * Mathf.PI * 0.5f;
                    var p = new Vector3(Mathf.Cos(angle) * radius, Mathf.Sin(angle) * radius, 0);
                    Handles.DrawLine(p, p + Vector3.forward * length, 2f);
                }

                // 先端の向き（矢印）
                Handles.DrawLine(Vector3.zero, Vector3.forward * (length - head), 3f);
                Cone(Vector3.forward * (length - head * 0.5f), Vector3.forward, head);
            }
            Handles.matrix = oldMatrix;
            Handles.color = oldColor;
            Handles.zTest = oldZTest;
        }

        private static GUIStyle LabelStyle
        {
            get
            {
                if (_labelBackground == null)
                {
                    _labelBackground = new Texture2D(1, 1, TextureFormat.RGBA32, false) { hideFlags = HideFlags.HideAndDontSave };
                    _labelBackground.SetPixel(0, 0, new Color(0.16f, 0.08f, 0.28f, 0.82f));
                    _labelBackground.Apply();
                    _labelStyle = null;
                }
                if (_labelStyle == null)
                {
                    _labelStyle = new GUIStyle(EditorStyles.boldLabel) { fontSize = 12, padding = new RectOffset(5, 5, 2, 2) };
                    _labelStyle.normal.textColor = Color.white;
                    _labelStyle.normal.background = _labelBackground;
                }
                return _labelStyle;
            }
        }
    }
}
#endif
