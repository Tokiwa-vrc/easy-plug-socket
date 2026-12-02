// Easy Plug Socket (EPS)
// SPDX-License-Identifier: MIT

using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace DeepBlue.EasyPlugSocket.Editor
{
    /// <summary>メッシュを EPS のプラグにする。向きと長さは、メッシュの形から決める。</summary>
    internal static class EPSPlugSetup
    {
        /// <summary>選んだもの（メッシュ、またはその親）をプラグにする。すでにプラグがあれば、それを選ぶだけ。</summary>
        internal static EPSPlug MakePlug(GameObject target)
        {
            if (target == null) return null;
            var existing = target.GetComponentInChildren<EPSPlug>(true);
            if (existing != null)
            {
                Selection.activeGameObject = existing.gameObject;
                return existing;
            }

            var renderers = target.GetComponentsInChildren<Renderer>(true)
                .Where(r => r is SkinnedMeshRenderer || r is MeshRenderer).ToList();
            if (renderers.Count == 0)
            {
                EditorUtility.DisplayDialog("EPS", "選んだものの下にメッシュがありません。", "OK");
                return null;
            }
            var plug = Create(target, renderers, null, "EPS プラグ");
            if (plug != null) Selection.activeGameObject = plug.gameObject;
            return plug;
        }

        /// <summary>
        /// parent の下に「EPS Plug」を作り、renderers を曲げる対象にする。
        /// attachWorld は根元の目安（アバターに付いている側）。null のときは parent の親の位置を使う。
        /// </summary>
        internal static EPSPlug Create(GameObject parent, List<Renderer> renderers, Vector3? attachWorld, string undoName)
        {
            if (parent == null || renderers == null || renderers.Count == 0) return null;

            var attach = attachWorld ?? (parent.transform.parent != null ? parent.transform.parent.position : parent.transform.position);
            if (attachWorld == null && (attach - parent.transform.position).sqrMagnitude < 1e-8f) attach = parent.transform.position;

            var go = new GameObject("EPS Plug");
            Undo.RegisterCreatedObjectUndo(go, undoName);
            go.transform.SetParent(parent.transform, false);
            if (PlugMeasure.GuessAxis(renderers, attach, out var basePosition, out var direction))
            {
                var upHint = Mathf.Abs(Vector3.Dot(direction, Vector3.up)) > 0.9f ? Vector3.forward : Vector3.up;
                go.transform.SetPositionAndRotation(basePosition, Quaternion.LookRotation(direction, upHint));
            }
            var plug = Undo.AddComponent<EPSPlug>(go);
            plug.autoRenderers = false;
            plug.renderers = renderers;
            plug.autoSize = true;
            if (PlugMeasure.Measure(go.transform, renderers, out var length, out var radius))
            {
                plug.length = length;
                plug.radius = radius;
            }
            EditorUtility.SetDirty(plug);
            return plug;
        }
    }
}
