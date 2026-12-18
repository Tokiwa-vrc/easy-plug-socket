// Easy Plug Socket (EPS)
// SPDX-License-Identifier: MIT

using System.Collections.Generic;
using System.Linq;
using nadena.dev.ndmf;
using UnityEditor.Animations;
using UnityEngine;
using VRC.Dynamics;
using VRC.SDK3.Dynamics.Contact.Components;
using VRC.SDK3.Dynamics.PhysBone.Components;

namespace DeepBlue.EasyPlugSocket.Editor
{
    internal class PlugBuild
    {
        public EPSPlug component;
        public Transform root;
        public int index;
        public bool onHips;
        public GameObject container;
        public Transform frame;
        public Transform sphere;
        public VRCContactSender envelopeSender;
        public bool allowSelf, allowOthers;
        public float length, radius;
        public VRCContactReceiver recvCompat, recvOthers, recvSelf;
        public string nearCompat, nearOthers, nearSelf;
        public List<VRCPhysBone> physBones = new List<VRCPhysBone>();

        // ---- 形の切り替え（0.4.0）----
        public bool usesShapes;
        public readonly List<ShapeBuild> shapes = new List<ShapeBuild>();
        /// <summary>いちばん長い形。受け手と、形の一覧を使うときの送り手の基準の大きさにする。</summary>
        public int baseShape;
        /// <summary>旧方式のソケット向けの送り手（Width）の半径の基準（ローカル単位）。</summary>
        public float widthBaseRadius;
        /// <summary>形の切り替えで大きさを動かす送り手。後段（Late）で部品を足すものも、パスを決めるために先に入れ物だけ作る。</summary>
        public GameObject sphereObj, widthObj;
    }

    internal class ShapeBuild
    {
        public string name;
        public List<Renderer> renderers = new List<Renderer>();
        public float length, radius;
    }

    internal static partial class EPSBuilder
    {
        // ------------------------------------------------------------------
        // プラグ：オブジェクト（寸法は第 2 段階で入れる）
        // ------------------------------------------------------------------
        private static PlugBuild BuildPlugObjects(EPSPlug plug, int index, EPSBuildState state, Dictionary<Transform, HumanBodyBones> bones)
        {
            var b = new PlugBuild
            {
                component = plug,
                root = plug.transform,
                index = index,
                onHips = AttachBone(plug.transform, bones) == HumanBodyBones.Hips,
            };

            b.container = Child(b.root, "EPS_Plug");
            b.frame = Child(b.container.transform, "Frame").transform;

            // ---- 送り手：ソケット側がプラグを測るためのもの ----
            // SPS・旧方式のソケット向けの送り手（根元の球など）は、Late で作る。
            // VRCFury は、旧方式のタグ（TPS_Pen_Penetrating・TPS_Pen_Width）が付いた Sender を見つけると消すので、
            // その処理が済んでから入れる。
            b.allowSelf = plug.allowSelf;
            b.allowOthers = plug.allowOthers;

            // プラグの形のカプセル。ほかの人向けのタグと、自分のソケット向けのタグを 1 つにまとめる。
            {
                var tags = new List<string>();
                if (plug.allowOthers) tags.Add(EPSTags.PlugClose);
                if (plug.allowSelf)
                {
                    tags.Add(EPSTags.SelfPlug(state.selfId));
                    if (!b.onHips) tags.Add(EPSTags.SelfPlugNotHips(state.selfId));
                }
                if (tags.Count > 0)
                {
                    b.envelopeSender = Child(b.container.transform, "Sender (Envelope)").AddComponent<VRCContactSender>();
                    b.envelopeSender.shapeType = ContactBase.ShapeType.Capsule;
                    b.envelopeSender.rotation = Quaternion.Euler(90, 0, 0);
                    b.envelopeSender.collisionTags = tags;
                }
            }

            // ---- 受け手：ソケットの位置と向きをシェーダーへ渡す（Material Contacts）----
            if (plug.deform)
            {
                var needParam = plug.stopPhysBones;
                if (plug.allowOthers)
                {
                    // (A) SPS・旧方式のソケット（点の Sender）を拾う。プラグに沿ったカプセル。
                    //     タグの並びはシェーダーと合わせる：0 = SPS/Socket/_public、1 = Hole、2 = Ring、3 = TPS_Orf_Root
                    b.nearCompat = needParam ? "EPS/P/" + index + "/A" : "";
                    b.recvCompat = AddPlugReceiver(b.container.transform, "Receiver (SPS)", b.frame, false,
                        new List<string> { EPSTags.SocketPublic, EPSTags.LegacySocketHole, EPSTags.LegacySocketRing, EPSTags.LegacySocketRoot },
                        EPSTags.ShaderCompat, b.nearCompat, true);

                    // (O) ほかの人の EPS ソケット（球の Sender）を拾う。細いカプセルなので、まわりの Contact を巻き込みにくい。
                    b.nearOthers = needParam ? "EPS/P/" + index + "/O" : "";
                    b.recvOthers = AddPlugReceiver(b.container.transform, "Receiver (EPS Others)", b.frame, false,
                        new List<string> { EPSTags.EpsSocket }, EPSTags.ShaderOthers, b.nearOthers, false);
                }
                if (plug.allowSelf)
                {
                    // (S) 自分の EPS ソケット。腰に付いたプラグは、腰にある自分のソケットを拾わない。
                    b.nearSelf = needParam ? "EPS/P/" + index + "/S" : "";
                    b.recvSelf = AddPlugReceiver(b.container.transform, "Receiver (EPS Self)", b.frame, true,
                        new List<string> { b.onHips ? EPSTags.SelfSocketNotHips(state.selfId) : EPSTags.SelfSocket(state.selfId) },
                        EPSTags.ShaderSelf, b.nearSelf, false);
                }
            }

            // ---- 形の切り替え（0.4.0）：形ごとに長さと太さを測る ----
            // 大きさを切り替えるアニメーションはこの段階で作るので、測るのもここで行う（測る基準の Frame はもうある）。
            if (plug.UsesShapes)
            {
                b.usesShapes = true;
                foreach (var shape in plug.shapes)
                {
                    var sb = new ShapeBuild { name = shape != null ? shape.name : "" };
                    if (shape != null && shape.renderers != null)
                    {
                        sb.renderers = shape.renderers
                            .Where(r => r != null && (r is SkinnedMeshRenderer || r is MeshRenderer))
                            .Distinct().ToList();
                    }
                    sb.length = Mathf.Max(0.001f, shape != null ? shape.length : 0.15f);
                    sb.radius = Mathf.Max(0.0005f, shape != null ? shape.radius : 0.02f);
                    if (shape != null && shape.autoSize && sb.renderers.Count > 0
                        && PlugMeasure.Measure(b.frame, sb.renderers, out var l, out var r))
                    {
                        sb.length = l;
                        sb.radius = r;
                    }
                    sb.radius = Mathf.Min(sb.radius, sb.length);
                    b.shapes.Add(sb);
                }
                for (var i = 1; i < b.shapes.Count; i++)
                {
                    if (b.shapes[i].length > b.shapes[b.baseShape].length) b.baseShape = i;
                }
                var floor = 0.01f / WorldScale(b.frame);
                var bs = b.shapes[b.baseShape];
                b.widthBaseRadius = Mathf.Max(floor, bs.length - bs.radius * 2f);
                b.sphereObj = Child(b.container.transform, "Sender (Sphere)");
                b.widthObj = Child(b.container.transform, "Sender (Width)");
            }

            // ソケットの近くで止める PhysBone（このプラグの下にあるものだけ）
            if (plug.deform && plug.stopPhysBones)
            {
                foreach (var pb in plug.GetComponentsInChildren<VRCPhysBone>(true))
                {
                    b.physBones.Add(pb);
                }
            }
            return b;
        }

        private static VRCContactReceiver AddPlugReceiver(Transform parent, string name, Transform frame, bool self,
            List<string> tags, string shaderName, string parameter, bool needTags)
        {
            var go = Child(parent, name);
            var r = go.AddComponent<VRCContactReceiver>();
            r.rootTransform = frame;
            r.shapeType = ContactBase.ShapeType.Capsule;
            r.rotation = Quaternion.Euler(90, 0, 0);
            r.receiverType = ContactReceiver.ReceiverType.Proximity;
            r.allowSelf = self;
            r.allowOthers = !self;
            r.localOnly = false;
            r.collisionTags = tags;
            r.parameter = parameter ?? "";
            r.separateShaderParameter = shaderName;
            r.writeToMaterials = true;
            r.writeToMaterialsContactTags = needTags;
            r.shaderTargetRenderers = new Renderer[0];
            return r;
        }

        // ------------------------------------------------------------------
        // プラグ：ソケットの近くで PhysBone を止める
        // ------------------------------------------------------------------
        private static void BuildPlugLayer(FxBuilder fx, PlugBuild b, Transform avatarRoot)
        {
            if (b.physBones.Count == 0) return;
            var parameters = new[] { b.nearCompat, b.nearOthers, b.nearSelf }.Where(p => !string.IsNullOrEmpty(p)).ToList();
            if (parameters.Count == 0) return;
            foreach (var p in parameters) fx.Float(p);

            var free = FxBuilder.Clip("EPS Plug " + b.index + " Free");
            var straight = FxBuilder.Clip("EPS Plug " + b.index + " Straight");
            foreach (var pb in b.physBones)
            {
                var path = FxBuilder.PathOf(pb.transform, avatarRoot);
                FxBuilder.SetEnabled(free, path, typeof(VRCPhysBone), true);
                FxBuilder.SetEnabled(straight, path, typeof(VRCPhysBone), false);
            }

            var sm = fx.Layer("EPS Plug " + b.index);
            var stFree = fx.State(sm, "Free", free, 1, 0);
            var stStraight = fx.State(sm, "Straight", straight, 2, 0);
            sm.defaultState = stFree;
            var stWait = fx.State(sm, "Straight (Wait)", straight, 3, 0);
            foreach (var p in parameters) FxBuilder.Go(stFree, stStraight, Cond.Greater(p, 0.001f));
            // 一瞬だけ値が 0 になっても戻らないよう、少し待ってから戻す。
            // 時間待ちは「条件なしで時間だけ待つ遷移」に分けてある（終了時刻と条件を 1 つの遷移に両方付けると、
            // 条件はその時刻の 1 フレームでしか見られないため）。
            FxBuilder.Go(stStraight, stWait, parameters.Select(p => Cond.Less(p, 0.0005f)).ToArray());
            foreach (var p in parameters) FxBuilder.Go(stWait, stStraight, Cond.Greater(p, 0.001f));
            FxBuilder.GoAfter(stWait, stFree, 0.3f);
        }

        // ------------------------------------------------------------------
        // プラグ：形の切り替えと、オン・オフ（0.4.0）
        // ------------------------------------------------------------------
        /// <summary>形 i のときの、送り手の入れ物の拡大率（エンベロープ・根元の球・旧方式の幅）。</summary>
        private static void ShapeScales(PlugBuild b, int i, out Vector3 envelope, out Vector3 sphere, out Vector3 width)
        {
            var sh = b.shapes[i];
            var bs = b.shapes[b.baseShape];
            envelope = Vector3.one * (sh.length / Mathf.Max(bs.length, 1e-6f));
            sphere = new Vector3(sh.radius, sh.radius, sh.length);
            var floor = 0.01f / WorldScale(b.frame);
            width = Vector3.one * (Mathf.Max(floor, sh.length - sh.radius * 2f) / Mathf.Max(b.widthBaseRadius, 1e-6f));
        }

        private static void BuildPlugSwitchLayers(FxBuilder fx, PlugBuild b, Transform avatarRoot)
        {
            var plug = b.component;
            var containerPath = FxBuilder.PathOf(b.container.transform, avatarRoot);

            // ---- 形の切り替え：送り手の大きさを形ごとに変える（受け手はいちばん長い形に合わせたまま）----
            var shapeParam = plug.shapeParameter != null ? plug.shapeParameter.Trim() : "";
            if (b.usesShapes && b.shapes.Count >= 2 && shapeParam.Length > 0)
            {
                fx.Int(shapeParam);
                var sm = fx.Layer("EPS Plug " + b.index + " Shape");
                AnimatorState first = null;
                for (var i = 0; i < b.shapes.Count; i++)
                {
                    ShapeScales(b, i, out var env, out var sph, out var wid);
                    var clip = FxBuilder.Clip("EPS Plug " + b.index + " Shape " + i);
                    if (b.envelopeSender != null) FxBuilder.SetScale(clip, containerPath + "/" + b.envelopeSender.gameObject.name, env);
                    FxBuilder.SetScale(clip, containerPath + "/" + b.sphereObj.name, sph);
                    FxBuilder.SetScale(clip, containerPath + "/" + b.widthObj.name, wid);
                    var label = string.IsNullOrWhiteSpace(b.shapes[i].name) ? "Shape " + i : i + " " + b.shapes[i].name;
                    var st = fx.State(sm, label, clip, 1, i);
                    if (first == null) first = st;
                    FxBuilder.Any(sm, st, Cond.Is(shapeParam, i));
                }
                sm.defaultState = first;
            }
            else if (b.usesShapes && b.shapes.Count >= 2)
            {
                Debug.LogWarning("[EPS] プラグ「" + plug.name + "」には形が " + b.shapes.Count + " つありますが、形を選ぶパラメーターが空なので、いつも最初の形を使います。", plug);
            }

            // ---- オン・オフ：Contact を止め、マテリアルの変形も止める ----
            var enableParam = plug.enableParameter != null ? plug.enableParameter.Trim() : "";
            if (enableParam.Length > 0)
            {
                fx.Bool(enableParam, true);
                var on = FxBuilder.Clip("EPS Plug " + b.index + " On");
                var off = FxBuilder.Clip("EPS Plug " + b.index + " Off");
                FxBuilder.SetActive(on, containerPath, true);
                FxBuilder.SetActive(off, containerPath, false);
                if (plug.deform)
                {
                    var targets = b.usesShapes
                        ? b.shapes.SelectMany(x => x.renderers).Distinct().ToList()
                        : PlugMeasure.FindRenderers(plug);
                    foreach (var r in targets)
                    {
                        if (r == null) continue;
                        var path = FxBuilder.PathOf(r.transform, avatarRoot);
                        FxBuilder.SetFloat(on, path, r.GetType(), "material._EPS_Enabled", 1f);
                        FxBuilder.SetFloat(off, path, r.GetType(), "material._EPS_Enabled", 0f);
                    }
                }
                var sm = fx.Layer("EPS Plug " + b.index + " Enable");
                var stOn = fx.State(sm, "On", on, 1, 0);
                var stOff = fx.State(sm, "Off", off, 1, 1);
                sm.defaultState = stOn;
                FxBuilder.Go(stOn, stOff, Cond.False(enableParam));
                FxBuilder.Go(stOff, stOn, Cond.True(enableParam));
            }
        }

        // ------------------------------------------------------------------
        // プラグ：第 2 段階（寸法・メッシュ・マテリアル）
        // ------------------------------------------------------------------
        private static void FinishPlug(BuildContext ctx, PlugBuild b)
        {
            var plug = b.component;
            List<Renderer> renderers;
            float length, radius;
            if (b.usesShapes)
            {
                // 形の一覧を使うとき：受け手と送り手の基準は、いちばん長い形（第 1 段階で測った値）
                renderers = b.shapes.SelectMany(x => x.renderers).Where(r => r != null).Distinct().ToList();
                length = b.shapes[b.baseShape].length;
                radius = b.shapes[b.baseShape].radius;
            }
            else
            {
                renderers = PlugMeasure.FindRenderers(plug);
                length = Mathf.Max(0.001f, plug.length);
                radius = Mathf.Max(0.0005f, plug.radius);
                if (plug.autoSize && renderers.Count > 0)
                {
                    if (PlugMeasure.Measure(b.frame, renderers, out var l, out var r))
                    {
                        length = l;
                        radius = r;
                    }
                }
                radius = Mathf.Min(radius, length);
            }

            var scale = WorldScale(b.frame);

            b.length = length;
            b.radius = radius;

            // ---- 送り手（SPS・旧方式のソケット向けは Late で作る）----
            if (b.envelopeSender != null)
            {
                b.envelopeSender.position = new Vector3(0, 0, length * 0.5f);
                b.envelopeSender.radius = radius;
                b.envelopeSender.height = length;
                if (b.usesShapes)
                {
                    ShapeScales(b, 0, out var env, out _, out _);
                    b.envelopeSender.transform.localScale = env;
                }
            }

            // ---- 受け手 ----
            var targets = renderers.Where(r => r != null).Distinct().ToList();
            if (b.recvCompat != null)
            {
                var len = length * EPSTags.PlugCompatLengthInLengths;
                var rad = Mathf.Clamp(length * EPSTags.PlugCompatRadiusInLengths,
                    EPSTags.PlugCompatRadiusMin / scale, EPSTags.PlugCompatRadiusMax / scale);
                SetCapsule(b.recvCompat, len, rad);
            }
            foreach (var r in new[] { b.recvOthers, b.recvSelf })
            {
                if (r == null) continue;
                SetCapsule(r, length, EPSTags.PlugThinRadius / scale);
            }
            foreach (var r in new[] { b.recvCompat, b.recvOthers, b.recvSelf })
            {
                if (r == null) continue;
                AssignRenderers(r, targets);
            }

            // ---- メッシュとマテリアル ----
            if (plug.deform && b.usesShapes)
            {
                // 形ごとに、その形の長さと太さでマテリアルを作る（曲げる計算はマテリアルの値を使う）
                var done = new HashSet<Renderer>();
                foreach (var shape in b.shapes)
                {
                    foreach (var renderer in shape.renderers)
                    {
                        if (renderer == null) continue;
                        if (!done.Add(renderer))
                        {
                            Debug.LogWarning("[EPS] メッシュ「" + renderer.name + "」が 2 つ以上の形に入っています。最初の形の長さと太さで曲げます。", renderer);
                            continue;
                        }
                        PlugMaterials.Apply(ctx, renderer, b.frame, shape.length, shape.radius);
                    }
                }
            }
            else if (plug.deform)
            {
                foreach (var renderer in targets)
                {
                    PlugMaterials.Apply(ctx, renderer, b.frame, length, radius);
                }
            }
        }

        // ------------------------------------------------------------------
        // プラグ：第 3 段階（ほかの道具の処理が済んだあと）
        // ------------------------------------------------------------------
        private static void LatePlug(PlugBuild b, List<string> selfSuffixes, bool ownSpsSockets)
        {
            if (b.container == null || b.frame == null) return;
            var scale = WorldScale(b.frame);

            // ---- 根元の球（SPS3 と同じ取り決め）----
            // 根元に置き、ワールドスケール = (太さ, 太さ, 長さ)、半径 = 長さ。
            // Contact の半径は一番大きい成分で伸びるので、1 でちょうど長さになる。
            var sphereTags = new List<string>();
            if (b.allowOthers)
            {
                sphereTags.Add(EPSTags.PlugPublic);
                sphereTags.Add(EPSTags.LegacyPlugSphere);
            }
            // 自分の SPS ソケット向け。SPS のソケットは、自分のプラグを「/self/番号」付きのタグでしか拾わない。
            // 腰のプラグは「腰以外」のチャンネルで出す（腰にある自分のソケットには届かない）。
            if (b.allowSelf && ownSpsSockets)
            {
                var channel = b.onHips ? EPSTags.PlugNotHips : EPSTags.PlugPublic;
                foreach (var suffix in selfSuffixes) sphereTags.Add(channel + suffix);
            }
            if (sphereTags.Count > 0)
            {
                b.sphere = b.sphereObj != null ? b.sphereObj.transform : Child(b.container.transform, "Sender (Sphere)").transform;
                b.sphere.localScale = new Vector3(b.radius, b.radius, b.length);
                if (b.usesShapes)
                {
                    ShapeScales(b, 0, out _, out var sph, out _);
                    b.sphere.localScale = sph;
                }
                var sphereSender = b.sphere.gameObject.AddComponent<VRCContactSender>();
                sphereSender.shapeType = ContactBase.ShapeType.Sphere;
                sphereSender.radius = 1f;
                sphereSender.collisionTags = sphereTags;
            }

            // ---- 旧方式のソケット向け ----
            if (b.allowOthers)
            {
                var widthObj = b.widthObj != null ? b.widthObj : Child(b.container.transform, "Sender (Width)");
                var widthSender = widthObj.AddComponent<VRCContactSender>();
                widthSender.shapeType = ContactBase.ShapeType.Sphere;
                widthSender.radius = Mathf.Max(0.01f / scale, b.length - b.radius * 2f);
                if (b.usesShapes)
                {
                    widthSender.radius = b.widthBaseRadius;
                    ShapeScales(b, 0, out _, out _, out var wid);
                    widthObj.transform.localScale = wid;
                }
                widthSender.collisionTags = new List<string> { EPSTags.LegacyPlugWidth };

                var rootSender = Child(b.container.transform, "Sender (Root)").AddComponent<VRCContactSender>();
                rootSender.shapeType = ContactBase.ShapeType.Sphere;
                rootSender.radius = 0f;
                rootSender.collisionTags = new List<string> { EPSTags.LegacyPlugRoot };
            }

            // ---- 自分の SPS ソケットに曲がるようにする ----
            // 自分用の受け手（EPS_S）は、ふだんは自分の EPS ソケットの球（半径 20 cm）を拾う細いカプセル。
            // SPS のソケットの入口は点なので、細いままでは届かない。自分の SPS ソケットがあるアバターでは、
            // SPS 向けの受け手（EPS_A）と同じ大きさに広げ、SPS の「自分用」のタグも拾う。
            // 符号化は EPS のソケットと同じ（SPS3）なので、シェーダーはそのまま読める。
            if (b.recvSelf != null && ownSpsSockets && selfSuffixes.Count > 0)
            {
                var channel = b.onHips ? EPSTags.SocketNotHips : EPSTags.SocketPublic;
                var len = b.length * EPSTags.PlugCompatLengthInLengths;
                var rad = Mathf.Clamp(b.length * EPSTags.PlugCompatRadiusInLengths,
                    EPSTags.PlugCompatRadiusMin / scale, EPSTags.PlugCompatRadiusMax / scale);
                // レンダラーが 5 個以上あるプラグでは、受け手が複製されている（AssignRenderers）。全部に同じ設定を入れる。
                foreach (var r in b.container.GetComponentsInChildren<VRCContactReceiver>(true))
                {
                    if (r.separateShaderParameter != EPSTags.ShaderSelf) continue;
                    foreach (var suffix in selfSuffixes)
                    {
                        if (!r.collisionTags.Contains(channel + suffix)) r.collisionTags.Add(channel + suffix);
                    }
                    SetCapsule(r, len, rad);
                }
            }
        }

        private static void SetCapsule(VRCContactReceiver r, float length, float radius)
        {
            // カプセルの軸はローカル Y。Euler(90,0,0) で +Z 向きに倒してある。
            r.radius = radius;
            r.height = length + radius * 2f;
            r.position = new Vector3(0, 0, length * 0.5f);
        }

        /// <summary>1 つの受け手が書き込めるレンダラーは 4 個まで。それより多いときは受け手を増やす。</summary>
        private static void AssignRenderers(VRCContactReceiver receiver, List<Renderer> targets)
        {
            const int max = ContactReceiver.SHADER_MAX_UPDATED_RENDERERS;
            receiver.shaderTargetRenderers = targets.Take(max).ToArray();
            for (var i = max; i < targets.Count; i += max)
            {
                var clone = Object.Instantiate(receiver.gameObject, receiver.transform.parent);
                clone.name = receiver.gameObject.name + " " + (i / max + 1);
                var r = clone.GetComponent<VRCContactReceiver>();
                r.rootTransform = receiver.rootTransform;
                r.parameter = "";
                r.shaderTargetRenderers = targets.Skip(i).Take(max).ToArray();
            }
        }
    }
}
