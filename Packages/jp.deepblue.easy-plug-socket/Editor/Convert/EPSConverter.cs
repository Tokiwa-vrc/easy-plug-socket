// Easy Plug Socket (EPS)
// SPDX-License-Identifier: MIT

using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;
using VRC.Dynamics;
using VRC.SDK3.Dynamics.Contact.Components;

namespace DeepBlue.EasyPlugSocket.Editor
{
    /// <summary>変換できる部品の種類。</summary>
    internal enum ConvertKind
    {
        SpsSocket,
        SpsPlug,
        LegacySocket,
        LegacyPlug,
    }

    /// <summary>変換の画面の一覧に出す 1 行分。</summary>
    internal class ConvertItem
    {
        public ConvertKind kind;
        public bool selected = true;
        /// <summary>一覧で「選ぶ」を押したときに選ばれるオブジェクト。</summary>
        public GameObject owner;
        public string name;
        /// <summary>一覧に小さく出す説明（見つけた手がかり）。</summary>
        public string detail = "";

        // SPS（VRCFury）
        public Component sps;

        // 旧方式の穴（ライト 2 個の組）
        public Light rootLight;
        public Light normalLight;
        public bool ring;

        // 旧方式のプラグ
        public List<Renderer> renderers = new List<Renderer>();
        public Light tipLight;
        public bool dpsShader;
        public bool missingShader;

        /// <summary>変換のあとで無効にする、元の部品（ライト・Contact）。</summary>
        public List<Component> leftovers = new List<Component>();

        public string KindLabel
        {
            get
            {
                switch (kind)
                {
                    case ConvertKind.SpsSocket: return "SPS ソケット";
                    case ConvertKind.SpsPlug: return "SPS プラグ";
                    case ConvertKind.LegacySocket: return "旧方式の穴";
                    default: return "旧方式のプラグ";
                }
            }
        }

        /// <summary>画面を描き直しても同じ行だと分かるための目印。</summary>
        public int Key
        {
            get
            {
                if (sps != null) return sps.GetInstanceID();
                if (rootLight != null) return rootLight.GetInstanceID();
                if (renderers.Count > 0 && renderers[0] != null) return renderers[0].GetInstanceID();
                return owner != null ? owner.GetInstanceID() : 0;
            }
        }
    }

    /// <summary>
    /// アバターや小道具に入っている SPS（VRCFury）と旧方式（DPS・TPS）の部品を見つけて、EPS の部品に置き換える。
    ///
    /// VRCFury のコードには触れない。シーンにある部品の保存された値を読むだけ。VRCFury が入っていないプロジェクトでも、
    /// 旧方式の変換は使える。
    ///
    /// 元の部品は消さずに「無効」にする。VRCFury は、チェックを外しただけ（enabled = false）の部品も処理するので、
    /// 無効にするときは「非表示・タグ EditorOnly のオブジェクト」に入れる。EditorOnly のオブジェクトは、
    /// アップロードの前処理の最初（NDMF）で取り除かれ、VRCFury にも VRChat にも届かない。
    /// </summary>
    internal static class EPSConverter
    {
        private const string SocketType = "VF.Component.VRCFuryHapticSocket";
        private const string PlugType = "VF.Component.VRCFuryHapticPlug";
        internal const string BackupName = "EPS に変換する前の部品（無効）";
        private const string UndoName = "EPS に変換";

        private static Type Find(string fullName)
        {
            foreach (var assembly in AppDomain.CurrentDomain.GetAssemblies())
            {
                var t = assembly.GetType(fullName, false);
                if (t != null) return t;
            }
            return null;
        }

        internal static bool VrcFuryInstalled => Find(SocketType) != null || Find(PlugType) != null;

        /// <summary>このオブジェクト（または親）が EditorOnly なら、アップロードには入らない。変換の対象にもしない。</summary>
        private static bool IsEditorOnly(Transform t)
        {
            for (; t != null; t = t.parent)
            {
                if (t.CompareTag("EditorOnly")) return true;
            }
            return false;
        }

        // ------------------------------------------------------------------
        // 旧方式の取り決め（DPS・TPS）：ライトの Range の小数第 2 位で種類を表す
        //   1 = 穴の入口、2 = 輪の入口、5 = 入口の前方の目印、9 = プラグの先端
        // ------------------------------------------------------------------
        internal static int LightCode(Light light)
        {
            if (light == null || light.type != LightType.Point) return 0;
            var hundred = light.range * 100f;
            if (hundred < 1f || hundred >= 100f) return 0;
            var rounded = Mathf.Round(hundred);
            if (Mathf.Abs(hundred - rounded) > 0.06f) return 0;
            var code = (int)rounded % 10;
            return code == 1 || code == 2 || code == 5 || code == 9 ? code : 0;
        }

        private static bool HasTag(ContactBase contact, params string[] tags)
        {
            return contact != null && contact.collisionTags != null && contact.collisionTags.Any(t => t != null && tags.Contains(t));
        }

        /// <summary>旧方式のプラグ用のシェーダーが、自分でライトへ曲がる設定になっているか。</summary>
        internal static bool IsLegacyPlugMaterial(Material material, out bool dps)
        {
            dps = false;
            if (material == null || material.shader == null) return false;
            // Poiyomi の TPS
            if (material.HasProperty("_TPSPenetratorEnabled") && material.GetFloat("_TPSPenetratorEnabled") > 0.5f) return true;
            // DPS（シェーダーの名前と、DPS のプラグだけが持つ項目で見分ける）
            var name = material.shader.name.ToLowerInvariant();
            if (name.Contains("orifice")) return false;
            if (name.Contains("penetrator") || (material.HasProperty("_ReCurvature") && material.HasProperty("_EntranceStiffness")))
            {
                dps = true;
                return true;
            }
            return false;
        }

        // ------------------------------------------------------------------
        // 探す
        // ------------------------------------------------------------------
        internal static List<ConvertItem> Scan(IEnumerable<GameObject> roots)
        {
            var items = new List<ConvertItem>();
            var rootList = roots.Where(r => r != null).Distinct().ToList();
            // 入れ子になっている対象（アバターと、その中の小道具の両方が入っているとき）は、外側だけを見る
            rootList = rootList.Where(r => !rootList.Any(o => o != r && r.transform.IsChildOf(o.transform))).ToList();

            var socketType = Find(SocketType);
            var plugType = Find(PlugType);
            var spsPlugs = new List<Component>();

            foreach (var root in rootList)
            {
                // ---- SPS（VRCFury）----
                if (socketType != null)
                {
                    foreach (var c in root.GetComponentsInChildren(socketType, true))
                    {
                        if (c == null || IsEditorOnly(c.transform)) continue;
                        var given = Str(new SerializedObject(c), "name");
                        items.Add(new ConvertItem
                        {
                            kind = ConvertKind.SpsSocket,
                            sps = c,
                            owner = c.gameObject,
                            name = string.IsNullOrWhiteSpace(given) ? c.gameObject.name : given,
                        });
                    }
                }
                if (plugType != null)
                {
                    foreach (var c in root.GetComponentsInChildren(plugType, true))
                    {
                        if (c == null || IsEditorOnly(c.transform)) continue;
                        spsPlugs.Add(c);
                        var given = Str(new SerializedObject(c), "name");
                        items.Add(new ConvertItem
                        {
                            kind = ConvertKind.SpsPlug,
                            sps = c,
                            owner = c.gameObject,
                            name = string.IsNullOrWhiteSpace(given) ? c.gameObject.name : given,
                        });
                    }
                }

                var lights = root.GetComponentsInChildren<Light>(true).Where(l => !IsEditorOnly(l.transform) && LightCode(l) != 0).ToList();
                var contacts = root.GetComponentsInChildren<ContactBase>(true).Where(c => !IsEditorOnly(c.transform)).ToList();

                // ---- 旧方式の穴：入口のライト（1 = 穴、2 = 輪）と、その前方のライト（5）の組 ----
                var normals = lights.Where(l => LightCode(l) == 5).ToList();
                foreach (var light in lights.Where(l => LightCode(l) == 1 || LightCode(l) == 2))
                {
                    var holder = light.transform.parent != null ? light.transform.parent : light.transform;
                    // 前方のライトは、同じ親の下にあるものを先に、無ければ 10 cm 以内でいちばん近いものを選ぶ
                    var normal = normals.Where(n => n.transform.parent == light.transform.parent)
                        .OrderBy(n => (n.transform.position - light.transform.position).sqrMagnitude).FirstOrDefault();
                    if (normal == null)
                    {
                        var limit = 0.1f * EPSBuilder.WorldScale(light.transform);
                        normal = normals.Where(n => (n.transform.position - light.transform.position).magnitude < limit)
                            .OrderBy(n => (n.transform.position - light.transform.position).sqrMagnitude).FirstOrDefault();
                    }
                    var item = new ConvertItem
                    {
                        kind = ConvertKind.LegacySocket,
                        rootLight = light,
                        normalLight = normal,
                        ring = LightCode(light) == 2,
                        owner = holder.gameObject,
                        name = holder.gameObject.name,
                        detail = "ライト（" + (LightCode(light) == 2 ? "輪" : "穴") + "）" + (normal == null ? "・前方のライトなし" : ""),
                    };
                    item.leftovers.Add(light);
                    if (normal != null) item.leftovers.Add(normal);
                    // 同じ入れ物の下にある、旧方式の穴の Contact
                    foreach (var c in contacts)
                    {
                        if (c is ContactSender && c.transform.IsChildOf(holder)
                            && HasTag(c, EPSTags.LegacySocketRoot, EPSTags.LegacySocketFront, EPSTags.LegacySocketRoot2, EPSTags.LegacySocketHole, EPSTags.LegacySocketRing))
                        {
                            item.leftovers.Add(c);
                        }
                    }
                    items.Add(item);
                }

                // ---- 旧方式のプラグ ----
                var plugItems = new List<ConvertItem>();
                bool CoveredBySps(Renderer r)
                {
                    // SPS のプラグが同じメッシュを扱っているなら、そちらの行で変換する
                    return spsPlugs.Any(p => p != null && (r.transform.IsChildOf(p.transform) || p.transform.IsChildOf(r.transform)
                                                           || (p.transform.parent != null && r.transform.IsChildOf(p.transform.parent) && p.transform.parent != root.transform)));
                }
                bool CoveredByEps(Renderer r)
                {
                    return root.GetComponentsInChildren<EPSPlug>(true).Any(p => PlugMeasure.FindRenderers(p).Contains(r));
                }
                ConvertItem ItemFor(List<Renderer> renderers)
                {
                    var found = plugItems.FirstOrDefault(i => i.renderers.Any(renderers.Contains));
                    if (found != null)
                    {
                        foreach (var r in renderers) if (!found.renderers.Contains(r)) found.renderers.Add(r);
                        return found;
                    }
                    var item = new ConvertItem
                    {
                        kind = ConvertKind.LegacyPlug,
                        renderers = renderers,
                        owner = renderers[0].gameObject,
                        name = renderers[0].gameObject.name,
                    };
                    plugItems.Add(item);
                    return item;
                }
                List<Renderer> MeshesNear(Transform marker)
                {
                    // 目印（先端のライトや Contact）の親の下にあるメッシュ
                    var parent = marker.parent != null ? marker.parent : marker;
                    return parent.GetComponentsInChildren<Renderer>(true)
                        .Where(r => (r is SkinnedMeshRenderer || r is MeshRenderer) && !IsEditorOnly(r.transform) && !CoveredBySps(r) && !CoveredByEps(r)).ToList();
                }

                // (a) マテリアルが旧方式（TPS・DPS）の設定になっているメッシュ
                foreach (var r in root.GetComponentsInChildren<Renderer>(true))
                {
                    if (!(r is SkinnedMeshRenderer || r is MeshRenderer) || IsEditorOnly(r.transform)) continue;
                    var tps = false;
                    var dps = false;
                    foreach (var m in r.sharedMaterials)
                    {
                        if (!IsLegacyPlugMaterial(m, out var isDps)) continue;
                        if (isDps) dps = true;
                        else tps = true;
                    }
                    if (!tps && !dps) continue;
                    if (CoveredBySps(r) || CoveredByEps(r)) continue;
                    var item = ItemFor(new List<Renderer> { r });
                    item.dpsShader |= dps;
                    item.detail = Join(item.detail, dps ? "DPS のシェーダー" : "TPS のマテリアル");
                }
                // (b) 先端のライト（9）
                foreach (var light in lights.Where(l => LightCode(l) == 9))
                {
                    var meshes = MeshesNear(light.transform);
                    if (meshes.Count == 0) continue;
                    var item = ItemFor(meshes);
                    item.tipLight = light;
                    item.leftovers.Add(light);
                    item.detail = Join(item.detail, "先端のライト");
                }
                // (c) 旧方式のプラグの Contact
                foreach (var c in contacts)
                {
                    if (!(c is ContactSender) || !HasTag(c, EPSTags.LegacyPlugSphere, EPSTags.LegacyPlugWidth, EPSTags.LegacyPlugRoot, EPSTags.PlugClose)) continue;
                    var meshes = MeshesNear(c.transform);
                    if (meshes.Count == 0) continue;
                    var item = ItemFor(meshes);
                    if (!item.leftovers.Contains(c)) item.leftovers.Add(c);
                    if (!item.detail.Contains("Contact")) item.detail = Join(item.detail, "旧方式の Contact");
                }
                foreach (var item in plugItems)
                {
                    item.missingShader = item.renderers.SelectMany(r => r.sharedMaterials)
                        .Any(m => m != null && (m.shader == null || m.shader.name == "Hidden/InternalErrorShader"));
                    if (item.missingShader) item.detail = Join(item.detail, "シェーダーが見つからない");
                }
                items.AddRange(plugItems);
            }
            return items;
        }

        private static string Join(string a, string b)
        {
            return string.IsNullOrEmpty(a) ? b : (a.Contains(b) ? a : a + "・" + b);
        }

        // ------------------------------------------------------------------
        // 変換する
        // ------------------------------------------------------------------
        /// <summary>選ばれた行を EPS に置き換える。戻り値は、引き継げなかった設定などの知らせ。</summary>
        internal static List<string> Convert(IEnumerable<ConvertItem> items)
        {
            var notes = new List<string>();
            Undo.IncrementCurrentGroup();
            var group = Undo.GetCurrentGroup();
            Undo.SetCurrentGroupName(UndoName);

            foreach (var item in items.Where(i => i != null && i.selected).ToList())
            {
                switch (item.kind)
                {
                    case ConvertKind.SpsSocket: ConvertSpsSocket(item, notes); break;
                    case ConvertKind.SpsPlug: ConvertSpsPlug(item, notes); break;
                    case ConvertKind.LegacySocket: ConvertLegacySocket(item, notes); break;
                    case ConvertKind.LegacyPlug: ConvertLegacyPlug(item, notes); break;
                }
            }

            Undo.CollapseUndoOperations(group);
            return notes.Distinct().ToList();
        }

        private static void ConvertSpsSocket(ConvertItem item, List<string> notes)
        {
            var c = item.sps;
            if (c == null) return;
            var so = new SerializedObject(c);
            var name = Str(so, "name");
            var holder = Holder(c.transform, Vec(so, "position"), Vec(so, "rotation"), "EPS Socket");
            var socket = holder.GetComponent<EPSSocket>();
            if (socket == null) socket = Undo.AddComponent<EPSSocket>(holder);
            socket.displayName = string.IsNullOrWhiteSpace(name) ? c.gameObject.name : name;
            socket.kind = GuessKind(socket.displayName + " " + c.gameObject.name);
            // VRCFury の addLight：0 = None、1 = Hole、2 = Ring、3 = Auto、4 = RingOneWay
            switch (Int(so, "addLight", 3))
            {
                case 1: socket.shape = EPSSocketShape.Hole; break;
                case 2: socket.shape = EPSSocketShape.Ring; break;
                case 4: socket.shape = EPSSocketShape.RingOneWay; break;
                case 0:
                    socket.shape = EPSSocketShape.Auto;
                    notes.Add("「" + socket.displayName + "」は変形なし（None）の設定でした。EPS では形を自動にしました。");
                    break;
                default: socket.shape = EPSSocketShape.Auto; break;
            }
            socket.addMenuToggle = Bool(so, "addMenuItem", true);
            socket.autoMode = Bool(so, "enableAuto", true);
            var icon = so.FindProperty("menuIcon.objRef");
            if (icon != null) socket.menuIcon = icon.objectReferenceValue as Texture2D;

            var depth = so.FindProperty("depthActions2");
            if (depth != null && depth.arraySize > 0)
            {
                notes.Add("「" + socket.displayName + "」の Depth Animations（" + depth.arraySize + " 個）は引き継げません。EPS Socket の「深さに合わせて動かすブレンドシェイプ」で設定し直してください。");
            }
            var active = so.FindProperty("activeActions.actions");
            if (active != null && active.arraySize > 0)
            {
                notes.Add("「" + socket.displayName + "」の「有効なときの動作」は引き継げません。");
            }
            EditorUtility.SetDirty(socket);
            Neutralize(c);
        }

        private static void ConvertSpsPlug(ConvertItem item, List<string> notes)
        {
            var c = item.sps;
            if (c == null) return;
            var so = new SerializedObject(c);
            var holder = Holder(c.transform, Vec(so, "position"), Vec(so, "rotation"), "EPS Plug");
            var plug = holder.GetComponent<EPSPlug>();
            if (plug == null) plug = Undo.AddComponent<EPSPlug>(holder);

            var explicitRenderers = new List<Renderer>();
            var list = so.FindProperty("configureTpsMesh");
            if (list != null)
            {
                for (var i = 0; i < list.arraySize; i++)
                {
                    var r = list.GetArrayElementAtIndex(i).objectReferenceValue as Renderer;
                    if (r != null) explicitRenderers.Add(r);
                }
            }
            var autoRenderer = Bool(so, "autoRenderer", true) || explicitRenderers.Count == 0;
            if (autoRenderer)
            {
                // SPS は、部品のあるオブジェクトの下（無ければ親）からメッシュを探す。置き場所が変わるので、ここで決めておく。
                var found = c.GetComponentsInChildren<Renderer>(true).Where(r => r is SkinnedMeshRenderer || r is MeshRenderer).ToList();
                if (found.Count == 0 && c.transform.parent != null)
                {
                    found = c.transform.parent.GetComponentsInChildren<Renderer>(true).Where(r => r is SkinnedMeshRenderer || r is MeshRenderer).ToList();
                }
                if (holder == c.gameObject && found.Count > 0 && found.All(r => r.transform.IsChildOf(holder.transform)))
                {
                    plug.autoRenderers = true;
                }
                else
                {
                    plug.autoRenderers = false;
                    plug.renderers = found;
                }
            }
            else
            {
                plug.autoRenderers = false;
                plug.renderers = explicitRenderers;
            }

            var autoLength = Bool(so, "autoLength", true);
            var autoRadius = Bool(so, "autoRadius", true);
            plug.autoSize = autoLength && autoRadius;
            if (!plug.autoSize)
            {
                // unitsInMeters が true のときはワールドのメートル。EPS はローカル単位で持つ。
                var scale = Bool(so, "unitsInMeters", false) ? EPSBuilder.WorldScale(holder.transform) : 1f;
                var length = Float(so, "length", 0f) / scale;
                var radius = Float(so, "radius", 0f) / scale;
                PlugMeasure.Measure(holder.transform, PlugMeasure.FindRenderers(plug), out var measuredLength, out var measuredRadius);
                plug.length = !autoLength && length > 0 ? length : Mathf.Max(0.001f, measuredLength);
                plug.radius = !autoRadius && radius > 0 ? radius : Mathf.Max(0.0005f, measuredRadius);
            }
            plug.deform = Bool(so, "enableSps", true);

            var depth = so.FindProperty("depthActions2");
            if (depth != null && depth.arraySize > 0)
            {
                notes.Add("プラグ「" + c.gameObject.name + "」の Depth Animations は引き継げません。");
            }
            var blend = so.FindProperty("spsBlendshapes");
            if (blend != null && blend.arraySize > 0)
            {
                notes.Add("プラグ「" + c.gameObject.name + "」の「変形中も効かせるブレンドシェイプ」の指定は不要です（EPS ではすべてそのまま効きます）。");
            }
            EditorUtility.SetDirty(plug);
            Neutralize(c);
        }

        private static void ConvertLegacySocket(ConvertItem item, List<string> notes)
        {
            var light = item.rootLight;
            if (light == null) return;
            var parent = light.transform.parent != null ? light.transform.parent : light.transform;

            // 入口 = 入口のライトの位置。外向き（+Z）= 入口のライトから前方のライトへ向かう向き。
            var position = light.transform.position;
            var forward = light.transform.forward;
            if (item.normalLight != null)
            {
                var d = item.normalLight.transform.position - position;
                if (d.sqrMagnitude > 1e-10f) forward = d.normalized;
            }
            else
            {
                notes.Add("「" + item.name + "」には前方のライトが無いので、向きは入口のライトの向き（青い矢印）に合わせました。向きが違うときは、EPS Socket を回してください。");
            }
            var upHint = Mathf.Abs(Vector3.Dot(forward, parent.up)) > 0.9f ? parent.forward : parent.up;

            var go = new GameObject("EPS Socket");
            Undo.RegisterCreatedObjectUndo(go, UndoName);
            go.transform.SetParent(parent, false);
            go.transform.SetPositionAndRotation(position, Quaternion.LookRotation(forward, upHint));

            var socket = Undo.AddComponent<EPSSocket>(go);
            socket.displayName = item.name;
            socket.kind = GuessKind(item.name + " " + (parent.parent != null ? parent.parent.name : ""));
            socket.shape = item.ring ? EPSSocketShape.Ring : EPSSocketShape.Hole;
            EditorUtility.SetDirty(socket);

            foreach (var c in item.leftovers) Neutralize(c);
        }

        private static void ConvertLegacyPlug(ConvertItem item, List<string> notes)
        {
            var renderers = item.renderers.Where(r => r != null).ToList();
            if (renderers.Count == 0) return;

            // 根元の目安。先端のライトがあれば、メッシュの真ん中をはさんで反対側を根元とみなす。
            Vector3? attach = null;
            if (item.tipLight != null)
            {
                var bounds = renderers[0].bounds;
                foreach (var r in renderers) bounds.Encapsulate(r.bounds);
                attach = bounds.center * 2f - item.tipLight.transform.position;
            }
            var plug = EPSPlugSetup.Create(renderers[0].gameObject, renderers, attach, UndoName);
            if (plug == null) return;

            if (item.dpsShader)
            {
                notes.Add("プラグ「" + item.name + "」は DPS のシェーダーのままです。DPS のシェーダーは自分でも旧方式のライトへ曲がるので、ライトのあるソケットでは二重に曲がることがあります。"
                          + "マテリアルを lilToon など別のシェーダーに替えると、EPS だけで曲がります。");
            }
            if (item.missingShader)
            {
                notes.Add("プラグ「" + item.name + "」のマテリアルは、シェーダーが見つかりません（ピンク色）。シェーダーを入れ直すか、別のシェーダーに替えてください。");
            }
            foreach (var c in item.leftovers) Neutralize(c);
        }

        // ------------------------------------------------------------------
        // 元の部品を無効にする
        // ------------------------------------------------------------------
        /// <summary>
        /// 元の部品を、アップロードに入らないようにして残す。
        /// その部品だけのオブジェクトなら、オブジェクトごと「非表示・EditorOnly」にする。
        /// ほかの部品や子がいるオブジェクトなら、「非表示・EditorOnly」の子を作って部品を写し、元は外す。
        /// </summary>
        private static void Neutralize(Component c)
        {
            if (c == null) return;
            var go = c.gameObject;
            var alone = go.transform.childCount == 0
                        && go.GetComponents<Component>().All(x => x == null || x is Transform || x == c || x is Light || x is ContactBase);
            if (alone)
            {
                Undo.RecordObject(go, UndoName);
                go.tag = "EditorOnly";
                go.SetActive(false);
                EditorUtility.SetDirty(go);
                return;
            }

            var backup = go.transform.Find(BackupName);
            if (backup == null)
            {
                var b = new GameObject(BackupName);
                Undo.RegisterCreatedObjectUndo(b, UndoName);
                b.transform.SetParent(go.transform, false);
                b.tag = "EditorOnly";
                b.SetActive(false);
                backup = b.transform;
            }
            var copy = Undo.AddComponent(backup.gameObject, c.GetType());
            if (copy != null)
            {
                EditorUtility.CopySerialized(c, copy);
                Undo.DestroyObjectImmediate(c);
            }
            else
            {
                // 同じ種類を 2 つ置けない部品など。写せないときは、止めるだけにする。
                var behaviour = c as Behaviour;
                if (behaviour != null)
                {
                    Undo.RecordObject(behaviour, UndoName);
                    behaviour.enabled = false;
                }
            }
        }

        /// <summary>SPS の部品が持っていた位置・向きのずらしがあれば、子オブジェクトを作ってそこへ置く。</summary>
        private static GameObject Holder(Transform owner, Vector3 position, Vector3 euler, string name)
        {
            if (position.sqrMagnitude < 1e-12f && euler.sqrMagnitude < 1e-8f) return owner.gameObject;
            var go = new GameObject(name);
            Undo.RegisterCreatedObjectUndo(go, UndoName);
            go.transform.SetParent(owner, false);
            go.transform.localPosition = position;
            go.transform.localRotation = Quaternion.Euler(euler);
            return go;
        }

        internal static EPSSocketKind GuessKind(string text)
        {
            var s = text.ToLowerInvariant();
            if (Has(s, "mouth", "blowjob", "oral", "口", "くち")) return EPSSocketKind.Mouth;
            if (Has(s, "tit", "boob", "breast", "chest", "胸", "おっぱい", "パイ")) return EPSSocketKind.Chest;
            if (Has(s, "anal", "ass", "butt", "後穴", "後ろ", "うしろ", "アナル", "お尻", "尻")) return EPSSocketKind.Back;
            if (Has(s, "pussy", "vagina", "front", "前穴", "前", "まんこ", "ま〇こ")) return EPSSocketKind.Front;
            if (Has(s, "hand", "手")) return EPSSocketKind.Hand;
            return EPSSocketKind.Other;
        }

        private static bool Has(string s, params string[] words)
        {
            return words.Any(s.Contains);
        }

        private static string Str(SerializedObject so, string name)
        {
            var p = so.FindProperty(name);
            return p != null && p.propertyType == SerializedPropertyType.String ? p.stringValue : "";
        }

        private static bool Bool(SerializedObject so, string name, bool fallback)
        {
            var p = so.FindProperty(name);
            return p != null && p.propertyType == SerializedPropertyType.Boolean ? p.boolValue : fallback;
        }

        private static int Int(SerializedObject so, string name, int fallback)
        {
            var p = so.FindProperty(name);
            if (p == null) return fallback;
            if (p.propertyType == SerializedPropertyType.Enum) return p.intValue;
            if (p.propertyType == SerializedPropertyType.Integer) return p.intValue;
            return fallback;
        }

        private static float Float(SerializedObject so, string name, float fallback)
        {
            var p = so.FindProperty(name);
            return p != null && p.propertyType == SerializedPropertyType.Float ? p.floatValue : fallback;
        }

        private static Vector3 Vec(SerializedObject so, string name)
        {
            var p = so.FindProperty(name);
            return p != null && p.propertyType == SerializedPropertyType.Vector3 ? p.vector3Value : Vector3.zero;
        }
    }
}
