// Easy Plug Socket (EPS)
// SPDX-License-Identifier: MIT

using System.Collections.Generic;
using System.Linq;
using nadena.dev.modular_avatar.core;
using UnityEditor;
using UnityEngine;

namespace DeepBlue.EasyPlugSocket.Editor
{
    internal static class EPSGui
    {
        public static void Prop(SerializedObject so, string name, string label, string tooltip = null)
        {
            var p = so.FindProperty(name);
            if (p == null) return;
            EditorGUILayout.PropertyField(p, new GUIContent(label, tooltip ?? p.tooltip), true);
        }

        /// <summary>
        /// 説明文の枠。Unity は半角の空白があるとそこで先に折り返すので（「EPS」の直後で行が変わるなど）、
        /// 空白を「折り返さない空白」に替えて、枠の幅いっぱいまで使う。
        /// </summary>
        public static void Note(string text, MessageType type = MessageType.None)
        {
            EditorGUILayout.HelpBox(text.Replace(' ', '\u00A0'), type);
        }

        public static void Header(string text)
        {
            EditorGUILayout.Space();
            EditorGUILayout.LabelField(text, EditorStyles.boldLabel);
        }

        /// <summary>
        /// 見出しのロゴ。ロゴの文字は黒なので、暗いテーマでも読めるように白い帯の上に置く。
        /// </summary>
        public static void Logo()
        {
            var logo = EPSBrand.Logo;
            if (logo == null) return;
            EditorGUILayout.Space(2f);
            var rect = GUILayoutUtility.GetRect(0f, 40f, GUILayout.ExpandWidth(true));
            if (Event.current.type == EventType.Repaint)
            {
                // 角を少し丸めた白い帯
                GUI.DrawTexture(rect, Texture2D.whiteTexture, ScaleMode.StretchToFill, false, 0f, Color.white, 0f, 5f);
                const float pad = 9f;
                var height = rect.height - pad * 2f;
                var width = height * logo.width / logo.height;
                var maxWidth = rect.width - pad * 2f;
                if (width > maxWidth)
                {
                    width = maxWidth;
                    height = width * logo.height / logo.width;
                }
                var inner = new Rect(rect.x + (rect.width - width) * 0.5f, rect.y + (rect.height - height) * 0.5f, width, height);
                GUI.DrawTexture(inner, logo, ScaleMode.ScaleToFit, true);
            }
            EditorGUILayout.Space(2f);
        }

        public static bool UniformScale(Transform t, out string offender)
        {
            offender = null;
            for (var x = t; x != null; x = x.parent)
            {
                var s = x.localScale;
                var m = Mathf.Max(Mathf.Abs(s.x), Mathf.Abs(s.y), Mathf.Abs(s.z));
                if (m < 1e-6f || Mathf.Abs(s.x - s.y) / m > 0.05f || Mathf.Abs(s.x - s.z) / m > 0.05f)
                {
                    offender = x.name;
                    return false;
                }
            }
            return true;
        }
    }

    [CustomEditor(typeof(EPSSocket))]
    [CanEditMultipleObjects]
    internal class EPSSocketEditor : UnityEditor.Editor
    {
        public override void OnInspectorGUI()
        {
            serializedObject.Update();
            EPSGui.Logo();
            EPSGui.Note("ソケット（受ける側）です。このオブジェクトの位置が入口（シーンの紫の輪）です。黄緑の矢印が、プラグの入ってくる向きです（+Z が外向きなので、矢印は -Z を向きます）。", MessageType.None);

            EPSGui.Prop(serializedObject, "displayName", "メニューに出る名前", "空のときはオブジェクトの名前を使います。");
            EPSGui.Prop(serializedObject, "kind", "場所の種類", "音の種類と、形の自動判定に使います。");
            EPSGui.Prop(serializedObject, "shape", "形", "Auto：口・前穴・後穴は穴、それ以外は輪。Hole（穴）：入った先は見えなくなります。Ring（輪）：通り抜けます。");

            EPSGui.Header("メニュー");
            EPSGui.Prop(serializedObject, "addMenuToggle", "メニューでオン・オフする", "オフにすると、このソケットは常に有効になります。");
            using (new EditorGUI.DisabledScope(!serializedObject.FindProperty("addMenuToggle").boolValue))
            {
                EPSGui.Prop(serializedObject, "defaultOn", "最初からオンにする");
                if (targets.Length == 1)
                {
                    var note = DefaultOnNote((EPSSocket)target);
                    if (note != null) EPSGui.Note(note, MessageType.Warning);
                }
                EPSGui.Prop(serializedObject, "autoMode", "自動モードの対象にする", "「自動」がオンのあいだ、プラグが近づくと自動でオンになります。");
                EPSGui.Prop(serializedObject, "menuIcon", "メニューのアイコン");
            }

            EPSGui.Header("反応する相手");
            EPSGui.Prop(serializedObject, "allowOthers", "ほかの人のプラグ");
            EPSGui.Prop(serializedObject, "allowSelf", "自分のプラグ", "腰に付いたソケットは、腰に付いた自分のプラグには反応しません。");

            EPSGui.Header("深さに合わせて動かすブレンドシェイプ");
            DrawDepthBlendShapes();

            EPSGui.Header("ほかのギミックから使う名前");
            EPSGui.Prop(serializedObject, "parameterId", "パラメーターの ID", "英数字。アバターの中で重ならないようにします。");
            if (targets.Length == 1)
            {
                var socket = (EPSSocket)target;
                var name = EPSNames.GetSocketParameter(socket);
                EditorGUILayout.BeginHorizontal();
                EditorGUILayout.LabelField("パラメーター名", name);
                if (GUILayout.Button("コピー", GUILayout.Width(60))) EditorGUIUtility.systemCopyBuffer = name;
                EditorGUILayout.EndHorizontal();

                if (!EPSGui.UniformScale(socket.transform, out var offender))
                {
                    EPSGui.Note("「" + offender + "」の Scale が X・Y・Z で違っています。大きさがずれるので、同じ値にしてください。", MessageType.Warning);
                }
                if (socket.GetComponent<EPSSound>() == null)
                {
                    if (GUILayout.Button("音を付ける（EPS Sound を追加）")) Undo.AddComponent<EPSSound>(socket.gameObject);
                }
            }
            serializedObject.ApplyModifiedProperties();
        }

        /// <summary>
        /// 深さに合わせて動かすブレンドシェイプの欄。メッシュを選ぶと、そのメッシュのブレンドシェイプを一覧から選べる。
        /// 名前がメッシュに無いときや、深さの範囲がおかしいときは、その場で注意を出す（組み立てでは使われない行になるため）。
        /// </summary>
        private void DrawDepthBlendShapes()
        {
            var list = serializedObject.FindProperty("depthBlendShapes");
            if (targets.Length > 1)
            {
                EPSGui.Prop(serializedObject, "depthBlendShapes", "ブレンドシェイプ");
                return;
            }
            EPSGui.Note("プラグの先端が入口からどれだけ入ったか（メートル）に合わせて、ブレンドシェイプの値を動かします。"
                        + "例：動き始める深さ 0.02・動き終わる深さ 0.1・値 0 → 100 なら、2 cm 入ったところから動き始め、10 cm で 100 になります。"
                        + "深さは " + EPSTags.DepthRange.ToString("0.00") + " m まで測れます。ソケットがオンのあいだだけ動きます。");

            for (var i = 0; i < list.arraySize; i++)
            {
                var e = list.GetArrayElementAtIndex(i);
                using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
                {
                    EditorGUILayout.BeginHorizontal();
                    EditorGUILayout.LabelField("ブレンドシェイプ " + (i + 1), EditorStyles.boldLabel);
                    var remove = GUILayout.Button("削除", GUILayout.Width(60));
                    EditorGUILayout.EndHorizontal();
                    if (remove)
                    {
                        list.DeleteArrayElementAtIndex(i);
                        break;
                    }

                    var rendererProp = e.FindPropertyRelative("renderer");
                    EditorGUILayout.PropertyField(rendererProp, new GUIContent("メッシュ", "ブレンドシェイプを持つ Skinned Mesh Renderer（Body など）。"));
                    var mesh = (rendererProp.objectReferenceValue as SkinnedMeshRenderer)?.sharedMesh;
                    var nameProp = e.FindPropertyRelative("blendShape");
                    var name = nameProp.stringValue;
                    var label = new GUIContent("ブレンドシェイプ", "動かすブレンドシェイプ。メッシュの中から選びます。");
                    if (mesh == null)
                    {
                        using (new EditorGUI.DisabledScope(true))
                            EditorGUILayout.Popup(label, 0, new[] { new GUIContent(string.IsNullOrEmpty(name) ? "（先にメッシュを選んでください）" : name) });
                    }
                    else if (mesh.blendShapeCount == 0)
                    {
                        using (new EditorGUI.DisabledScope(true))
                            EditorGUILayout.Popup(label, 0, new[] { new GUIContent("（このメッシュにはブレンドシェイプがありません）") });
                    }
                    else
                    {
                        var names = new string[mesh.blendShapeCount];
                        for (var k = 0; k < names.Length; k++) names[k] = mesh.GetBlendShapeName(k);
                        var index = System.Array.IndexOf(names, name);
                        // 一覧の先頭は「未選択（または見つからない名前）」の行。名前の「/」は一覧で階層の区切りになるので、見た目だけ別の文字にする
                        var options = new GUIContent[names.Length + 1];
                        options[0] = new GUIContent(string.IsNullOrEmpty(name) ? "（選んでください）" : "「" + name + "」（見つかりません）");
                        for (var k = 0; k < names.Length; k++) options[k + 1] = new GUIContent(names[k].Replace('/', '\u2215'));
                        var picked = EditorGUILayout.Popup(label, index + 1, options);
                        if (picked != index + 1 && picked > 0) nameProp.stringValue = names[picked - 1];
                        if (index < 0 && !string.IsNullOrEmpty(name))
                            EPSGui.Note("「" + name + "」は、このメッシュにありません。一覧から選び直してください（このままだと、この行は使われません）。", MessageType.Warning);
                    }

                    var startProp = e.FindPropertyRelative("startDepth");
                    var endProp = e.FindPropertyRelative("endDepth");
                    EditorGUILayout.PropertyField(startProp, new GUIContent("動き始める深さ（m）", "この深さまでは「始めの値」のままです。"));
                    EditorGUILayout.PropertyField(endProp, new GUIContent("動き終わる深さ（m）", "この深さで「終わりの値」になります。"));
                    if (startProp.floatValue < 0) startProp.floatValue = 0;
                    if (endProp.floatValue < 0) endProp.floatValue = 0;
                    EditorGUILayout.PropertyField(e.FindPropertyRelative("startValue"), new GUIContent("始めの値"));
                    EditorGUILayout.PropertyField(e.FindPropertyRelative("endValue"), new GUIContent("終わりの値"));
                    if (endProp.floatValue <= startProp.floatValue)
                        EPSGui.Note("「動き終わる深さ」は、「動き始める深さ」より大きくしてください。", MessageType.Warning);
                    else if (endProp.floatValue > EPSTags.DepthRange + 0.0001f)
                        EPSGui.Note("深さは " + EPSTags.DepthRange.ToString("0.00") + " m までしか測れません。それより深い所は " + EPSTags.DepthRange.ToString("0.00") + " m として扱います。", MessageType.Info);
                }
            }

            if (GUILayout.Button("＋ ブレンドシェイプを足す"))
            {
                var i = list.arraySize;
                list.arraySize++;
                var e = list.GetArrayElementAtIndex(i);
                // 配列を伸ばすと前の行が写されるので、メッシュ以外は初期値に戻す。最初の 1 行は、アバターの「Body」を入れておく
                if (i == 0) e.FindPropertyRelative("renderer").objectReferenceValue = GuessBody((EPSSocket)target);
                e.FindPropertyRelative("blendShape").stringValue = "";
                e.FindPropertyRelative("startDepth").floatValue = 0f;
                e.FindPropertyRelative("endDepth").floatValue = 0.1f;
                e.FindPropertyRelative("startValue").floatValue = 0f;
                e.FindPropertyRelative("endValue").floatValue = 100f;
            }
        }

        /// <summary>アバターの中の、名前が「Body」でブレンドシェイプを持つメッシュ。無ければ null。</summary>
        private static SkinnedMeshRenderer GuessBody(EPSSocket socket)
        {
            var root = socket.GetComponentInParent<VRC.SDK3.Avatars.Components.VRCAvatarDescriptor>(true);
            if (root == null) return null;
            return root.GetComponentsInChildren<SkinnedMeshRenderer>(true)
                .FirstOrDefault(r => r.sharedMesh != null && r.sharedMesh.blendShapeCount > 0
                                     && string.Equals(r.gameObject.name, "Body", System.StringComparison.OrdinalIgnoreCase));
        }

        /// <summary>
        /// 「最初からオンにする」のソケットが 2 つ以上あっても、旧方式対応が最初からオンでデュアルが最初からオフなら、
        /// 読み込んだ直後に並びの先頭の 1 つだけが残る（EPS Exclusive の層）。そのときに出す注意。
        /// </summary>
        private static string DefaultOnNote(EPSSocket socket)
        {
            if (!socket.addMenuToggle || !socket.defaultOn) return null;
            var root = socket.GetComponentInParent<VRC.SDK3.Avatars.Components.VRCAvatarDescriptor>(true);
            if (root == null) return null;
            var settings = root.GetComponentInChildren<EPSSettings>(true);
            var legacyOn = settings == null || (settings.legacyAvailable && settings.legacyDefault);
            var dualOn = settings != null && settings.dualModeAvailable && settings.dualModeDefault;
            if (!legacyOn || dualOn) return null;
            var sockets = EPSNames.GetSocketParameters(root.gameObject).Select(p => p.Key).ToList();
            if (!sockets.Any(s => s.allowOthers)) return null;
            var ons = sockets.Where(s => s.addMenuToggle && s.defaultOn).ToList();
            if (ons.Count < 2) return null;
            return "「最初からオンにする」のソケットが " + ons.Count + " 個あります。旧方式対応がオンのあいだはソケットが 1 つずつしか有効にならないため、"
                   + "読み込んだときにオンになるのは「" + ons[0].MenuName + "」だけです。同時にオンにするには、EPS Settings の「デュアルモード」の「最初からオンにする」を付けてください。";
        }

        private void OnSceneGUI()
        {
            // プラグが入ってくる向きの目安を、うすい筒で描く
            var socket = (EPSSocket)target;
            var t = socket.transform;
            var scale = EPSBuilder.WorldScale(t);
            Handles.color = new Color(1f, 0.35f, 0.6f, 0.5f);
            var outward = t.forward;
            const float radius = 0.02f;
            for (var d = 0; d <= 3; d++)
            {
                Handles.DrawWireDisc(t.position + outward * (0.05f * d * scale), outward, radius * scale);
            }
            foreach (var dir in new[] { t.right, -t.right, t.up, -t.up })
            {
                Handles.DrawLine(t.position + dir * radius * scale, t.position + dir * radius * scale + outward * 0.15f * scale);
            }
            Handles.Label(t.position + outward * 0.17f * scale, "プラグはこちらから");
        }
    }

    [CustomEditor(typeof(EPSPlug))]
    internal partial class EPSPlugEditor : UnityEditor.Editor
    {
        private readonly Dictionary<Shader, string> _status = new Dictionary<Shader, string>();

        public override void OnInspectorGUI()
        {
            serializedObject.Update();
            EPSGui.Logo();
            var plug = (EPSPlug)target;
            EPSGui.Note("プラグ（差し込む側）です。このオブジェクトの位置が根元、青い線（+Z）が先端の向きです。", MessageType.None);

            EPSGui.Header("メッシュ");
            EPSGui.Prop(serializedObject, "autoRenderers", "メッシュを自動で探す", "このオブジェクトの下にあるメッシュを使います。");
            if (!serializedObject.FindProperty("autoRenderers").boolValue)
            {
                EPSGui.Prop(serializedObject, "renderers", "曲げるメッシュ");
            }

            EPSGui.Header("大きさ");
            EPSGui.Prop(serializedObject, "autoSize", "メッシュから測る");
            var renderers = PlugMeasure.FindRenderers(plug);
            if (serializedObject.FindProperty("autoSize").boolValue)
            {
                if (renderers.Count > 0 && PlugMeasure.Measure(plug.transform, renderers, out var l, out var r))
                {
                    var s = EPSBuilder.WorldScale(plug.transform);
                    EditorGUILayout.LabelField("測った長さ", (l * s * 100f).ToString("F1") + " cm");
                    EditorGUILayout.LabelField("測った太さ（直径）", (r * s * 200f).ToString("F1") + " cm");
                    if (Event.current.type == EventType.Repaint && (Mathf.Abs(plug.length - l) > 1e-5f || Mathf.Abs(plug.radius - r) > 1e-5f))
                    {
                        // 枠線の表示用に、測った値を覚えておく
                        plug.length = l;
                        plug.radius = r;
                    }
                }
                else
                {
                    EPSGui.Note("メッシュが見つからないか、先端（+Z）の側に頂点がありません。向きを確かめてください。", MessageType.Warning);
                }
            }
            else
            {
                EPSGui.Prop(serializedObject, "length", "長さ（ローカル）");
                EPSGui.Prop(serializedObject, "radius", "太さ・半径（ローカル）");
            }
            if (renderers.Count > 0 && GUILayout.Button("向きをメッシュに合わせ直す"))
            {
                var attach = plug.transform.parent != null && plug.transform.parent.parent != null
                    ? plug.transform.parent.parent.position
                    : plug.transform.position;
                if (PlugMeasure.GuessAxis(renderers, attach, out var basePosition, out var direction))
                {
                    Undo.RecordObject(plug.transform, "EPS プラグの向き");
                    var up = Mathf.Abs(Vector3.Dot(direction, Vector3.up)) > 0.9f ? Vector3.forward : Vector3.up;
                    plug.transform.SetPositionAndRotation(basePosition, Quaternion.LookRotation(direction, up));
                }
            }

            EPSGui.Header("動き");
            EPSGui.Prop(serializedObject, "deform", "ソケットに合わせて曲げる", "オフにすると Contact だけを出します（相手の音や反応は動きます）。");
            EPSGui.Prop(serializedObject, "stopPhysBones", "入っている間 PhysBone を止める", "このプラグの下にある PhysBone を止めて、真っすぐに戻します。");

            ShapesGui(plug);

            EPSGui.Header("反応する相手");
            EPSGui.Prop(serializedObject, "allowOthers", "ほかの人のソケット");
            EPSGui.Prop(serializedObject, "allowSelf", "自分のソケット", "腰に付いたプラグは、腰にある自分のソケットには反応しません。");

            if (!EPSGui.UniformScale(plug.transform, out var offender))
            {
                EPSGui.Note("「" + offender + "」の Scale が X・Y・Z で違っています。曲がり方がずれるので、同じ値にしてください。", MessageType.Warning);
            }

            EPSGui.Header("シェーダーの対応");
            if (GUILayout.Button("対応できるか確認する"))
            {
                _status.Clear();
                foreach (var renderer in renderers)
                {
                    foreach (var m in renderer.sharedMaterials)
                    {
                        if (m == null || m.shader == null || _status.ContainsKey(m.shader)) continue;
                        var patched = ShaderPatcher.GetPatched(m.shader, out var message);
                        _status[m.shader] = patched != null ? null : (string.IsNullOrEmpty(message) ? "対応できません" : message);
                    }
                }
            }
            foreach (var pair in _status)
            {
                if (pair.Value == null) EPSGui.Note(pair.Key.name + "：対応できます", MessageType.Info);
                else EPSGui.Note(pair.Key.name + "：曲げられません（Contact は動きます）。" + pair.Value, MessageType.Warning);
            }
            serializedObject.ApplyModifiedProperties();
        }
    }

    internal partial class EPSPlugEditor
    {
        private bool _shapesOpen;

        /// <summary>形の切り替えとオン・オフ（0.4.0）。ほかのギミックが使う項目なので、ふだんは畳んでおく。</summary>
        private void ShapesGui(EPSPlug plug)
        {
            var list = serializedObject.FindProperty("shapes");
            var enableName = serializedObject.FindProperty("enableParameter");
            _shapesOpen = EditorGUILayout.Foldout(_shapesOpen || list.arraySize > 0 || enableName.stringValue.Length > 0,
                "形の切り替え・オン・オフ（ほかのギミック向け）", true);
            if (!_shapesOpen) return;

            EditorGUI.indentLevel++;
            EPSGui.Note("1 本のプラグで、いくつかの形を切り替えて使うときの設定です。形を見せる・隠すのは使う側のギミックが行い、"
                        + "EPS は選ばれた形の長さと太さで、曲げる計算とソケットへ伝える大きさを切り替えます。形の一覧が空なら、上の「メッシュ」「大きさ」を使います。", MessageType.None);
            EPSGui.Prop(serializedObject, "shapeParameter", "形を選ぶパラメーター（Int）", "値が形の番号（0 から）です。パラメーターは使う側のギミックが用意します。");
            EPSGui.Prop(serializedObject, "enableParameter", "オン・オフのパラメーター（Bool）", "オフのあいだは Contact を止め、メッシュは曲がりません。空のときはいつもオンです。");

            for (var i = 0; i < list.arraySize; i++)
            {
                var e = list.GetArrayElementAtIndex(i);
                EditorGUILayout.Space(4);
                using (new EditorGUILayout.HorizontalScope())
                {
                    EditorGUILayout.LabelField("形 " + i, EditorStyles.boldLabel, GUILayout.Width(60));
                    if (GUILayout.Button("消す", GUILayout.Width(60)))
                    {
                        list.DeleteArrayElementAtIndex(i);
                        break;
                    }
                }
                EditorGUILayout.PropertyField(e.FindPropertyRelative("name"), new GUIContent("名前"));
                EditorGUILayout.PropertyField(e.FindPropertyRelative("renderers"), new GUIContent("メッシュ"), true);
                EditorGUILayout.PropertyField(e.FindPropertyRelative("autoSize"), new GUIContent("メッシュから測る"));
                var shape = i < plug.shapes.Count ? plug.shapes[i] : null;
                if (e.FindPropertyRelative("autoSize").boolValue)
                {
                    var rs = shape != null && shape.renderers != null ? shape.renderers.FindAll(r => r != null) : new List<Renderer>();
                    if (rs.Count > 0 && PlugMeasure.Measure(plug.transform, rs, out var l, out var r))
                    {
                        var sc = EPSBuilder.WorldScale(plug.transform);
                        EditorGUILayout.LabelField("測った長さ・太さ（直径）", (l * sc * 100f).ToString("F1") + " cm・" + (r * sc * 200f).ToString("F1") + " cm");
                        if (Event.current.type == EventType.Repaint && shape != null
                            && (Mathf.Abs(shape.length - l) > 1e-5f || Mathf.Abs(shape.radius - r) > 1e-5f))
                        {
                            shape.length = l;
                            shape.radius = r;
                        }
                    }
                    else
                    {
                        EPSGui.Note("メッシュが見つからないか、先端（+Z）の側に頂点がありません。", MessageType.Warning);
                    }
                }
                else
                {
                    EditorGUILayout.PropertyField(e.FindPropertyRelative("length"), new GUIContent("長さ（ローカル）"));
                    EditorGUILayout.PropertyField(e.FindPropertyRelative("radius"), new GUIContent("太さ・半径（ローカル）"));
                }
            }
            if (GUILayout.Button("形を足す"))
            {
                list.arraySize++;
                var e = list.GetArrayElementAtIndex(list.arraySize - 1);
                e.FindPropertyRelative("name").stringValue = "";
                e.FindPropertyRelative("renderers").arraySize = 0;
                e.FindPropertyRelative("autoSize").boolValue = true;
            }
            if (list.arraySize > 1 && serializedObject.FindProperty("shapeParameter").stringValue.Trim().Length == 0)
            {
                EPSGui.Note("形を選ぶパラメーターが空なので、いつも最初の形を使います。", MessageType.Warning);
            }
            EditorGUI.indentLevel--;
        }
    }

    [CustomEditor(typeof(EPSSound))]
    internal class EPSSoundEditor : UnityEditor.Editor
    {
        public override void OnInspectorGUI()
        {
            serializedObject.Update();
            EPSGui.Logo();
            var sound = (EPSSound)target;
            var socket = sound.GetComponent<EPSSocket>();
            EPSGui.Note("ソケットに音を付けます。入れる動き・抜く動きが始まるたびに、そのときの強さに合った音を 1 つ鳴らします。"
                                    + "速い動きで奥まで入って止まると「当たった音」、完全に抜けると「抜けた音」が鳴ります。", MessageType.None);

            EPSGui.Prop(serializedObject, "soundSet", "音のセット", "空のときは、場所の種類に合った同梱のセットを使います。");
            var set = sound.soundSet != null ? sound.soundSet : (socket != null ? EPSBuilder.DefaultSoundSet(socket.kind) : null);
            if (set == null)
            {
                EPSGui.Note("音のセットが見つかりません。", MessageType.Warning);
            }
            else
            {
                var count = set.ClipCount;
                EditorGUILayout.LabelField("使うセット", set.name + "（音声 " + count + " 個）");
                if (count == 0)
                {
                    EPSGui.Note("このセットには音声ファイルが入っていません。入れるまで音は鳴りません。", MessageType.Warning);
                }
                if (GUILayout.Button("セットを開く")) Selection.activeObject = set;
            }

            EPSGui.Header("鳴り方");
            EPSGui.Prop(serializedObject, "volume", "音量");
            EPSGui.Prop(serializedObject, "maxDistance", "聞こえる距離（m）");

            EPSGui.Header("強さの段");
            EPSGui.Note("プラグが半分より浅いあいだは「浅め」。半分以上入っているときは、動きの速さで「普通目」→「やや激し目」→「かなり激し目」になります。", MessageType.None);
            EPSGui.Prop(serializedObject, "fastThreshold", "「やや激し目」になる速さ（m/s）");
            EPSGui.Prop(serializedObject, "hardThreshold", "「かなり激し目」になる速さ（m/s）");

            EPSGui.Header("当たった音");
            EPSGui.Prop(serializedObject, "hitOnlyWhenDeep", "半分以上入っているときだけ鳴らす", "当たった音は、「やや激し目」以上の速さで入れて止まったときに鳴ります。");

            EPSGui.Header("手で触れたときの音");
            EPSGui.Note("手（自分の手・ほかの人の手）で入口に触れるたび、触れたまま動かすたびに、「浅め」の音を 1 つ鳴らします。"
                                    + "ソケットがオフでも、メニューの「音」がオンなら鳴ります。プラグが入口を通っているあいだは鳴りません。", MessageType.None);
            EPSGui.Prop(serializedObject, "handTouch", "手で触れたとき", "「自動」は、場所の種類が前穴のソケットだけ鳴らします。");
            if (socket != null)
            {
                EditorGUILayout.LabelField("このソケットでは", sound.ResolveHandTouch(socket.kind) ? "鳴らす" : "鳴らさない");
            }
            EPSGui.Prop(serializedObject, "touchRadius", "触れたとみなす広さ（m）", "入口からの半径です。");

            EPSGui.Header("判定");
            EPSGui.Prop(serializedObject, "detectRadius", "入口の判定の広さ（m）", "小さいほど、まわりに Contact が多くても安定します。大きいほど、ずれた差し込みも拾います。");
            serializedObject.ApplyModifiedProperties();
        }
    }

    [CustomEditor(typeof(EPSSoundSet))]
    internal class EPSSoundSetEditor : UnityEditor.Editor
    {
        public override void OnInspectorGUI()
        {
            serializedObject.Update();
            EPSGui.Logo();
            EPSGui.Note("強さの段ごとに音声ファイルを並べます。同じ枠の中から、毎回ちがう 1 つが選ばれます。"
                                    + "空の段は、近い段の音で埋められます。全部が空のセットは鳴りません。", MessageType.None);

            EPSGui.Header("浅め（プラグが半分より浅いあいだ）");
            EPSGui.Prop(serializedObject, "shallowIn", "入れる動きの音");
            EPSGui.Prop(serializedObject, "shallowOut", "抜く動きの音");

            EPSGui.Header("普通目（半分以上入っていて、ゆっくり）");
            EPSGui.Prop(serializedObject, "normalIn", "入れる動きの音");
            EPSGui.Prop(serializedObject, "normalOut", "抜く動きの音");

            EPSGui.Header("やや激し目（速い）");
            EPSGui.Prop(serializedObject, "fastIn", "入れる動きの音");
            EPSGui.Prop(serializedObject, "fastOut", "抜く動きの音");

            EPSGui.Header("かなり激し目（とても速い）");
            EPSGui.Prop(serializedObject, "hardIn", "入れる動きの音");
            EPSGui.Prop(serializedObject, "hardOut", "抜く動きの音");

            EPSGui.Header("そのほか");
            EPSGui.Prop(serializedObject, "hit", "当たった音（速い動きで奥まで入って止まったとき）");
            EPSGui.Prop(serializedObject, "exit", "抜けた音（完全に抜けたとき）");
            serializedObject.ApplyModifiedProperties();
        }
    }

    [CustomEditor(typeof(EPSSettings))]
    internal class EPSSettingsEditor : UnityEditor.Editor
    {
        public override void OnInspectorGUI()
        {
            serializedObject.Update();
            EPSGui.Logo();
            EPSGui.Note("アバター全体の設定です。アバターの中に 1 つだけ置きます。", MessageType.None);

            EPSGui.Header("メニュー");
            EPSGui.Prop(serializedObject, "menuName", "メニューの名前");
            EPSGui.Prop(serializedObject, "menuIcon", "メニューのアイコン", "空のときは、同梱の EPS のアイコンを使います。");
            EPSGui.Prop(serializedObject, "installTarget", "メニューを足す先", "空のときは、メニューの一番上に足します。");
            EPSGui.Prop(serializedObject, "saveState", "メニューの状態を保存する", "ソケット・自動・デュアル・旧方式対応のオン・オフを保存します。音は「音」の欄で決めます。");
            if (serializedObject.FindProperty("saveState").boolValue)
                EPSGui.Note("保存がオンのあいだは、VRChat が前回の状態を使います。「最初からオンにする」が効くのは、そのアバターを初めて使うときと、アバターをリセットしたときです。", MessageType.Info);

            EPSGui.Header("自動モード");
            EPSGui.Prop(serializedObject, "autoModeAvailable", "メニューに「自動」を足す", "オンのあいだ、プラグが近づいたソケットが自動で有効になります。");
            using (new EditorGUI.DisabledScope(!serializedObject.FindProperty("autoModeAvailable").boolValue))
            {
                EPSGui.Prop(serializedObject, "autoModeDefault", "最初からオンにする");
            }

            EPSGui.Header("デュアルモード");
            EPSGui.Prop(serializedObject, "dualModeAvailable", "メニューに「デュアル」を足す", "オンのあいだ、複数のプラグをそれぞれ別のソケットに同時に入れられます（自動・旧方式対応がオンでも）。");
            using (new EditorGUI.DisabledScope(!serializedObject.FindProperty("dualModeAvailable").boolValue))
            {
                EPSGui.Prop(serializedObject, "dualModeDefault", "最初からオンにする");
            }

            EPSGui.Header("旧方式（SPS1/2・TPS・DPS）への対応");
            EPSGui.Prop(serializedObject, "legacyAvailable", "ライトを付ける", "旧方式のプラグは、ソケットの位置をライトで受け取ります。");
            using (new EditorGUI.DisabledScope(!serializedObject.FindProperty("legacyAvailable").boolValue))
            {
                EPSGui.Prop(serializedObject, "legacyDefault", "最初からオンにする");
            }
            if (serializedObject.FindProperty("legacyAvailable").boolValue)
            {
                EPSGui.Note("ライトが付くので、アバターの Performance Rank が下がります。旧方式がオンのあいだは、ソケットは 1 つずつ有効になります（デュアルがオンのときを除く）。", MessageType.Info);
            }

            var settings = (EPSSettings)target;
            var root = settings.GetComponentInParent<VRC.SDK3.Avatars.Components.VRCAvatarDescriptor>();

            EPSGui.Header("音");
            EPSGui.Prop(serializedObject, "soundDefault", "最初からオンにする");
            EPSGui.Prop(serializedObject, "soundSaved", "オン・オフを保存する", "アバターを替えても、前のオン・オフのままになります。");
            if (serializedObject.FindProperty("soundSaved").boolValue)
                EPSGui.Note("保存がオンのあいだは、VRChat が前回のオン・オフを使います。「最初からオンにする」が効くのは、そのアバターを初めて使うときと、アバターをリセットしたときです。", MessageType.Info);
            if (root != null && root.GetComponentsInChildren<EPSSound>(true).Length == 0)
                EPSGui.Note("水音（EPS Sound）を付けたソケットがあるときだけ、メニューに「音」が出ます。", MessageType.None);
            EditorGUILayout.Space();
            if (root != null)
            {
                var count = root.GetComponentsInChildren<EPSSettings>(true).Length;
                if (count > 1) EPSGui.Note("EPS Settings がアバターの中に " + count + " 個あります。1 つにしてください。", MessageType.Warning);
            }
            if (GUILayout.Button("セットアップ画面を開く")) EPSSetupWindow.Open();
            serializedObject.ApplyModifiedProperties();
        }
    }
}
