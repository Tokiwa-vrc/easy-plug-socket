// Easy Plug Socket (EPS)
// SPDX-License-Identifier: MIT

using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace DeepBlue.EasyPlugSocket.Editor
{
    /// <summary>
    /// 変換の画面。アバターや小道具を入れると、中にある SPS（VRCFury）と旧方式（DPS・TPS）の部品を一覧にする。
    /// チェックの付いたものを EPS に置き換え、元の部品は無効にする。
    /// </summary>
    internal class EPSConvertWindow : EditorWindow
    {
        private readonly List<GameObject> _targets = new List<GameObject>();
        private List<ConvertItem> _items = new List<ConvertItem>();
        private readonly HashSet<int> _unchecked = new HashSet<int>();
        private List<string> _results = new List<string>();
        private string _summary = "";
        private string _dropMessage = "";
        private Vector2 _scroll;
        private bool _dirty = true;
        private GUIStyle _dropStyle;

        [MenuItem("Tools/Easy Plug Socket/SPS・旧方式を EPS に変換", priority = 0)]
        public static void Open()
        {
            var window = GetWindow<EPSConvertWindow>("EPS に変換");
            window.minSize = new Vector2(400, 480);
            if (window._targets.Count == 0) window.AddTargets(Selection.gameObjects);
            window.Show();
        }

        private void OnHierarchyChange()
        {
            _dirty = true;
            Repaint();
        }

        private void OnSelectionChange()
        {
            Repaint();
        }

        /// <summary>シーンに置いてあるオブジェクトだけを受け取る。プレハブのファイルそのものは書き換えない。</summary>
        private void AddTargets(IEnumerable<Object> objects)
        {
            _dropMessage = "";
            foreach (var o in objects)
            {
                var go = o as GameObject;
                if (go == null && o is Component c) go = c.gameObject;
                if (go == null) continue;
                if (EditorUtility.IsPersistent(go))
                {
                    _dropMessage = "「" + go.name + "」はプレハブのファイルです。シーン（ヒエラルキー）に置いたものを入れてください。";
                    continue;
                }
                if (!_targets.Contains(go)) _targets.Add(go);
            }
            _dirty = true;
        }

        private void Rescan()
        {
            _targets.RemoveAll(t => t == null);
            _items = EPSConverter.Scan(_targets);
            foreach (var item in _items) item.selected = !_unchecked.Contains(item.Key);
            _dirty = false;
        }

        private void OnGUI()
        {
            if (_dirty) Rescan();

            _scroll = EditorGUILayout.BeginScrollView(_scroll);
            EPSGui.Logo();
            EPSGui.Note("アバターや小道具に入っている SPS（VRCFury）と旧方式（DPS・TPS）の部品を、EPS に置き換えます。", MessageType.None);

            // ---- ① 変換するもの ----
            EPSGui.Header("① 変換するもの");
            DrawDropArea();
            for (var i = 0; i < _targets.Count; i++)
            {
                EditorGUILayout.BeginHorizontal();
                using (new EditorGUI.DisabledScope(true))
                {
                    EditorGUILayout.ObjectField(_targets[i], typeof(GameObject), true);
                }
                if (GUILayout.Button("外す", GUILayout.Width(50)))
                {
                    _targets.RemoveAt(i);
                    _dirty = true;
                    GUIUtility.ExitGUI();
                }
                EditorGUILayout.EndHorizontal();
            }
            using (new EditorGUI.DisabledScope(Selection.gameObjects.Length == 0))
            {
                if (GUILayout.Button("ヒエラルキーで選んでいるものを追加")) AddTargets(Selection.gameObjects);
            }
            if (!string.IsNullOrEmpty(_dropMessage)) EPSGui.Note(_dropMessage, MessageType.Warning);

            if (_targets.Count == 0)
            {
                EPSGui.Note("アバターや小道具を、上の枠にドラッグ＆ドロップしてください。", MessageType.Info);
                DrawResults();
                EditorGUILayout.EndScrollView();
                return;
            }

            // ---- ② 見つかった部品 ----
            EPSGui.Header("② 見つかった部品");
            if (_items.Count == 0)
            {
                EPSGui.Note("変換できる部品（SPS Plug・SPS Socket、旧方式の穴・プラグ）は見つかりませんでした。", MessageType.Info);
            }
            else
            {
                EditorGUILayout.LabelField("チェックを外したものは変換しません。", EditorStyles.miniLabel);
                foreach (var item in _items)
                {
                    EditorGUILayout.BeginVertical("box");
                    EditorGUILayout.BeginHorizontal();
                    var on = EditorGUILayout.ToggleLeft(item.name, item.selected, EditorStyles.boldLabel);
                    if (on != item.selected)
                    {
                        item.selected = on;
                        if (on) _unchecked.Remove(item.Key);
                        else _unchecked.Add(item.Key);
                    }
                    GUILayout.Label(item.KindLabel, EditorStyles.miniButton, GUILayout.Width(96));
                    if (GUILayout.Button("選ぶ", GUILayout.Width(44)) && item.owner != null)
                    {
                        Selection.activeGameObject = item.owner;
                        EditorGUIUtility.PingObject(item.owner);
                    }
                    EditorGUILayout.EndHorizontal();
                    var path = PathOf(item);
                    EditorGUILayout.LabelField(new GUIContent(path, path), EditorStyles.miniLabel);
                    if (!string.IsNullOrEmpty(item.detail)) EditorGUILayout.LabelField("手がかり：" + item.detail, EditorStyles.miniLabel);
                    EditorGUILayout.EndVertical();
                }
                EditorGUILayout.BeginHorizontal();
                if (GUILayout.Button("すべて選ぶ")) SetAll(true);
                if (GUILayout.Button("すべて外す")) SetAll(false);
                EditorGUILayout.EndHorizontal();
            }

            EditorGUILayout.Space();
            EPSGui.Note("変換した元の部品（VRCFury の SPS、旧方式のライトや Contact）は、二重に動かないように無効にします。"
                                    + "消さずに「" + EPSConverter.BackupName + "」という非表示のオブジェクトへ移すので、アップロードには入りません。"
                                    + "変換の直後なら、元に戻す（Ctrl+Z／Cmd+Z）で戻せます。", MessageType.None);

            var count = _items.Count(i => i.selected);
            using (new EditorGUI.DisabledScope(count == 0))
            {
                if (GUILayout.Button("EPS に変換する（" + count + " 個）", GUILayout.Height(30)))
                {
                    var selected = _items.Where(i => i.selected).ToList();
                    _results = EPSConverter.Convert(selected);
                    _summary = Summary(selected);
                    foreach (var n in _results) Debug.Log("[EPS] " + n);
                    _dirty = true;
                    SceneView.RepaintAll();
                }
            }

            DrawResults();
            EditorGUILayout.EndScrollView();
        }

        private void DrawDropArea()
        {
            var rect = GUILayoutUtility.GetRect(0, 44, GUILayout.ExpandWidth(true));
            if (_dropStyle == null) _dropStyle = new GUIStyle(EditorStyles.helpBox) { alignment = TextAnchor.MiddleCenter, fontSize = 12 };
            GUI.Box(rect, "ここにアバター・小道具をドラッグ＆ドロップ（複数可）", _dropStyle);
            var e = Event.current;
            if (!rect.Contains(e.mousePosition)) return;
            if (e.type == EventType.DragUpdated)
            {
                DragAndDrop.visualMode = DragAndDropVisualMode.Copy;
                e.Use();
            }
            else if (e.type == EventType.DragPerform)
            {
                DragAndDrop.AcceptDrag();
                AddTargets(DragAndDrop.objectReferences);
                e.Use();
            }
        }

        private void DrawResults()
        {
            if (string.IsNullOrEmpty(_summary)) return;
            EditorGUILayout.Space();
            EPSGui.Note(_summary, MessageType.Info);
            foreach (var n in _results) EPSGui.Note(n, MessageType.Warning);
        }

        private static string Summary(List<ConvertItem> converted)
        {
            var parts = new List<string>();
            foreach (ConvertKind kind in System.Enum.GetValues(typeof(ConvertKind)))
            {
                var n = converted.Count(i => i.kind == kind);
                if (n > 0) parts.Add(converted.First(i => i.kind == kind).KindLabel + " " + n + " 個");
            }
            return "EPS に変換しました：" + string.Join("、", parts) + "。";
        }

        private void SetAll(bool on)
        {
            foreach (var item in _items)
            {
                item.selected = on;
                if (on) _unchecked.Remove(item.Key);
                else _unchecked.Add(item.Key);
            }
        }

        /// <summary>入れた対象から見た場所（どの対象の下にも無いときは、根元からの場所）。</summary>
        private string PathOf(ConvertItem item)
        {
            if (item.owner == null) return "";
            var t = item.owner.transform;
            var root = _targets.Where(x => x != null && t.IsChildOf(x.transform)).Select(x => x.transform).FirstOrDefault();
            if (root == null || root == t) return t.name;
            return root.name + "/" + AnimationUtility.CalculateTransformPath(t, root);
        }
    }
}
