#if UNITY_EDITOR
// Easy Plug Socket (EPS)
// SPDX-License-Identifier: MIT

using System.Collections.Generic;
using System.Linq;
using nadena.dev.modular_avatar.core;
using UnityEditor;
using UnityEngine;
using VRC.SDK3.Avatars.Components;

namespace DeepBlue.EasyPlugSocket.Editor
{
    /// <summary>
    /// セットアップの画面。アバターを入れて、ソケットを置く部位と付ける機能を選び、「セットアップ」を押すと、
    /// ソケットが位置合わせ済みで入る。
    /// </summary>
    internal class EPSSetupWindow : EditorWindow
    {
        private const string RootName = "EPS";

        private GameObject _avatar;
        private int _presetIndex;   // 0 = 自動、1 = 骨から推定、2〜 = プリセット
        private readonly bool[] _spots = { true, false, true, true, false, false };
        private bool _addSound = true;
        private readonly bool[] _soundSpots = Enumerable.Repeat(true, EPSPresets.Spots.Length).ToArray();
        private bool _autoMode = true;
        private bool _legacy = true;
        private Vector2 _scroll;
        private string _message = "";
        private string _avatarMessage = "";

        [MenuItem("Tools/Easy Plug Socket/EPS セットアップ", priority = 1)]
        public static void Open()
        {
            var window = GetWindow<EPSSetupWindow>("EPS セットアップ");
            window.minSize = new Vector2(380, 460);
            window.TryPickAvatar();
            window.Show();
        }

        private void OnEnable()
        {
            TryPickAvatar();
        }

        private void OnSelectionChange()
        {
            if (_avatar == null) TryPickAvatar();
            Repaint();
        }

        private void TryPickAvatar()
        {
            if (_avatar != null) return;
            var go = Selection.activeGameObject;
            if (go != null && !EditorUtility.IsPersistent(go))
            {
                var d = go.GetComponentInParent<VRCAvatarDescriptor>(true);
                if (d != null) _avatar = d.gameObject;
            }
            if (_avatar == null)
            {
                var all = FindObjectsOfType<VRCAvatarDescriptor>();
                if (all.Length == 1) _avatar = all[0].gameObject;
            }
        }

        /// <summary>入れられたものから、アバター（VRC Avatar Descriptor の付いたオブジェクト）を探す。中の部品を入れてもよい。</summary>
        private void SetAvatar(GameObject picked)
        {
            _avatarMessage = "";
            if (picked == null)
            {
                _avatar = null;
                return;
            }
            if (EditorUtility.IsPersistent(picked))
            {
                _avatarMessage = "「" + picked.name + "」はプレハブのファイルです。シーン（ヒエラルキー）に置いたアバターを入れてください。";
                return;
            }
            var d = picked.GetComponentInParent<VRCAvatarDescriptor>(true);
            if (d == null)
            {
                _avatarMessage = "「" + picked.name + "」はアバターではありません（VRC Avatar Descriptor が見つかりません）。";
                return;
            }
            _avatar = d.gameObject;
            _message = "";
        }

        private void OnGUI()
        {
            _scroll = EditorGUILayout.BeginScrollView(_scroll);
            EPSGui.Logo();
            if (EPSBrand.Logo == null) EditorGUILayout.LabelField("Easy Plug Socket", EditorStyles.boldLabel);
            EPSGui.Note("アバターに EPS のソケット（受ける側）を入れます。アバターを入れ、置く部位と付ける機能を選んで「セットアップ」を押します。", MessageType.None);

            // ---- ① アバター ----
            EPSGui.Header("① アバター");
            var picked = (GameObject)EditorGUILayout.ObjectField(new GUIContent("アバター", "ヒエラルキーからドラッグ＆ドロップ、または右の丸いボタンから選びます。"), _avatar, typeof(GameObject), true);
            if (picked != _avatar) SetAvatar(picked);
            if (!string.IsNullOrEmpty(_avatarMessage)) EPSGui.Note(_avatarMessage, MessageType.Warning);
            if (_avatar == null)
            {
                EPSGui.Note("シーンにあるアバターを、上の欄にドラッグ＆ドロップしてください。", MessageType.Info);
                EditorGUILayout.EndScrollView();
                return;
            }

            var avatarObject = _avatar;
            var detected = EPSPresets.Detect(avatarObject);
            var names = new List<string>
            {
                "自動で選ぶ（" + (detected != null ? detected.name : "見つからないので骨から推定") + "）",
                "骨の位置から推定",
            };
            names.AddRange(EPSPresets.All.Select(p => p.name));
            _presetIndex = EditorGUILayout.Popup(new GUIContent("位置のプリセット", "アバターごとの、ソケットの位置と向きです。"), Mathf.Clamp(_presetIndex, 0, names.Count - 1), names.ToArray());

            // ---- ② ソケットを置く部位 ----
            EPSGui.Header("② ソケットを置く部位");
            EditorGUILayout.BeginHorizontal();
            for (var i = 0; i < EPSPresets.Spots.Length; i++)
            {
                _spots[i] = GUILayout.Toggle(_spots[i], EPSPresets.SpotLabel(EPSPresets.Spots[i]), "Button");
            }
            EditorGUILayout.EndHorizontal();

            // ---- ③ 追加する機能 ----
            EPSGui.Header("③ 追加する機能");
            _addSound = EditorGUILayout.ToggleLeft(new GUIContent("水音を付ける", "抜き差しの動きに合わせて音を鳴らします（EPS Sound）。"), _addSound);
            using (new EditorGUI.DisabledScope(!_addSound))
            {
                const int spotsPerRow = 3;
                for (var rowStart = 0; rowStart < EPSPresets.Spots.Length; rowStart += spotsPerRow)
                {
                    EditorGUILayout.BeginHorizontal();
                    GUILayout.Space(18);
                    var rowEnd = Mathf.Min(rowStart + spotsPerRow, EPSPresets.Spots.Length);
                    for (var i = rowStart; i < rowEnd; i++)
                    {
                        _soundSpots[i] = GUILayout.Toggle(_soundSpots[i], EPSPresets.SpotLabel(EPSPresets.Spots[i]), GUILayout.Width(64));
                    }
                    GUILayout.FlexibleSpace();
                    EditorGUILayout.EndHorizontal();
                }
            }
            EditorGUILayout.LabelField("② で選んだ部位に水音の設定が適用されます。", EditorStyles.miniLabel);
            _autoMode = EditorGUILayout.ToggleLeft(new GUIContent("部位の自動切り替えを付ける", "メニューに「自動」を足します。オンのあいだ、プラグが近づいた部位のソケットを自動でオンにします。"), _autoMode);
            _legacy = EditorGUILayout.ToggleLeft(new GUIContent("旧方式のプラグに対応する", "SPS1/2・TPS・DPS のプラグ向けにライトを付けます。ライトが付くので Performance Rank が下がります。"), _legacy);

            var animator = avatarObject.GetComponent<Animator>();
            var humanoid = animator != null && animator.isHuman;
            if (!humanoid)
            {
                EPSGui.Note("Humanoid のアバターではないので、位置の自動合わせはできません。右クリックの「Easy Plug Socket > EPS Socket を追加」で、ソケットを手で置いてください。", MessageType.Warning);
            }

            EditorGUILayout.Space();
            using (new EditorGUI.DisabledScope(!humanoid || !_spots.Any(x => x)))
            {
                if (GUILayout.Button("セットアップ", GUILayout.Height(30)))
                {
                    var soundSpots = new bool[_spots.Length];
                    for (var i = 0; i < soundSpots.Length; i++) soundSpots[i] = _addSound && _soundSpots[i];
                    _message = AddSockets(avatarObject, SelectedPreset(detected), _spots, soundSpots, _autoMode, _legacy);
                }
            }

            if (!string.IsNullOrEmpty(_message)) EPSGui.Note(_message, MessageType.Info);

            EditorGUILayout.Space();
            EPSGui.Note("入れたソケットは、ヒエラルキーの「EPS」の下にあります。選ぶと、シーンの移動・回転ツールで位置を直せます。"
                                    + "アップロードのときに、Contact・アニメーター・メニューが自動で作られます。シーンのアバターは書き換わりません。", MessageType.None);
            EditorGUILayout.EndScrollView();
        }

        // ------------------------------------------------------------------
        // ソケット
        // ------------------------------------------------------------------
        private AvatarPreset SelectedPreset(AvatarPreset detected)
        {
            if (_presetIndex == 0) return detected;
            if (_presetIndex == 1) return null;
            return EPSPresets.All[Mathf.Clamp(_presetIndex - 2, 0, EPSPresets.All.Length - 1)];
        }

        /// <summary>音を、全部の部位に付ける・付けないで指定する呼び方。</summary>
        internal static string AddSockets(GameObject avatar, AvatarPreset preset, bool[] spots, bool addSound, bool autoMode, bool legacy)
        {
            return AddSockets(avatar, preset, spots, spots.Select(_ => addSound).ToArray(), autoMode, legacy);
        }

        /// <summary>
        /// アバターにソケットを入れる（すでにあるものは位置だけ合わせ直す）。spots と soundSpots は 口・胸・前穴・後穴・右手・左手 の順。
        /// soundSpots は、その部位に水音（EPS Sound）を付けるかどうか。preset が null のときは、骨の位置から推定する。
        /// </summary>
        internal static string AddSockets(GameObject avatar, AvatarPreset preset, bool[] spots, bool[] soundSpots, bool autoMode, bool legacy)
        {
            var animator = avatar.GetComponent<Animator>();
            var root = avatar.transform.Find(RootName);
            if (root == null)
            {
                var go = new GameObject(RootName);
                Undo.RegisterCreatedObjectUndo(go, "EPS セットアップ");
                go.transform.SetParent(avatar.transform, false);
                root = go.transform;
            }
            var settings = root.GetComponent<EPSSettings>();
            if (settings == null) settings = Undo.AddComponent<EPSSettings>(root.gameObject);
            Undo.RecordObject(settings, "EPS セットアップ");
            using (var serializedSettings = new SerializedObject(settings))
            {
                serializedSettings.FindProperty(nameof(EPSSettings.autoModeAvailable)).boolValue = autoMode;
                serializedSettings.FindProperty(nameof(EPSSettings.legacyAvailable)).boolValue = legacy;
                serializedSettings.ApplyModifiedProperties();
            }

            var added = new List<string>();
            var moved = new List<string>();
            var withSound = new List<string>();
            var missingBones = new List<string>();
            for (var i = 0; i < EPSPresets.Spots.Length && i < spots.Length; i++)
            {
                if (!spots[i]) continue;
                var kind = EPSPresets.Spots[i];
                var boneReference = EPSPresets.SpotBone(kind);
                if (kind == EPSSocketKind.Chest && animator.GetBoneTransform(boneReference) == null)
                    boneReference = HumanBodyBones.Spine;
                var label = EPSPresets.SpotLabel(kind);
                if (animator.GetBoneTransform(boneReference) == null ||
                    !EPSPresets.Resolve(avatar, preset, kind, out var position, out var rotation))
                {
                    missingBones.Add(label);
                    continue;
                }

                var id = EPSPresets.SpotId(kind);
                var existing = root.Find(id);
                GameObject socketObject;
                if (existing != null)
                {
                    socketObject = existing.gameObject;
                    Undo.RecordObject(socketObject.transform, "EPS セットアップ");
                    moved.Add(label);
                    // 以前の版が付けた名前（「前」「後ろ」）は、いまの表記（「前穴」「後穴」）に直す
                    var old = socketObject.GetComponent<EPSSocket>();
                    if (old != null && EPSSocket.IsOldDefaultName(old.kind, old.displayName))
                    {
                        Undo.RecordObject(old, "EPS セットアップ");
                        using var serializedSocket = new SerializedObject(old);
                        serializedSocket.FindProperty(nameof(EPSSocket.displayName)).stringValue = label;
                        serializedSocket.ApplyModifiedProperties();
                    }
                }
                else
                {
                    socketObject = new GameObject(id);
                    Undo.RegisterCreatedObjectUndo(socketObject, "EPS セットアップ");
                    socketObject.transform.SetParent(root, false);
                    added.Add(label);
                }
                socketObject.transform.SetPositionAndRotation(position, rotation);

                var proxy = socketObject.GetComponent<ModularAvatarBoneProxy>();
                if (proxy == null) proxy = Undo.AddComponent<ModularAvatarBoneProxy>(socketObject);
                Undo.RecordObject(proxy, "EPS セットアップ");
                using (var serializedProxy = new SerializedObject(proxy))
                {
                    serializedProxy.FindProperty(nameof(ModularAvatarBoneProxy.boneReference)).intValue = (int)boneReference;
                    serializedProxy.FindProperty(nameof(ModularAvatarBoneProxy.subPath)).stringValue = "";
                    serializedProxy.FindProperty(nameof(ModularAvatarBoneProxy.attachmentMode)).intValue =
                        (int)BoneProxyAttachmentMode.AsChildKeepWorldPose;
                    serializedProxy.ApplyModifiedProperties();
                }
                proxy.ResolveReferences();

                var socket = socketObject.GetComponent<EPSSocket>();
                if (socket == null)
                {
                    socket = Undo.AddComponent<EPSSocket>(socketObject);
                    Undo.RecordObject(socket, "EPS セットアップ");
                    using var serializedSocket = new SerializedObject(socket);
                    serializedSocket.FindProperty(nameof(EPSSocket.displayName)).stringValue = label;
                    serializedSocket.FindProperty(nameof(EPSSocket.parameterId)).stringValue = id;
                    serializedSocket.FindProperty(nameof(EPSSocket.kind)).intValue = (int)kind;
                    serializedSocket.ApplyModifiedProperties();
                }

                var addSound = soundSpots != null && i < soundSpots.Length && soundSpots[i];
                var sound = socketObject.GetComponent<EPSSound>();
                if (addSound && sound == null) Undo.AddComponent<EPSSound>(socketObject);
                else if (!addSound && sound != null) Undo.DestroyObjectImmediate(sound);
                if (addSound) withSound.Add(label);
            }

            var presetName = preset != null ? "プリセット「" + preset.name + "」" : "骨の位置からの推定";
            Selection.activeGameObject = root.gameObject;
            SceneView.RepaintAll();
            return (added.Count + moved.Count > 0 ? presetName + "で配置しました。" : "配置できる部位がありませんでした。")
                   + (missingBones.Count > 0 ? " ボーンが見つからない部位：" + string.Join("・", missingBones) + "。" : "")
                   + (added.Count > 0 ? " 追加：" + string.Join("・", added) + "。" : "")
                   + (moved.Count > 0 ? " 位置を合わせ直し：" + string.Join("・", moved) + "。" : "")
                   + (withSound.Count > 0 ? " 水音：" + string.Join("・", withSound) + "。" : " 水音：なし。")
                   + " 紫の輪が入口、黄緑の矢印がプラグの入ってくる向きです。";
        }
    }
}
#endif
