// Easy Plug Socket (EPS)
// SPDX-License-Identifier: MIT

using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace DeepBlue.EasyPlugSocket.Editor
{
    /// <summary>プラグのメッシュを探し、長さと太さを測る。</summary>
    internal static class PlugMeasure
    {
        public static List<Renderer> FindRenderers(EPSPlug plug)
        {
            if (!plug.autoRenderers)
            {
                return plug.renderers.Where(r => r != null && (r is SkinnedMeshRenderer || r is MeshRenderer)).Distinct().ToList();
            }

            var list = plug.GetComponentsInChildren<Renderer>(true)
                .Where(r => r is SkinnedMeshRenderer || r is MeshRenderer)
                .ToList();
            if (list.Count > 0) return list;

            // このオブジェクトがボーンの側にあるとき：その下のボーンを使っているメッシュを探す
            var root = plug.transform.root;
            foreach (var smr in root.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                if (smr.bones.Any(b => b != null && b.IsChildOf(plug.transform))) list.Add(smr);
            }
            return list;
        }

        /// <summary>frame のローカル座標（+Z が先端）での頂点を集める。</summary>
        public static List<Vector3> CollectVertices(Transform frame, IEnumerable<Renderer> renderers)
        {
            var result = new List<Vector3>();
            var worldToFrame = frame.worldToLocalMatrix;
            foreach (var renderer in renderers)
            {
                if (renderer == null) continue;
                Mesh mesh = null;
                var temporary = false;
                if (renderer is SkinnedMeshRenderer smr)
                {
                    if (smr.sharedMesh == null) continue;
                    mesh = new Mesh();
                    smr.BakeMesh(mesh, true);
                    temporary = true;
                }
                else if (renderer is MeshRenderer)
                {
                    var filter = renderer.GetComponent<MeshFilter>();
                    if (filter == null || filter.sharedMesh == null) continue;
                    mesh = filter.sharedMesh;
                }
                if (mesh == null) continue;

                var toFrame = worldToFrame * renderer.transform.localToWorldMatrix;
                var vertices = mesh.vertices;
                for (var i = 0; i < vertices.Length; i++) result.Add(toFrame.MultiplyPoint3x4(vertices[i]));
                if (temporary) Object.DestroyImmediate(mesh);
            }
            return result;
        }

        /// <summary>長さ（+Z 方向の最大）と太さ（中ほどの半径）を測る。単位は frame のローカル。</summary>
        public static bool Measure(Transform frame, IEnumerable<Renderer> renderers, out float length, out float radius)
        {
            length = 0f;
            radius = 0f;
            var vertices = CollectVertices(frame, renderers);
            if (vertices.Count == 0) return false;

            foreach (var v in vertices) length = Mathf.Max(length, v.z);
            if (length <= 1e-5f) return false;

            var radial = new List<float>();
            foreach (var v in vertices)
            {
                if (v.z < length * 0.25f || v.z > length * 0.75f) continue;
                radial.Add(Mathf.Sqrt(v.x * v.x + v.y * v.y));
            }
            if (radial.Count == 0)
            {
                foreach (var v in vertices)
                {
                    if (v.z > 0) radial.Add(Mathf.Sqrt(v.x * v.x + v.y * v.y));
                }
            }
            if (radial.Count == 0) return false;
            radial.Sort();
            radius = radial[Mathf.Clamp(Mathf.RoundToInt(radial.Count * 0.9f), 0, radial.Count - 1)];
            radius = Mathf.Clamp(radius, length * 0.02f, length);
            return true;
        }

        /// <summary>
        /// メッシュの一番長い向きを調べて、プラグの向き（根元の位置と、先端への向き）を推定する。
        /// attach は「根元はこちら側」の目安になる点（親の位置など）。
        /// </summary>
        public static bool GuessAxis(IEnumerable<Renderer> renderers, Vector3 attachWorld, out Vector3 baseWorld, out Vector3 tipDirectionWorld)
        {
            baseWorld = Vector3.zero;
            tipDirectionWorld = Vector3.forward;
            var points = new List<Vector3>();
            foreach (var renderer in renderers)
            {
                if (renderer == null) continue;
                Mesh mesh = null;
                var temporary = false;
                if (renderer is SkinnedMeshRenderer smr && smr.sharedMesh != null)
                {
                    mesh = new Mesh();
                    smr.BakeMesh(mesh, true);
                    temporary = true;
                }
                else if (renderer is MeshRenderer)
                {
                    var filter = renderer.GetComponent<MeshFilter>();
                    if (filter != null) mesh = filter.sharedMesh;
                }
                if (mesh == null) continue;
                var m = renderer.transform.localToWorldMatrix;
                foreach (var v in mesh.vertices) points.Add(m.MultiplyPoint3x4(v));
                if (temporary) Object.DestroyImmediate(mesh);
            }
            if (points.Count < 3) return false;

            // 共分散行列の最大の固有ベクトル（べき乗法）
            var mean = Vector3.zero;
            foreach (var p in points) mean += p;
            mean /= points.Count;
            float xx = 0, xy = 0, xz = 0, yy = 0, yz = 0, zz = 0;
            foreach (var p in points)
            {
                var d = p - mean;
                xx += d.x * d.x; xy += d.x * d.y; xz += d.x * d.z;
                yy += d.y * d.y; yz += d.y * d.z; zz += d.z * d.z;
            }
            var axis = new Vector3(1, 1, 1).normalized;
            for (var i = 0; i < 64; i++)
            {
                var next = new Vector3(
                    xx * axis.x + xy * axis.y + xz * axis.z,
                    xy * axis.x + yy * axis.y + yz * axis.z,
                    xz * axis.x + yz * axis.y + zz * axis.z);
                if (next.sqrMagnitude < 1e-20f) break;
                axis = next.normalized;
            }

            float min = float.MaxValue, max = float.MinValue;
            foreach (var p in points)
            {
                var t = Vector3.Dot(p - mean, axis);
                min = Mathf.Min(min, t);
                max = Mathf.Max(max, t);
            }
            var endA = mean + axis * min;
            var endB = mean + axis * max;
            // 目安の点に近い側を根元にする
            if ((endA - attachWorld).sqrMagnitude <= (endB - attachWorld).sqrMagnitude)
            {
                baseWorld = endA;
                tipDirectionWorld = axis;
            }
            else
            {
                baseWorld = endB;
                tipDirectionWorld = -axis;
            }
            return true;
        }
    }
}
