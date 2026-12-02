// Easy Plug Socket (EPS)
// SPDX-License-Identifier: MIT

using System;
using UnityEditor;
using UnityEngine;

namespace DeepBlue.EasyPlugSocket.Editor
{
    /// <summary>
    /// シーンに映るアイコン。背景なしの薄い絵を、EPS が自分で描く。
    /// Unity は部品のアイコン（白い板つき）をシーンにもそのまま描くので、そちらは出さないようにする。
    /// Inspector や Project 画面に出る部品のアイコンは変えない。
    /// </summary>
    internal static class EPSSceneIcons
    {
        // Unity がシーンに描くアイコンを止める部品。
        private static readonly Type[] Types = { typeof(EPSSocket), typeof(EPSPlug), typeof(EPSSound), typeof(EPSSettings) };
        private static readonly bool[] Done = new bool[4];

        private static bool _allDone;
        private static bool _scheduled;
        private static double _nextTry;

        [DrawGizmo(GizmoType.Selected | GizmoType.NonSelected | GizmoType.Pickable)]
        private static void DrawSocket(EPSSocket c, GizmoType type) { Draw(c.transform); }

        [DrawGizmo(GizmoType.Selected | GizmoType.NonSelected | GizmoType.Pickable)]
        private static void DrawPlug(EPSPlug c, GizmoType type) { Draw(c.transform); }

        [DrawGizmo(GizmoType.Selected | GizmoType.NonSelected | GizmoType.Pickable)]
        private static void DrawSettings(EPSSettings c, GizmoType type) { Draw(c.transform); }

        // EPS Sound は必ず EPS Socket と同じオブジェクトにあるので、描かない（重ねると濃くなる）。

        private static void Draw(Transform t)
        {
            if (!_allDone) ScheduleHide();
            // 薄さは画像に入っている（ここで色を掛けても、不透明度は変わらない）。大きさは Unity の「3D Icons」の設定に従う。
            Gizmos.DrawIcon(t.position, EPSBrand.SceneIconPath, true);
        }

        // 描いている最中に設定を変えないよう、あとで行う。
        // EditorApplication.delayCall は、Unity の窓が手前に無いあいだ呼ばれないことがあるので、update を使う。
        private static void ScheduleHide()
        {
            if (_scheduled || EditorApplication.timeSinceStartup < _nextTry) return;
            _scheduled = true;
            EditorApplication.update += HideBuiltInIcons;
        }

        // Unity がシーンに描く部品のアイコン（Gizmos メニューの一覧にあるアイコンのオン・オフ）をオフにする。
        // 一覧は、シーンを一度描いたあとでないと出来ていないことがあるので、出来るまで間をあけてやり直す。
        private static void HideBuiltInIcons()
        {
            EditorApplication.update -= HideBuiltInIcons;
            _scheduled = false;
            _nextTry = EditorApplication.timeSinceStartup + 1.0;
            var all = true;
            for (var i = 0; i < Types.Length; i++)
            {
                if (Done[i]) continue;
                if (!GizmoUtility.TryGetGizmoInfo(Types[i], out var info)) { all = false; continue; }
                if (info.hasIcon && info.iconEnabled) GizmoUtility.SetIconEnabled(Types[i], false);
                Done[i] = true;
            }
            _allDone = all;
            if (all) SceneView.RepaintAll();
        }
    }
}
