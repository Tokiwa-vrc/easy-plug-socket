// Easy Plug Socket (EPS)
// SPDX-License-Identifier: MIT

using System;
using System.Collections.Generic;
using System.Linq;
using nadena.dev.modular_avatar.core;
using nadena.dev.ndmf;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;
using VRC.Dynamics;
using VRC.SDK3.Avatars.Components;
using VRC.SDK3.Avatars.ScriptableObjects;
using VRC.SDK3.Dynamics.Contact.Components;
using VRC.SDKBase;

namespace DeepBlue.EasyPlugSocket.Editor
{
    /// <summary>ビルドの 2 つの段階のあいだで持ち回る情報。</summary>
    internal class EPSBuildState
    {
        public bool active;
        public uint selfId;
        public GameObject generatedRoot;
        public readonly List<SocketBuild> sockets = new List<SocketBuild>();
        public readonly List<PlugBuild> plugs = new List<PlugBuild>();
    }

    internal class SocketBuild
    {
        public EPSSocket component;
        public EPSSound sound;
        public Transform root;
        public int index;
        public int group;
        public string menuName;
        public string parameter;
        public bool hasToggle;
        public bool onHips;
        public bool allowSelf, allowOthers;
        public bool legacyAvailable;
        public EPSSocketShape shape;
        public GameObject container;
        public GameObject legacy;
        public GameObject autoRoot;
        public VRCContactSender epsSender;
        public VRCContactSender spsSender;
        /// <summary>SPS の入口のタグ（SPS/Socket/_public と、場所ごとのチャンネル）。</summary>
        public List<string> spsChannelTags = new List<string>();
        public VRCContactReceiver senseO, senseS, depthO, depthS, nearO, nearS;
        public string senseParamO, senseParamS, depthParamO, depthParamS, nearParamO, nearParamS;
        public string depthSum;
        public float senseRadius;
        public AudioSource inSource, outSource, accentSource;
        /// <summary>手で触れたときの音の部品（ソケットのオン・オフに関係なく働くので、EPS_Socket の外に置く）。</summary>
        public GameObject touchRoot;
        public VRCContactReceiver touch;
        public string touchParam;
        public float touchRadius;
    }

    internal static partial class EPSBuilder
    {
        private const string IsLocal = "IsLocal";

        private static bool IsDesktopTarget()
        {
            switch (EditorUserBuildSettings.activeBuildTarget)
            {
                case BuildTarget.StandaloneWindows:
                case BuildTarget.StandaloneWindows64:
                case BuildTarget.StandaloneOSX:
                case BuildTarget.StandaloneLinux64:
                    return true;
                default:
                    return false;
            }
        }

        // ------------------------------------------------------------------
        // 第 1 段階：Modular Avatar より前
        // ------------------------------------------------------------------
        public static void Generate(BuildContext ctx)
        {
            var avatar = ctx.AvatarRootObject;
            var state = ctx.GetState<EPSBuildState>();
            var sockets = avatar.GetComponentsInChildren<EPSSocket>(true);
            var plugs = avatar.GetComponentsInChildren<EPSPlug>(true);
            var settings = avatar.GetComponentInChildren<EPSSettings>(true);

            if (sockets.Length == 0 && plugs.Length == 0)
            {
                RemoveComponents(avatar);
                return;
            }

            if (!IsDesktopTarget())
            {
                // カスタムシェーダーが使えない環境（Android / iOS）では何も足さない
                Debug.Log("[EPS] PC 以外のビルドなので、Easy Plug Socket の部品は足しません。");
                RemoveComponents(avatar);
                return;
            }

            if (sockets.Length > EPSTags.MaxSockets)
            {
                throw new Exception("EPS Socket は 1 つのアバターに " + EPSTags.MaxSockets + " 個までです。");
            }

            state.active = true;
            state.selfId = (uint)UnityEngine.Random.Range(1, int.MaxValue);

            var avatarRoot = avatar.transform;
            var bones = BoneMap(avatar);
            var fx = new FxBuilder("EPS FX");
            fx.Bool(IsLocal);

            var generated = new GameObject("EPS (Generated)");
            generated.transform.SetParent(avatarRoot, false);
            state.generatedRoot = generated;

            var legacyAvailable = settings == null || settings.legacyAvailable;
            var autoAvailable = settings == null || settings.autoModeAvailable;
            var saved = settings != null && settings.saveState;

            // ---- ソケット ----
            var names = EPSNames.GetSocketParameters(avatar);
            var index = 0;
            foreach (var pair in names)
            {
                var socket = pair.Key;
                var build = new SocketBuild
                {
                    component = socket,
                    sound = socket.GetComponent<EPSSound>(),
                    root = socket.transform,
                    index = index,
                    group = index + 1,
                    menuName = socket.MenuName,
                    parameter = pair.Value,
                    hasToggle = socket.addMenuToggle,
                    shape = socket.ResolvedShape,
                    allowSelf = socket.allowSelf,
                    allowOthers = socket.allowOthers,
                    legacyAvailable = legacyAvailable,
                };
                build.onHips = AttachBone(socket.transform, bones) == HumanBodyBones.Hips;
                BuildSocketObjects(build, state, bones, legacyAvailable, autoAvailable);
                state.sockets.Add(build);
                index++;
            }

            var anyLegacy = state.sockets.Any(s => s.legacy != null);
            var anyAuto = state.sockets.Any(s => s.autoRoot != null);
            var anySound = false;

            // デュアルモードは「1 つずつ」の決まり（旧方式対応・自動）を外すスイッチなので、それが働くアバターにだけ作る
            var toggleCount = state.sockets.Count(s => s.hasToggle);
            var autoCount = state.sockets.Count(s => s.autoRoot != null);
            var anyDual = (settings == null || settings.dualModeAvailable)
                          && ((anyLegacy && toggleCount >= 2) || autoCount >= 2);
            var dualDefault = settings != null && settings.dualModeDefault;

            if (anyLegacy) fx.Bool(EPSNames.LegacyParameter, settings == null || settings.legacyDefault);
            if (anyAuto) fx.Bool(EPSNames.AutoParameter, settings != null && settings.autoModeDefault);
            if (anyDual) fx.Bool(EPSNames.DualParameter, dualDefault);

            foreach (var s in state.sockets) BuildSocketLayer(fx, s, avatarRoot, anyLegacy);
            if (anyLegacy) BuildExclusiveLayer(fx, state.sockets, anyDual);
            if (anyAuto) BuildAutoLayer(fx, state.sockets, avatarRoot, anyDual);

            foreach (var s in state.sockets)
            {
                BuildDepthBlendShapes(ctx, s, avatarRoot, generated.transform);
                if (BuildSound(ctx, fx, s, avatarRoot)) anySound = true;
            }
            var soundDefault = settings == null || settings.soundDefault;
            var soundSaved = settings == null || settings.soundSaved;
            if (anySound)
            {
                // 音の層は先に「オン」で作っているので、ここで設定の初期値に合わせる
                fx.Bool(EPSNames.SoundParameter, soundDefault);
                fx.SetBoolDefault(EPSNames.SoundParameter, soundDefault);
            }

            // ---- プラグ ----
            var plugIndex = 0;
            foreach (var plug in plugs)
            {
                var build = BuildPlugObjects(plug, plugIndex, state, bones);
                BuildPlugLayer(fx, build, avatarRoot);
                BuildPlugSwitchLayers(fx, build, avatarRoot);
                state.plugs.Add(build);
                plugIndex++;
            }

            // ---- MA の部品：パラメーター・アニメーター・メニュー ----
            var parameters = generated.AddComponent<ModularAvatarParameters>();
            foreach (var s in state.sockets)
            {
                if (!s.hasToggle) continue;
                parameters.parameters.Add(BoolParameter(s.parameter, s.component.defaultOn, saved, false));
            }
            if (anyAuto) parameters.parameters.Add(BoolParameter(EPSNames.AutoParameter, settings != null && settings.autoModeDefault, saved, true));
            if (anyDual) parameters.parameters.Add(BoolParameter(EPSNames.DualParameter, dualDefault, saved, true));
            if (anyLegacy) parameters.parameters.Add(BoolParameter(EPSNames.LegacyParameter, settings == null || settings.legacyDefault, saved, false));
            if (anySound) parameters.parameters.Add(BoolParameter(EPSNames.SoundParameter, soundDefault, soundSaved, false));

            if (fx.HasLayers)
            {
                var merge = generated.AddComponent<ModularAvatarMergeAnimator>();
                merge.animator = fx.controller;
                merge.layerType = VRCAvatarDescriptor.AnimLayerType.FX;
                merge.pathMode = MergeAnimatorPathMode.Absolute;
                merge.matchAvatarWriteDefaults = true;
                merge.deleteAttachedAnimator = false;
            }

            BuildMenu(generated.transform, settings, state.sockets, anyAuto, anyDual, anyLegacy, anySound);
        }

        private static ParameterConfig BoolParameter(string name, bool defaultValue, bool saved, bool localOnly)
        {
            return new ParameterConfig
            {
                nameOrPrefix = name,
                remapTo = "",
                internalParameter = false,
                isPrefix = false,
                syncType = ParameterSyncType.Bool,
                localOnly = localOnly,
                defaultValue = defaultValue ? 1f : 0f,
                hasExplicitDefaultValue = true,
                saved = saved,
            };
        }

        private static void RemoveComponents(GameObject avatar)
        {
            foreach (var c in avatar.GetComponentsInChildren<EPSSound>(true)) UnityEngine.Object.DestroyImmediate(c);
            foreach (var c in avatar.GetComponentsInChildren<EPSSocket>(true)) UnityEngine.Object.DestroyImmediate(c);
            foreach (var c in avatar.GetComponentsInChildren<EPSPlug>(true)) UnityEngine.Object.DestroyImmediate(c);
            foreach (var c in avatar.GetComponentsInChildren<EPSSettings>(true)) UnityEngine.Object.DestroyImmediate(c);
        }

        // ------------------------------------------------------------------
        // ボーンの判定
        // ------------------------------------------------------------------
        private static Dictionary<Transform, HumanBodyBones> BoneMap(GameObject avatar)
        {
            var map = new Dictionary<Transform, HumanBodyBones>();
            var animator = avatar.GetComponent<Animator>();
            if (animator == null || !animator.isHuman) return map;
            for (var b = HumanBodyBones.Hips; b < HumanBodyBones.LastBone; b++)
            {
                var t = animator.GetBoneTransform(b);
                if (t != null && !map.ContainsKey(t)) map[t] = b;
            }
            return map;
        }

        /// <summary>このオブジェクトが最終的にぶら下がる Humanoid ボーンを返す（MA Bone Proxy の行き先もたどる）。</summary>
        internal static HumanBodyBones AttachBone(Transform t, Dictionary<Transform, HumanBodyBones> bones)
        {
            for (var guard = 0; guard < 128 && t != null; guard++)
            {
                if (bones.TryGetValue(t, out var bone)) return bone;
                var proxy = t.GetComponent<ModularAvatarBoneProxy>();
                if (proxy != null && proxy.target != null)
                {
                    t = proxy.target;
                    continue;
                }
                t = t.parent;
            }
            return HumanBodyBones.LastBone;
        }

        private static IEnumerable<string> SpsChannels(HumanBodyBones bone)
        {
            switch (bone)
            {
                case HumanBodyBones.Hips:
                    yield return "hips";
                    yield break;
                case HumanBodyBones.Head:
                case HumanBodyBones.Jaw:
                    yield return "head";
                    break;
                case HumanBodyBones.Chest:
                case HumanBodyBones.UpperChest:
                    yield return "chest";
                    break;
                case HumanBodyBones.LeftHand:
                    yield return "hand";
                    yield return "handleft";
                    break;
                case HumanBodyBones.RightHand:
                    yield return "hand";
                    yield return "handright";
                    break;
                case HumanBodyBones.LeftFoot:
                case HumanBodyBones.LeftToes:
                    yield return "foot";
                    yield return "footleft";
                    break;
                case HumanBodyBones.RightFoot:
                case HumanBodyBones.RightToes:
                    yield return "foot";
                    yield return "footright";
                    break;
            }
            yield return "nothips";
        }

        internal static GameObject Child(Transform parent, string name)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            return go;
        }

        // ------------------------------------------------------------------
        // ソケット：オブジェクト
        // ------------------------------------------------------------------
        private static void BuildSocketObjects(SocketBuild b, EPSBuildState state, Dictionary<Transform, HumanBodyBones> bones,
            bool legacyAvailable, bool autoAvailable)
        {
            var socket = b.component;
            var bone = AttachBone(b.root, bones);

            b.container = Child(b.root, "EPS_Socket");
            b.container.SetActive(!b.hasToggle || socket.defaultOn);

            // 入口の Sender。ワールドスケールに情報を入れるので、MA World Scale Object の下に置く。
            var world = Child(b.container.transform, "WorldScale");
            world.AddComponent<ModularAvatarWorldScaleObject>();
            var encoded = EPSTags.EncodeSocketScale(b.group, b.shape);

            // (1) SPS・旧方式のプラグ向け：点の Sender（SPS3 と同じ取り決め）
            //     ここで付けるのは SPS3 のタグだけ。旧方式のタグと、自分の SPS プラグ向けのタグは、
            //     ほかの道具の処理が済んだあと（Late）で足す。
            //     VRCFury は、旧方式のタグ（TPS_Orf_Root）が付いた Sender と DPS のライトを見つけると、
            //     それを消して自分の SPS ソケットに作り替える。その前に置いておくと、この Sender ごと消される。
            if (socket.allowOthers || socket.allowSelf)
            {
                var senderObj = Child(world.transform, "Sender (SPS)");
                senderObj.transform.localScale = encoded;
                var sender = senderObj.AddComponent<VRCContactSender>();
                sender.shapeType = ContactBase.ShapeType.Sphere;
                sender.radius = 0f;
                b.spsChannelTags = new List<string> { EPSTags.SocketPublic };
                foreach (var ch in SpsChannels(bone)) b.spsChannelTags.Add(EPSTags.SocketPrefix + ch);
                sender.collisionTags = socket.allowOthers ? new List<string>(b.spsChannelTags) : new List<string>();
                b.spsSender = sender;
            }

            // (2) EPS のプラグ向け：入口を中心にした球の Sender。
            //     プラグ側の受け手を細くできるので、まわりに Contact が多くても取りこぼしにくい。
            {
                var senderObj = Child(world.transform, "Sender (EPS)");
                senderObj.transform.localScale = encoded;
                var sender = senderObj.AddComponent<VRCContactSender>();
                sender.shapeType = ContactBase.ShapeType.Sphere;
                // Contact の半径は、ワールドスケールの一番大きい成分で伸びる
                sender.radius = EPSTags.SocketSenderRadius / Mathf.Max(encoded.x, 1f);
                var tags = new List<string>();
                if (socket.allowOthers) tags.Add(EPSTags.EpsSocket);
                if (socket.allowSelf)
                {
                    tags.Add(EPSTags.SelfSocket(state.selfId));
                    if (!b.onHips) tags.Add(EPSTags.SelfSocketNotHips(state.selfId));
                }
                sender.collisionTags = tags;
                b.epsSender = sender;
                if (tags.Count == 0) UnityEngine.Object.DestroyImmediate(senderObj);
            }

            // 旧方式（SPS1/2・TPS・DPS）のプラグ向け：ライト 2 個と、前方の目印。
            // ここではオン・オフの対象になる入れ物だけを作り、中身は Late で入れる（理由は上の (1) と同じ）。
            if (legacyAvailable && socket.allowOthers)
            {
                b.legacy = Child(world.transform, "Legacy");
                b.legacy.SetActive(false);
            }

            var selfPlugTag = b.onHips ? EPSTags.SelfPlugNotHips(state.selfId) : EPSTags.SelfPlug(state.selfId);

            // 音の判定：入口に置く小さな受け手。プラグの形のカプセルが入口を通っているかと、その速さを見る。
            if (b.sound != null)
            {
                b.senseRadius = Mathf.Max(0.005f, b.sound.detectRadius);
                if (socket.allowOthers)
                {
                    b.senseParamO = "EPS/S/" + b.index + "/O";
                    b.senseO = AddSenseReceiver(b.container.transform, "Sense (Others)", b.senseParamO, false, b.senseRadius,
                        new List<string> { EPSTags.PlugClose });
                }
                if (socket.allowSelf)
                {
                    b.senseParamS = "EPS/S/" + b.index + "/S";
                    b.senseS = AddSenseReceiver(b.container.transform, "Sense (Self)", b.senseParamS, true, b.senseRadius,
                        new List<string> { selfPlugTag });
                }
            }

            // 手で触れたときの音：入口を中心にした球の受け手。VRChat が標準で用意している手・指の Contact を拾う。
            // 自分の手もほかの人の手も、同じ 1 つの受け手で見る。
            // ソケットがオフのあいだも働かせるので、オン・オフする入れ物（EPS_Socket）の外に置く。
            if (b.sound != null && b.sound.ResolveHandTouch(socket.kind))
            {
                b.touchRoot = Child(b.root, "EPS_Touch");
                b.touchRadius = Mathf.Max(0.01f, b.sound.touchRadius);
                b.touchParam = "EPS/H/" + b.index;
                var r = Child(b.touchRoot.transform, "Hand").AddComponent<VRCContactReceiver>();
                r.shapeType = ContactBase.ShapeType.Sphere;
                r.radius = b.touchRadius;
                r.receiverType = ContactReceiver.ReceiverType.Proximity;
                r.allowSelf = true;
                r.allowOthers = true;
                r.localOnly = false;
                r.collisionTags = new List<string> { EPSTags.StandardHand, EPSTags.StandardFinger };
                r.parameter = b.touchParam;
                r.advancedParameters = ContactReceiver.AdvancedParameter.SenderVelocity;
                b.touch = r;
            }

            // 深さを測る箱（ブレンドシェイプを使うときだけ）
            WarnInvalidDepthBlendShapes(socket, b.menuName);
            if (socket.depthBlendShapes != null && socket.depthBlendShapes.Any(IsValid))
            {
                if (socket.allowOthers)
                {
                    b.depthParamO = "EPS/D/" + b.index + "/O";
                    b.depthO = AddDepthReceiver(b.container.transform, "Depth (Others)", b.depthParamO, false,
                        new List<string> { EPSTags.PlugClose });
                }
                if (socket.allowSelf)
                {
                    b.depthParamS = "EPS/D/" + b.index + "/S";
                    b.depthS = AddDepthReceiver(b.container.transform, "Depth (Self)", b.depthParamS, true,
                        new List<string> { selfPlugTag });
                }
            }

            // 自動モード用の「近い」検出（装着者のクライアントだけで動く）
            if (autoAvailable && socket.autoMode && b.hasToggle)
            {
                b.autoRoot = Child(b.root, "EPS_Auto");
                b.autoRoot.SetActive(false);
                if (socket.allowOthers)
                {
                    b.nearParamO = "EPS/N/" + b.index + "/O";
                    b.nearO = AddNearReceiver(b.autoRoot.transform, "Near (Others)", b.nearParamO, false,
                        new List<string> { EPSTags.PlugClose });
                }
                if (socket.allowSelf)
                {
                    b.nearParamS = "EPS/N/" + b.index + "/S";
                    b.nearS = AddNearReceiver(b.autoRoot.transform, "Near (Self)", b.nearParamS, true,
                        new List<string> { selfPlugTag });
                }
                if (b.nearO == null && b.nearS == null)
                {
                    UnityEngine.Object.DestroyImmediate(b.autoRoot);
                    b.autoRoot = null;
                }
            }
        }

        /// <summary>
        /// 深さのブレンドシェイプで、使えない行の理由をコンソールに出す（これまでは何も言わずに外していた）。
        /// 何も入れていない行（足しただけの行）は黙って外す。
        /// </summary>
        private static void WarnInvalidDepthBlendShapes(EPSSocket socket, string socketName)
        {
            if (socket.depthBlendShapes == null) return;
            for (var i = 0; i < socket.depthBlendShapes.Count; i++)
            {
                var s = socket.depthBlendShapes[i];
                if (s == null || IsValid(s)) continue;
                var hasName = !string.IsNullOrEmpty(s.blendShape);
                if (s.renderer == null && !hasName) continue;
                string reason;
                if (s.renderer == null) reason = "メッシュが空です";
                else if (s.renderer.sharedMesh == null) reason = "メッシュ「" + s.renderer.name + "」にメッシュのデータがありません";
                else if (!hasName) reason = "ブレンドシェイプが選ばれていません";
                else reason = "「" + s.blendShape + "」は、メッシュ「" + s.renderer.name + "」にありません（大文字・小文字や空白も区別します）";
                Debug.LogWarning("[EPS] ソケット「" + socketName + "」の深さのブレンドシェイプ " + (i + 1) + "：" + reason
                                 + "。この行は使われません。EPS Socket の Inspector で選び直してください。", socket);
            }
        }

        internal static bool IsValid(EPSDepthBlendShape s)
        {
            return s != null && s.renderer != null && !string.IsNullOrEmpty(s.blendShape)
                   && s.renderer.sharedMesh != null && s.renderer.sharedMesh.GetBlendShapeIndex(s.blendShape) >= 0;
        }

        private static void AddLegacyLight(GameObject go, Vector3 localPosition, float range)
        {
            go.transform.localPosition = localPosition;
            var light = go.AddComponent<Light>();
            light.type = LightType.Point;
            light.color = Color.black;
            light.range = range;
            light.shadows = LightShadows.None;
            light.renderMode = LightRenderMode.ForceVertex;
        }

        private static VRCContactReceiver AddDepthReceiver(Transform parent, string name, string parameter, bool self, List<string> tags)
        {
            // 箱の +Z の面を奥に向ける。面からの近さ（Use Face Proximity）が、先端の深さに比例する。
            var go = Child(parent, name);
            go.transform.localRotation = Quaternion.Euler(0, 180, 0);
            var r = go.AddComponent<VRCContactReceiver>();
            r.shapeType = ContactBase.ShapeType.Box;
            r.useFaceProximity = true;
            r.size = new Vector3(EPSTags.DepthWidth, EPSTags.DepthWidth, EPSTags.DepthRange);
            r.position = new Vector3(0, 0, EPSTags.DepthRange * 0.5f);
            r.receiverType = ContactReceiver.ReceiverType.Proximity;
            r.allowSelf = self;
            r.allowOthers = !self;
            r.localOnly = false;
            r.collisionTags = tags;
            r.parameter = parameter;
            return r;
        }

        private static VRCContactReceiver AddSenseReceiver(Transform parent, string name, string parameter, bool self, float radius, List<string> tags)
        {
            // 受け手の向きはソケットと同じ（+Z が外向き）。相手の速さの Z 成分が、抜き差しの速さになる。
            var go = Child(parent, name);
            var r = go.AddComponent<VRCContactReceiver>();
            r.shapeType = ContactBase.ShapeType.Sphere;
            r.radius = radius;
            r.receiverType = ContactReceiver.ReceiverType.Proximity;
            r.allowSelf = self;
            r.allowOthers = !self;
            r.localOnly = false;
            r.collisionTags = tags;
            r.parameter = parameter;
            r.advancedParameters = ContactReceiver.AdvancedParameter.SenderVelocity | ContactReceiver.AdvancedParameter.SenderLocalPosition;
            return r;
        }

        private static VRCContactReceiver AddNearReceiver(Transform parent, string name, string parameter, bool self, List<string> tags)
        {
            var go = Child(parent, name);
            var r = go.AddComponent<VRCContactReceiver>();
            r.shapeType = ContactBase.ShapeType.Sphere;
            r.radius = EPSTags.AutoRadius;
            r.receiverType = ContactReceiver.ReceiverType.Proximity;
            r.allowSelf = self;
            r.allowOthers = !self;
            r.localOnly = true;
            r.collisionTags = tags;
            r.parameter = parameter;
            return r;
        }

        // ------------------------------------------------------------------
        // ソケット：オン・オフと旧方式のライト
        // ------------------------------------------------------------------
        private static void BuildSocketLayer(FxBuilder fx, SocketBuild s, Transform avatarRoot, bool anyLegacy)
        {
            var hasLegacy = s.legacy != null;
            if (!s.hasToggle && !hasLegacy) return;

            var containerPath = FxBuilder.PathOf(s.container.transform, avatarRoot);
            var legacyPath = hasLegacy ? FxBuilder.PathOf(s.legacy.transform, avatarRoot) : null;

            AnimationClip MakeClip(string name, bool on, bool legacy)
            {
                var clip = FxBuilder.Clip(name);
                FxBuilder.SetActive(clip, containerPath, on);
                if (hasLegacy) FxBuilder.SetActive(clip, legacyPath, legacy);
                return clip;
            }

            var sm = fx.Layer("EPS Socket " + s.index);
            AnimatorState off = null, on, onLegacy = null;
            if (s.hasToggle)
            {
                fx.Bool(s.parameter, s.component.defaultOn);
                off = fx.State(sm, "Off", MakeClip("EPS Socket " + s.index + " Off", false, false), 1, 0);
            }
            on = fx.State(sm, "On", MakeClip("EPS Socket " + s.index + " On", true, false), 2, 0);
            if (hasLegacy) onLegacy = fx.State(sm, "On (Legacy)", MakeClip("EPS Socket " + s.index + " On Legacy", true, true), 2, 1);
            sm.defaultState = off != null ? off : on;

            if (off != null)
            {
                if (hasLegacy)
                {
                    FxBuilder.Go(off, on, Cond.True(s.parameter), Cond.False(EPSNames.LegacyParameter));
                    FxBuilder.Go(off, onLegacy, Cond.True(s.parameter), Cond.True(EPSNames.LegacyParameter));
                    FxBuilder.Go(onLegacy, off, Cond.False(s.parameter));
                }
                else
                {
                    FxBuilder.Go(off, on, Cond.True(s.parameter));
                }
                FxBuilder.Go(on, off, Cond.False(s.parameter));
            }
            if (hasLegacy)
            {
                FxBuilder.Go(on, onLegacy, Cond.True(EPSNames.LegacyParameter));
                FxBuilder.Go(onLegacy, on, Cond.False(EPSNames.LegacyParameter));
            }
        }

        /// <summary>
        /// 旧方式がオンのあいだは、ソケットを 1 つだけ有効にする（ライトを拾うプラグは近くのライトを 4 個までしか見ないため）。
        /// パラメーターの値を見て動くので、メニュー以外（パラメータードライバーなど）で値が変わっても同じように働く。
        /// デュアルモードがオンのあいだは何もしない（もとの DPS と同じく、オンのソケットのライトを全部出す）。
        /// デュアルモードを切ったときに 2 つ以上オンなら、並びの先のソケットを残してほかをオフにする。
        /// </summary>
        private static void BuildExclusiveLayer(FxBuilder fx, List<SocketBuild> sockets, bool anyDual)
        {
            var toggles = sockets.Where(s => s.hasToggle).ToList();
            if (toggles.Count < 2) return;

            var sm = fx.Layer("EPS Exclusive");
            var idle = fx.State(sm, "Idle", null, 1, 0);
            sm.defaultState = idle;
            var row = 0;
            foreach (var s in toggles)
            {
                var st = fx.State(sm, "Only " + s.index, null, 2, row++);
                var driver = st.AddStateMachineBehaviour<VRCAvatarParameterDriver>();
                driver.localOnly = true;
                foreach (var other in toggles)
                {
                    if (other == s) continue;
                    driver.parameters.Add(new VRC_AvatarParameterDriver.Parameter
                    {
                        type = VRC_AvatarParameterDriver.ChangeType.Set,
                        name = other.parameter,
                        value = 0f,
                    });
                }
                var enter = new List<Cond> { Cond.True(IsLocal), Cond.True(EPSNames.LegacyParameter), Cond.True(s.parameter) };
                if (anyDual) enter.Add(Cond.False(EPSNames.DualParameter));
                FxBuilder.Any(sm, st, enter.ToArray());
                FxBuilder.Go(st, idle, Cond.False(s.parameter));
                FxBuilder.Go(st, idle, Cond.False(EPSNames.LegacyParameter));
                if (anyDual) FxBuilder.Go(st, idle, Cond.True(EPSNames.DualParameter));
            }
        }

        /// <summary>
        /// 自動モード：プラグが近づいたソケットを自動でオンにし、離れたらオフに戻す。
        /// ふだんは「EPS Auto」の層が 1 つだけを扱う。デュアルモードがオンのあいだは、ソケットごとの層（EPS Auto Dual）が
        /// それぞれを扱う（2 本のプラグが前穴と後穴に近づけば、両方オンになる）。検出の受け手のオン・オフは、どちらのときも「EPS Auto」の層が持つ。
        /// </summary>
        private static void BuildAutoLayer(FxBuilder fx, List<SocketBuild> sockets, Transform avatarRoot, bool anyDual)
        {
            var autos = sockets.Where(s => s.autoRoot != null).ToList();
            if (autos.Count == 0) return;

            AnimationClip Detectors(string name, bool on)
            {
                var clip = FxBuilder.Clip(name);
                foreach (var s in autos) FxBuilder.SetActive(clip, FxBuilder.PathOf(s.autoRoot.transform, avatarRoot), on);
                return clip;
            }

            var offClip = Detectors("EPS Auto Off", false);
            var onClip = Detectors("EPS Auto On", true);

            var sm = fx.Layer("EPS Auto");
            var off = fx.State(sm, "Off", offClip, 1, 0);
            var scan = fx.State(sm, "Scan", onClip, 2, 0);
            sm.defaultState = off;
            FxBuilder.Go(off, scan, Cond.True(IsLocal), Cond.True(EPSNames.AutoParameter));
            FxBuilder.Go(scan, off, Cond.False(EPSNames.AutoParameter));

            // デュアルモードの層を作るのは、自動で扱うソケットが 2 つ以上あるときだけ。
            // そのときは、デュアルモードがオンのあいだ「EPS Auto」の層は新しくソケットをつかまない（つかんでいるものは離れるまで持つ）。
            var dualLayers = anyDual && autos.Count >= 2;
            var row = 0;
            foreach (var s in autos)
            {
                foreach (var p in new[] { s.nearParamO, s.nearParamS })
                {
                    if (p != null) fx.Float(p);
                }
                AddAutoChain(fx, sm, off, scan, s, onClip, row++, dualLayers ? Cond.False(EPSNames.DualParameter) : (Cond?)null);
            }

            if (!dualLayers) return;
            foreach (var s in autos)
            {
                var dsm = fx.Layer("EPS Auto Dual " + s.index);
                var dOff = fx.State(dsm, "Off", null, 1, 0);
                var dScan = fx.State(dsm, "Scan", null, 2, 0);
                dsm.defaultState = dOff;
                FxBuilder.Go(dOff, dScan, Cond.True(IsLocal), Cond.True(EPSNames.AutoParameter), Cond.True(EPSNames.DualParameter));
                FxBuilder.Go(dScan, dOff, Cond.False(EPSNames.AutoParameter));
                FxBuilder.Go(dScan, dOff, Cond.False(EPSNames.DualParameter));
                AddAutoChain(fx, dsm, dOff, dScan, s, null, 0, null);
            }
        }

        /// <summary>
        /// 自動モードの、1 つのソケット分の流れ（近づく → オン → 離れる → オフ）。
        /// scan から入り、終わると scan に戻る。自動モードが切られたら off へ。
        /// </summary>
        private static void AddAutoChain(FxBuilder fx, AnimatorStateMachine sm, AnimatorState off, AnimatorState scan,
            SocketBuild s, Motion motion, int row, Cond? enterExtra)
        {
            const float enter = 0.4f;
            const float leave = 0.02f;

            // 時間待ちは「条件なしで時間だけ待つ遷移」に分けてある。
            // 終了時刻と条件を 1 つの遷移に両方付けると、条件はその時刻の 1 フレームでしか見られないため。
            var entering = fx.State(sm, "Hold (Enter) " + s.index, motion, 3, row);
            Drive(entering, s.parameter, true);
            var hold = fx.State(sm, "Hold " + s.index, motion, 4, row);
            var leaving = fx.State(sm, "Hold (Leaving) " + s.index, motion, 5, row);
            var release = fx.State(sm, "Release " + s.index, motion, 6, row);
            Drive(release, s.parameter, false);
            var blocked = fx.State(sm, "Manual Off " + s.index, motion, 7, row);

            var nears = new[] { s.nearParamO, s.nearParamS }.Where(p => p != null).ToList();
            foreach (var p in nears)
            {
                var conds = new List<Cond> { Cond.False(s.parameter), Cond.Greater(p, enter) };
                if (enterExtra.HasValue) conds.Add(enterExtra.Value);
                FxBuilder.Go(scan, entering, conds.ToArray());
            }
            // オンにした値が行き渡るまで待つ
            FxBuilder.GoAfter(entering, hold, 0.2f);

            var gone = nears.Select(p => Cond.Less(p, leave)).ToArray();
            // 自動モードが切られた → オフに戻す
            FxBuilder.Go(hold, release, Cond.False(EPSNames.AutoParameter));
            // 入っている間に手でオフにされた → 離れるまで再びオンにしない
            FxBuilder.Go(hold, blocked, Cond.False(s.parameter));
            // 離れた → 少し待って、戻ってこなければオフに戻す
            FxBuilder.Go(hold, leaving, gone);
            FxBuilder.Go(leaving, release, Cond.False(EPSNames.AutoParameter));
            FxBuilder.Go(leaving, blocked, Cond.False(s.parameter));
            foreach (var p in nears) FxBuilder.Go(leaving, hold, Cond.Greater(p, leave));
            FxBuilder.GoAfter(leaving, release, 0.2f);

            FxBuilder.Go(blocked, scan, gone);
            FxBuilder.Go(blocked, off, Cond.False(EPSNames.AutoParameter));
            FxBuilder.GoAfter(release, scan, 0.1f);
        }

        private static void Drive(AnimatorState state, string parameter, bool value)
        {
            var driver = state.AddStateMachineBehaviour<VRCAvatarParameterDriver>();
            driver.localOnly = true;
            driver.parameters.Add(new VRC_AvatarParameterDriver.Parameter
            {
                type = VRC_AvatarParameterDriver.ChangeType.Set,
                name = parameter,
                value = value ? 1f : 0f,
            });
        }

        // ------------------------------------------------------------------
        // ソケット：深さに合わせたブレンドシェイプ
        // ------------------------------------------------------------------
        private static void BuildDepthBlendShapes(BuildContext ctx, SocketBuild s, Transform avatarRoot, Transform generated)
        {
            var shapes = s.component.depthBlendShapes?.Where(IsValid).ToList();
            if (shapes == null || shapes.Count == 0) return;
            if (s.depthParamO == null && s.depthParamS == null) return;

            // 自分と他人の深さを足した値をパラメーターに入れる
            s.depthSum = "EPS/Depth/" + s.index;
            var sumClip = FxBuilder.Clip("EPS Depth " + s.index);
            FxBuilder.SetParameter(sumClip, s.depthSum, 1f);
            var sum = FxBuilder.DirectTree("EPS Depth Sum " + s.index);
            if (s.depthParamO != null) FxBuilder.AddDirect(sum, sumClip, s.depthParamO);
            if (s.depthParamS != null) FxBuilder.AddDirect(sum, sumClip, s.depthParamS);
            AddBlendTree(generated, "EPS Depth Sum " + s.index, sum);

            // ブレンドシェイプは、表情などほかの層より後ろ（優先される側）の層で動かす（0.4.0）。
            // これまでは MA Merge Blend Tree で入れていて、その層は FX の一番最初に置かれるため、
            // 表情の層が同じ形を動かしていると上書きされて動かなかった。
            // プラグが入っている間（深さが 0 より大きい間）だけ書き、抜けたら何も書かない状態に戻すので、
            // ふだんは表情の側がそのまま形を動かせる。
            //
            // 行ごとの「深さ → 値」は、始まり・終わりの深さで折れる線なので、すべての行の折れ目を並べた
            // 1 本の 1D ブレンドツリーで、行ごとの値をそのまま再現する（行をまとめる重みのパラメーターが要らない）。
            var rows = new List<(string path, string prop, float t0, float t1, float v0, float v1)>();
            foreach (var shape in shapes)
            {
                var t0 = Mathf.Clamp01(shape.startDepth / EPSTags.DepthRange);
                var t1 = Mathf.Clamp01(shape.endDepth / EPSTags.DepthRange);
                if (t1 <= t0) t1 = Mathf.Min(1f, t0 + 0.001f);
                if (t1 <= t0) t0 = t1 - 0.001f;
                rows.Add((FxBuilder.PathOf(shape.renderer.transform, avatarRoot), "blendShape." + shape.blendShape,
                    t0, t1, shape.startValue, shape.endValue));
            }
            var stops = new SortedSet<float> { 0f, 1f };
            foreach (var r in rows)
            {
                stops.Add(r.t0);
                stops.Add(r.t1);
            }
            var items = new List<(float, Motion)>();
            foreach (var t in stops)
            {
                var clip = FxBuilder.Clip("EPS Shape " + s.index + " @" + t.ToString("0.###"));
                foreach (var r in rows)
                {
                    var u = Mathf.Clamp01((t - r.t0) / Mathf.Max(r.t1 - r.t0, 1e-6f));
                    FxBuilder.SetFloat(clip, r.path, typeof(SkinnedMeshRenderer), r.prop, Mathf.Lerp(r.v0, r.v1, u));
                }
                items.Add((t, clip));
            }
            var tree = FxBuilder.Tree1D("EPS Shape " + s.index, s.depthSum, items.ToArray());
            var depthFx = new FxBuilder("EPS Depth " + s.index);
            depthFx.Float(s.depthSum);
            var sm = depthFx.Layer("EPS Depth " + s.index);
            var idle = depthFx.State(sm, "Idle", null, 1, 0);
            var active = depthFx.State(sm, "Active", tree, 1, 1);
            sm.defaultState = idle;
            FxBuilder.Go(idle, active, Cond.Greater(s.depthSum, 0.0005f));
            FxBuilder.Go(active, idle, Cond.Less(s.depthSum, 0.0005f));
            var go = Child(generated, "EPS Depth " + s.index);
            var merge = go.AddComponent<ModularAvatarMergeAnimator>();
            merge.animator = depthFx.controller;
            merge.layerType = VRCAvatarDescriptor.AnimLayerType.FX;
            merge.pathMode = MergeAnimatorPathMode.Absolute;
            // 何も書かない状態（Idle）が、Write Defaults で既定値を書いて表情を止めてしまわないよう、いつもオフにする
            merge.matchAvatarWriteDefaults = false;
            merge.deleteAttachedAnimator = false;
            merge.layerPriority = DepthLayerPriority;
        }

        /// <summary>深さのブレンドシェイプの層の並び。大きいほど後ろ（優先）。表情のギミックより後ろに置く。</summary>
        internal const int DepthLayerPriority = 100000;

        private static void AddBlendTree(Transform generated, string name, BlendTree tree)
        {
            var go = Child(generated, name);
            var merge = go.AddComponent<ModularAvatarMergeBlendTree>();
            merge.Motion = tree;
            merge.PathMode = MergeAnimatorPathMode.Absolute;
        }

        // ------------------------------------------------------------------
        // メニュー
        // ------------------------------------------------------------------
        private static void BuildMenu(Transform generated, EPSSettings settings, List<SocketBuild> sockets, bool anyAuto, bool anyDual, bool anyLegacy, bool anySound)
        {
            var toggles = sockets.Where(s => s.hasToggle).ToList();
            if (toggles.Count == 0 && !anyAuto && !anyDual && !anyLegacy && !anySound) return;

            var saved = settings != null && settings.saveState;
            var menuObj = Child(generated, "EPS Menu");
            var installer = menuObj.AddComponent<ModularAvatarMenuInstaller>();
            if (settings != null) installer.installTargetMenu = settings.installTarget;

            var top = menuObj.AddComponent<ModularAvatarMenuItem>();
            top.label = settings != null && !string.IsNullOrWhiteSpace(settings.menuName) ? settings.menuName : "EPS";
            top.MenuSource = SubmenuSource.Children;
            top.Control = new VRCExpressionsMenu.Control
            {
                name = top.label,
                type = VRCExpressionsMenu.Control.ControlType.SubMenu,
                icon = settings != null && settings.menuIcon != null ? settings.menuIcon : EPSBrand.Icon,
            };

            if (anyAuto) AddToggle(menuObj.transform, "自動", EPSNames.AutoParameter, null, saved, settings != null && settings.autoModeDefault, false);
            if (anyDual) AddToggle(menuObj.transform, "デュアル", EPSNames.DualParameter, null, saved, settings != null && settings.dualModeDefault, false);
            foreach (var s in toggles) AddToggle(menuObj.transform, s.menuName, s.parameter, s.component.menuIcon, saved, s.component.defaultOn, true);
            if (anyLegacy) AddToggle(menuObj.transform, "旧方式対応", EPSNames.LegacyParameter, null, saved, settings == null || settings.legacyDefault, true);
            if (anySound) AddToggle(menuObj.transform, "音", EPSNames.SoundParameter, null,
                settings == null || settings.soundSaved, settings == null || settings.soundDefault, true);
        }

        private static void AddToggle(Transform parent, string label, string parameter, Texture2D icon, bool saved, bool isDefault, bool synced)
        {
            var go = Child(parent, label);
            var item = go.AddComponent<ModularAvatarMenuItem>();
            item.label = label;
            item.MenuSource = SubmenuSource.MenuAsset;
            item.isSaved = saved;
            item.isSynced = synced;
            item.isDefault = isDefault;
            item.automaticValue = false;
            item.Control = new VRCExpressionsMenu.Control
            {
                name = label,
                type = VRCExpressionsMenu.Control.ControlType.Toggle,
                parameter = new VRCExpressionsMenu.Control.Parameter { name = parameter },
                value = 1f,
                icon = icon,
            };
        }

        // ------------------------------------------------------------------
        // 第 2 段階：Modular Avatar より後
        // ------------------------------------------------------------------
        public static void Finish(BuildContext ctx)
        {
            var state = ctx.GetState<EPSBuildState>();
            if (!state.active) return;
            var avatar = ctx.AvatarRootObject;

            foreach (var s in state.sockets) FinishSocket(s);
            foreach (var p in state.plugs) FinishPlug(ctx, p);

            RemoveComponents(avatar);
        }

        internal static float WorldScale(Transform t)
        {
            var s = t.lossyScale;
            var m = Mathf.Max(Mathf.Abs(s.x), Mathf.Abs(s.y), Mathf.Abs(s.z));
            return m < 1e-6f ? 1f : m;
        }

        private static void FinishSocket(SocketBuild s)
        {
            // ボーンへ移されたあとの大きさで、受け手の寸法をワールドのメートルに合わせる
            foreach (var r in new[] { s.senseO, s.senseS })
            {
                if (r == null) continue;
                r.radius = s.senseRadius / WorldScale(r.transform);
            }
            if (s.touch != null) s.touch.radius = s.touchRadius / WorldScale(s.touch.transform);
            foreach (var r in new[] { s.depthO, s.depthS })
            {
                if (r == null) continue;
                var scale = WorldScale(r.transform);
                r.size = new Vector3(EPSTags.DepthWidth, EPSTags.DepthWidth, EPSTags.DepthRange) / scale;
                r.position = new Vector3(0, 0, EPSTags.DepthRange * 0.5f) / scale;
            }
            foreach (var r in new[] { s.nearO, s.nearS })
            {
                if (r == null) continue;
                r.radius = EPSTags.AutoRadius / WorldScale(r.transform);
            }
        }

        // ------------------------------------------------------------------
        // 第 3 段階：ほかの道具（VRCFury など）の処理が済んだあと
        // ------------------------------------------------------------------
        private static readonly System.Text.RegularExpressions.Regex SpsSelfSuffix =
            new System.Text.RegularExpressions.Regex(@"/self/\d+$");

        /// <summary>
        /// VRCFury の SPS が「自分のアバターの中だけで通じるタグ」に付けている末尾（/self/番号）を集める。
        /// 番号はビルドのたびに VRCFury が決めるので、VRCFury が作った Contact から読み取る。
        /// </summary>
        private static List<string> FindSpsSelfSuffixes(GameObject avatar)
        {
            var result = new List<string>();
            foreach (var c in avatar.GetComponentsInChildren<ContactBase>(true))
            {
                if (c.collisionTags == null) continue;
                foreach (var tag in c.collisionTags)
                {
                    if (tag == null || !tag.StartsWith("SPS/")) continue;
                    var m = SpsSelfSuffix.Match(tag);
                    if (m.Success && !result.Contains(m.Value)) result.Add(m.Value);
                }
            }
            return result;
        }

        public static void Late(BuildContext ctx)
        {
            var state = ctx.GetState<EPSBuildState>();
            if (!state.active) return;
            var avatar = ctx.AvatarRootObject;
            var bones = BoneMap(avatar);

            var selfSuffixes = FindSpsSelfSuffixes(avatar);

            // 腰に付いた自分のプラグがあるか。方式は問わず、プラグの形のカプセル（TPS_Pen_Close）を出しているものを数える。
            // ボーンへの移動（MA・VRCFury）が済んだあとなので、親をたどれば付いている骨が分かる。
            var ownPlugOnHips = false;
            foreach (var sender in avatar.GetComponentsInChildren<VRCContactSender>(true))
            {
                if (sender.collisionTags == null || !sender.collisionTags.Contains(EPSTags.PlugClose)) continue;
                var at = sender.rootTransform != null ? sender.rootTransform : sender.transform;
                if (AttachBone(at, bones) == HumanBodyBones.Hips) ownPlugOnHips = true;
            }

            // ボーンへの移動（MA・VRCFury の Armature Link など）が済んだので、腰に付いたかを見直す（0.4.0）。
            // PCS の目標（<PCS Target>）は VRCFury の Armature Link で腰へ移るので、第 1 段階では腰と分からず、
            // 同じアバターの腰のプラグが、その中の前穴・後穴に入ってしまっていた。
            foreach (var s in state.sockets) RecheckHips(s, bones, state.selfId);

            foreach (var s in state.sockets) LateSocket(s, selfSuffixes, ownPlugOnHips);

            // 自分のアバターに SPS のソケット（VRCFury が作ったもの）があるか。EPS のソケットが出す Sender は数えない。
            var ownEps = new HashSet<VRCContactSender>(state.sockets.Where(s => s.spsSender != null).Select(s => s.spsSender));
            var ownSpsSockets = false;
            foreach (var sender in avatar.GetComponentsInChildren<VRCContactSender>(true))
            {
                if (ownEps.Contains(sender) || sender.collisionTags == null) continue;
                if (sender.collisionTags.Any(t => t != null && t.StartsWith(EPSTags.SocketPrefix) && SpsSelfSuffix.IsMatch(t))) ownSpsSockets = true;
            }
            foreach (var p in state.plugs) LatePlug(p, selfSuffixes, ownSpsSockets);

            KeepUnderHead(avatar, state);
        }

        /// <summary>
        /// 頭のボーンの下に置かれた EPS の部品を、装着者の視点でも縮ませない。
        ///
        /// VRChat は、装着者自身の視点では頭のボーンの拡大率をほぼ 0 にして、頭を隠す。
        /// その下にある Contact は、位置が頭のボーンの原点へ寄り、大きさもほぼ 0 になる。口のソケットでは、
        /// 装着者の画面でだけ、入口が頭の中へずれ、「自動」の検出範囲も点になる
        /// （ほかの人の画面では頭は縮まないので、そちらは正しく動く）。
        /// VRChat の VRC Head Chop に「縮めない（Scale Factor = 1）」と登録すると、その部品は元の位置・大きさのまま残る。
        /// ボーンへの移動（MA・VRCFury）が済んだあとで、頭の下にあるものだけを登録する。
        /// </summary>
        private static void KeepUnderHead(GameObject avatar, EPSBuildState state)
        {
            var animator = avatar.GetComponent<Animator>();
            if (animator == null || !animator.isHuman) return;
            var head = animator.GetBoneTransform(HumanBodyBones.Head);
            if (head == null) return;

            var targets = new List<Transform>();
            void Add(GameObject go)
            {
                if (go == null) return;
                var t = go.transform;
                if (t != head && t.IsChildOf(head) && !targets.Contains(t)) targets.Add(t);
            }
            foreach (var s in state.sockets)
            {
                Add(s.container);
                Add(s.autoRoot);
                Add(s.touchRoot);
            }
            foreach (var p in state.plugs) Add(p.container);
            if (targets.Count == 0) return;

            // 1 つの部品に登録できる数には限りがあるので、分けて作る。部品の数にも上限がある。
            const int perComponent = 32;
            var need = (targets.Count + perComponent - 1) / perComponent;
            var existing = avatar.GetComponentsInChildren<VRCHeadChop>(true).Length;
            if (existing + need > VRCHeadChop.MaxComponentCount)
            {
                Debug.LogWarning("[EPS] VRC Head Chop の数が上限（" + VRCHeadChop.MaxComponentCount + " 個）に達しているので、頭の下にある EPS の部品を登録できませんでした。"
                                 + "装着者の視点では、頭の下のソケットが正しく反応しないことがあります。");
                return;
            }
            var holder = Child(avatar.transform, "EPS_HeadChop");
            for (var i = 0; i < targets.Count; i += perComponent)
            {
                var chop = holder.AddComponent<VRCHeadChop>();
                chop.globalScaleFactor = 1f;
                chop.targetBones = targets.Skip(i).Take(perComponent).Select(t => new VRCHeadChop.HeadChopBone
                {
                    transform = t,
                    scaleFactor = 1f,
                    applyCondition = VRCHeadChop.HeadChopBone.ApplyCondition.AlwaysApply,
                }).ToArray();
            }
        }

        /// <summary>
        /// ソケットが最終的に腰に付いたかを、いまの親子関係で見直し、変わっていればタグを付け直す。
        /// 腰のソケット：「腰以外」の自分用のタグを出さない・自分のプラグは「腰以外」のものだけ拾う・SPS の場所のタグは hips。
        /// </summary>
        private static void RecheckHips(SocketBuild s, Dictionary<Transform, HumanBodyBones> bones, uint selfId)
        {
            if (s.root == null) return;
            var bone = AttachBone(s.root, bones);
            var hips = bone == HumanBodyBones.Hips;
            if (hips == s.onHips) return;
            s.onHips = hips;

            var notHipsSocket = EPSTags.SelfSocketNotHips(selfId);
            if (s.epsSender != null && s.allowSelf && s.epsSender.collisionTags != null)
            {
                if (hips) s.epsSender.collisionTags.Remove(notHipsSocket);
                else if (!s.epsSender.collisionTags.Contains(notHipsSocket)) s.epsSender.collisionTags.Add(notHipsSocket);
            }

            var from = hips ? EPSTags.SelfPlug(selfId) : EPSTags.SelfPlugNotHips(selfId);
            var to = hips ? EPSTags.SelfPlugNotHips(selfId) : EPSTags.SelfPlug(selfId);
            foreach (var r in new[] { s.senseS, s.depthS, s.nearS })
            {
                if (r == null || r.collisionTags == null) continue;
                for (var i = 0; i < r.collisionTags.Count; i++)
                {
                    if (r.collisionTags[i] == from) r.collisionTags[i] = to;
                }
            }

            s.spsChannelTags = new List<string> { EPSTags.SocketPublic };
            foreach (var ch in SpsChannels(bone)) s.spsChannelTags.Add(EPSTags.SocketPrefix + ch);
            Debug.Log("[EPS] ソケット「" + s.menuName + "」は、ほかの道具がボーンへ移したあとで " + (hips ? "腰" : "腰以外") + " に付いていたので、自分用のタグを付け直しました。");
        }

        private static void LateSocket(SocketBuild s, List<string> selfSuffixes, bool ownPlugOnHips)
        {
            // ---- SPS の入口の Sender：タグを仕上げる ----
            if (s.spsSender != null)
            {
                var tags = new List<string>();
                if (s.allowOthers) tags.AddRange(s.spsChannelTags);
                // 自分の SPS プラグ向け。SPS のプラグは、自分のソケットを「/self/番号」付きのタグでしか拾わない。
                if (s.allowSelf)
                {
                    foreach (var suffix in selfSuffixes)
                    {
                        foreach (var tag in s.spsChannelTags) tags.Add(tag + suffix);
                    }
                }
                if (tags.Count == 0)
                {
                    UnityEngine.Object.DestroyImmediate(s.spsSender.gameObject);
                    s.spsSender = null;
                }
                else
                {
                    if (s.shape == EPSSocketShape.Hole) tags.Add(EPSTags.FlagCollapse);
                    else if (s.shape == EPSSocketShape.Ring) tags.Add(EPSTags.FlagTwoway);
                    if (s.allowOthers && s.legacyAvailable)
                    {
                        tags.Add(EPSTags.LegacySocketRoot2);
                        tags.Add(EPSTags.LegacySocketRoot);
                    }
                    s.spsSender.collisionTags = tags.Distinct().Take(16).ToList();
                }
            }

            // ---- 旧方式（SPS1/2・TPS・DPS）のプラグ向け：ライト 2 個と、前方の目印 ----
            if (s.legacy != null)
            {
                var front = Child(s.legacy.transform, "Front");
                front.transform.localPosition = new Vector3(0, 0, EPSTags.LightFrontOffset);
                var frontSender = front.AddComponent<VRCContactSender>();
                frontSender.shapeType = ContactBase.ShapeType.Sphere;
                frontSender.radius = 0.001f;
                frontSender.collisionTags = new List<string> { EPSTags.LegacySocketFront };

                AddLegacyLight(Child(s.legacy.transform, "Light Root"), Vector3.zero,
                    s.shape == EPSSocketShape.Hole ? EPSTags.LightRangeHole : EPSTags.LightRangeRing);
                AddLegacyLight(Child(s.legacy.transform, "Light Front"), new Vector3(0, 0, EPSTags.LightFrontOffset),
                    EPSTags.LightRangeFront);
            }

            // ---- 自分の SPS・旧方式のプラグも、音・深さ・自動モードの検出に入れる ----
            // EPS のプラグは専用のタグ（腰のプラグは腰のソケットに届かないタグ）で拾っている。
            // SPS・旧方式のプラグが出すカプセル（TPS_Pen_Close）には、腰かどうかの区別が無い。
            // そこで、腰のソケットは「腰に付いた自分のプラグが 1 つも無いとき」だけ、このカプセルを拾う
            // （腰のプラグがあると、いつも腰のソケットのそばにあって、音や自動モードが勝手に反応するため）。
            if (!s.onHips || !ownPlugOnHips)
            {
                foreach (var r in new[] { s.senseS, s.depthS, s.nearS })
                {
                    if (r == null || r.collisionTags == null) continue;
                    if (!r.collisionTags.Contains(EPSTags.PlugClose)) r.collisionTags.Add(EPSTags.PlugClose);
                }
            }
        }
    }
}
