// Easy Plug Socket (EPS)
// SPDX-License-Identifier: MIT

using System.Collections.Generic;
using nadena.dev.ndmf;
using UnityEngine;

namespace DeepBlue.EasyPlugSocket.Editor
{
    /// <summary>プラグのメッシュを、変形できるシェーダーのマテリアルに差し替える。</summary>
    internal static class PlugMaterials
    {
        public static readonly int Enabled = Shader.PropertyToID("_EPS_Enabled");
        public static readonly int Length = Shader.PropertyToID("_EPS_Length");
        public static readonly int Radius = Shader.PropertyToID("_EPS_Radius");
        public static readonly int LocalScaled = Shader.PropertyToID("_EPS_LocalScaled");
        private static readonly int LegacyTps = Shader.PropertyToID("_TPSPenetratorEnabled");
        private static readonly int[] O2P = { Shader.PropertyToID("_EPS_O2P0"), Shader.PropertyToID("_EPS_O2P1"), Shader.PropertyToID("_EPS_O2P2") };
        private static readonly int[] P2O = { Shader.PropertyToID("_EPS_P2O0"), Shader.PropertyToID("_EPS_P2O1"), Shader.PropertyToID("_EPS_P2O2") };

        /// <summary>
        /// frame はプラグの根元（+Z が先端）。length と radius は frame のローカル単位。
        /// </summary>
        public static void Apply(BuildContext ctx, Renderer renderer, Transform frame, float length, float radius)
        {
            Matrix4x4 objectToPlug;
            float localScaled;
            var scale = EPSBuilder.WorldScale(frame);

            if (renderer is SkinnedMeshRenderer smr)
            {
                if (smr.sharedMesh == null) return;
                // スキンメッシュの頂点は「ルートボーンの位置と向き・尺度なし」の空間でシェーダーに渡る（Unity の仕様。実測で確認）。
                // ルートボーンをプラグの根元にすれば、その空間がそのままプラグの空間になり、アバターの大きさを変えても崩れない。
                smr.rootBone = frame;
                var worldLength = length * scale;
                smr.localBounds = new Bounds(new Vector3(0, 0, worldLength * 0.5f), Vector3.one * (worldLength * 3.4f));
                smr.updateWhenOffscreen = false;
                objectToPlug = Matrix4x4.identity;
                localScaled = 0f;
            }
            else if (renderer is MeshRenderer)
            {
                var filter = renderer.GetComponent<MeshFilter>();
                if (filter == null || filter.sharedMesh == null) return;
                objectToPlug = frame.worldToLocalMatrix * renderer.transform.localToWorldMatrix;
                localScaled = 1f;

                // 曲がったときに視界の外と判定されないよう、メッシュの範囲を広げる
                var mesh = Object.Instantiate(filter.sharedMesh);
                mesh.name = filter.sharedMesh.name + " (EPS)";
                var plugToObject = objectToPlug.inverse;
                var center = plugToObject.MultiplyPoint3x4(new Vector3(0, 0, length * 0.5f));
                var extent = plugToObject.MultiplyVector(new Vector3(0, 0, length * 1.7f)).magnitude;
                var bounds = mesh.bounds;
                bounds.Encapsulate(new Bounds(center, Vector3.one * (extent * 2f)));
                mesh.bounds = bounds;
                filter.sharedMesh = mesh;
                ctx.AssetSaver.SaveAsset(mesh);
            }
            else
            {
                return;
            }

            var inverse = objectToPlug.inverse;
            var materials = renderer.sharedMaterials;
            var cache = new Dictionary<Material, Material>();
            for (var i = 0; i < materials.Length; i++)
            {
                var source = materials[i];
                if (source == null || source.shader == null) continue;
                if (!cache.TryGetValue(source, out var patched))
                {
                    var shader = ShaderPatcher.GetPatched(source.shader, out var message);
                    if (shader == null && IsBuiltin(source.shader))
                    {
                        // Unity 組み込みのシェーダー（Standard など）はソースが無いので書き換えられない。
                        // 同梱の単純なシェーダーに差し替えて、色とテクスチャだけ引き継ぐ。
                        var simple = Shader.Find("Easy Plug Socket/Simple");
                        if (simple != null)
                        {
                            patched = new Material(simple) { name = source.name + " (EPS)" };
                            if (source.HasProperty("_MainTex"))
                            {
                                patched.SetTexture("_MainTex", source.GetTexture("_MainTex"));
                                patched.SetTextureScale("_MainTex", source.GetTextureScale("_MainTex"));
                                patched.SetTextureOffset("_MainTex", source.GetTextureOffset("_MainTex"));
                            }
                            if (source.HasProperty("_Color")) patched.SetColor("_Color", source.GetColor("_Color"));
                            SetValues(patched, length, radius, localScaled, objectToPlug, inverse);
                            ctx.AssetSaver.SaveAsset(patched);
                            cache[source] = patched;
                            materials[i] = patched;
                            Debug.Log("[EPS] 「" + source.name + "」は Unity 組み込みのシェーダー（" + source.shader.name + "）なので、同梱の単純なシェーダーに差し替えました。見た目が少し変わります。", renderer);
                            continue;
                        }
                    }
                    if (shader == null)
                    {
                        Debug.LogWarning("[EPS] 「" + source.name + "」のシェーダー（" + source.shader.name + "）は変形に対応できませんでした。"
                                         + "このマテリアルは曲がりません（Contact は動きます）。" + message, renderer);
                        cache[source] = null;
                        continue;
                    }
                    patched = new Material(source) { name = source.name + " (EPS)" };
                    patched.shader = shader;
                    patched.renderQueue = source.renderQueue;
                    // 旧方式（Poiyomi の TPS）の設定が残っていると、旧方式のライトへも曲がって二重になる。写しの側だけ止める。
                    if (patched.HasProperty(LegacyTps))
                    {
                        patched.SetFloat(LegacyTps, 0f);
                        patched.DisableKeyword("TPS_Penetrator");
                    }
                    SetValues(patched, length, radius, localScaled, objectToPlug, inverse);
                    ctx.AssetSaver.SaveAsset(patched);
                    cache[source] = patched;
                }
                if (patched != null) materials[i] = patched;
            }
            renderer.sharedMaterials = materials;
        }

        private static void SetValues(Material material, float length, float radius, float localScaled, Matrix4x4 objectToPlug, Matrix4x4 plugToObject)
        {
            material.SetFloat(Enabled, 1f);
            material.SetFloat(Length, length);
            material.SetFloat(Radius, radius);
            material.SetFloat(LocalScaled, localScaled);
            for (var r = 0; r < 3; r++)
            {
                material.SetVector(O2P[r], objectToPlug.GetRow(r));
                material.SetVector(P2O[r], plugToObject.GetRow(r));
            }
        }

        private static bool IsBuiltin(Shader shader)
        {
            var path = UnityEditor.AssetDatabase.GetAssetPath(shader);
            return string.IsNullOrEmpty(path) || path.StartsWith("Resources/") || path.StartsWith("Library/");
        }
    }
}
