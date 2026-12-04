#if UNITY_EDITOR
// Easy Plug Socket (EPS)
// SPDX-License-Identifier: MIT
//
// このファイルにあるアバターごとの位置の数値と、Generic（骨の位置から求める）の計算式は、
// 「Penetration Contact System (PCS)」の PCSConfigurator.cs に由来します。PCS のそのファイルは MIT ライセンスです。
//
//   MIT License (MIT)
//   Copyright © 2023, Dismay Custom
//
//   Permission is hereby granted, free of charge, to any person obtaining a copy of this
//   software and associated documentation files (the "Software"), to deal in the Software
//   without restriction, including without limitation the rights to use, copy, modify, merge,
//   publish, distribute, sublicense, and/or sell copies of the Software, and to permit persons to
//   whom the Software is furnished to do so, subject to the following conditions:
//
//   The above copyright notice and this permission notice shall be included in all copies or
//   substantial portions of the Software.

using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEngine;

namespace DeepBlue.EasyPlugSocket.Editor
{
    /// <summary>1 か所分の位置と向き（アバターが原点・正面 +Z・大きさ 1 のときのワールド座標）。</summary>
    internal struct SpotPose
    {
        public Vector3 position;
        public Vector3 euler;

        public SpotPose(float y, float z, float pitch)
        {
            position = new Vector3(0f, y, z);
            euler = new Vector3(pitch, 0f, 0f);
        }
    }

    internal class AvatarPreset
    {
        public string name;
        public string[] keywords;
        public SpotPose mouth, chest, front, back;

        public SpotPose Get(EPSSocketKind kind)
        {
            switch (kind)
            {
                case EPSSocketKind.Mouth: return mouth;
                case EPSSocketKind.Chest: return chest;
                case EPSSocketKind.Front: return front;
                default: return back;
            }
        }
    }

    internal static class EPSPresets
    {
        // 向き（X 軸まわりの角度）：胸 80°、前穴 90°、後穴 100° は全アバター共通。口だけアバターごとに違う。
        private const float ChestPitch = 80f;
        private const float FrontPitch = 90f;
        private const float BackPitch = 100f;

        // Shinano の調整済みソケットを右手ボーンのローカル座標で記録した共通の初期値。
        private static readonly Vector3 RightHandLocalPosition = new Vector3(-0.00613216963f, 0.05167708f, -0.03631482f);
        private static readonly Quaternion RightHandLocalRotation = new Quaternion(2.92525988e-6f, 0.7285587f, -2.87502371e-6f, 0.684983432f);

        private static AvatarPreset P(string name, string[] keywords,
            float mouthY, float mouthZ, float mouthPitch,
            float chestY, float chestZ, float frontY, float frontZ, float backY, float backZ)
        {
            return new AvatarPreset
            {
                name = name,
                keywords = keywords,
                mouth = new SpotPose(mouthY, mouthZ, mouthPitch),
                chest = new SpotPose(chestY, chestZ, ChestPitch),
                front = new SpotPose(frontY, frontZ, FrontPitch),
                back = new SpotPose(backY, backZ, BackPitch),
            };
        }

        public static readonly AvatarPreset[] All =
        {
            P("Airi", new[] { "airi", "愛莉" }, 1.085f, 0.087f, 0f, 0.93f, 0.105f, 0.663f, 0.028f, 0.67f, -0.002f),
            P("Anon", new[] { "anon", "あのん" }, 1.13f, 0.078f, 30f, 0.965f, 0.093f, 0.663f, 0.035f, 0.665f, -0.02f),
            P("Aria", new[] { "aria", "アリア" }, 1.105f, 0.093f, 23f, 0.945f, 0.12f, 0.65f, 0.045f, 0.66f, -0.009f),
            P("Chiffon", new[] { "chiffon", "シフォン" }, 1.002f, 0.038f, 0f, 0.86f, 0.065f, 0.59f, -0.001f, 0.598f, -0.04f),
            P("Chocolat", new[] { "chocolat", "ショコラ" }, 1.006f, 0.034f, 15f, 0.84f, 0.06f, 0.585f, -0.008f, 0.593f, -0.034f),
            P("Eyo", new[] { "eyo", "イヨ" }, 1.17f, 0.07f, 25f, 0.99f, 0.11f, 0.673f, 0.013f, 0.68f, -0.04f),
            P("Ichigo", new[] { "ichigo", "いちご" }, 1.005f, 0.06f, 15f, 0.84f, 0.1f, 0.635f, 0.025f, 0.64f, -0.01f),
            P("Imeris", new[] { "imeris", "イメリス" }, 1.22f, 0.0655f, 28f, 1.02f, 0.13f, 0.699f, 0.0105f, 0.705f, -0.034f),
            P("Karin", new[] { "karin", "カリン" }, 1.061f, 0.052f, 28f, 0.905f, 0.063f, 0.607f, 0.0115f, 0.612f, -0.027f),
            P("Kikyo", new[] { "kikyo", "桔梗" }, 1.187f, 0.0745f, 23f, 1.02f, 0.08f, 0.6825f, 0.0185f, 0.69f, -0.03f),
            P("Lasyusha", new[] { "lasyusha", "ラシューシャ" }, 1.395f, 0.065f, 0f, 1.2f, 0.1f, 0.865f, 0.025f, 0.875f, -0.032f),
            P("Leefa", new[] { "leefa", "リーファ" }, 1.104f, 0.0755f, 25f, 0.95f, 0.083f, 0.654f, 0.0215f, 0.656f, -0.024f),
            P("Lime", new[] { "lime", "ライム" }, 1.1205f, 0.039f, 28f, 0.955f, 0.0555f, 0.652f, -0.0045f, 0.66f, -0.0475f),
            P("Mafuyu", new[] { "mafuyu", "真冬", "まふゆ" }, 1.135f, 0.0665f, 15f, 0.955f, 0.1f, 0.675f, 0.0165f, 0.678f, -0.0191f),
            P("Manuka", new[] { "manuka", "マヌカ" }, 1.092f, 0.072f, 30f, 0.945f, 0.1f, 0.672f, 0.0225f, 0.68f, -0.014f),
            P("Maya", new[] { "maya", "舞夜" }, 1.119f, 0.11f, 25f, 0.95f, 0.12f, 0.653f, 0.035f, 0.66f, 0.002f),
            P("Milfy", new[] { "milfy", "ミルフィ" }, 1.08f, 0.064f, 15f, 0.915f, 0.105f, 0.643f, 0.0185f, 0.65f, -0.0145f),
            P("Milltina", new[] { "milltina", "ミルティナ" }, 1.02f, 0.06f, 20f, 0.83f, 0.095f, 0.59f, 0.024f, 0.6f, -0.0255f),
            P("Mizuki", new[] { "mizuki", "瑞希" }, 1.258f, 0.094f, 0f, 1.08f, 0.123f, 0.76f, 0.0445f, 0.766f, -0.0035f),
            P("Moe", new[] { "moe", "萌" }, 1.219f, 0.088f, 23f, 1.038f, 0.125f, 0.717f, 0.03f, 0.723f, -0.02f),
            P("Mophira", new[] { "mophira", "モフィラ" }, 1.218f, 0.11f, 25f, 1.03f, 0.14f, 0.717f, 0.055f, 0.745f, 0.005f),
            P("Rindo", new[] { "rindo", "竜胆" }, 1.1265f, 0.076f, 25f, 0.97f, 0.075f, 0.6685f, 0.036f, 0.678f, -0.015f),
            P("RunaRobotic", new[] { "runarobotic", "runa", "ルーナ" }, 1.188f, 0.05f, 30f, 1.035f, 0.075f, 0.685f, 0.005f, 0.685f, -0.05f),
            P("Rurune", new[] { "rurune", "ルルネ" }, 1.202f, 0.095f, 0f, 1.0282f, 0.118f, 0.72f, 0.042f, 0.725f, -0.0055f),
            P("Shinano", new[] { "shinano", "しなの" }, 1.14f, 0.067f, 20f, 0.96f, 0.0875f, 0.67f, 0.0124f, 0.685f, -0.0355f),
            P("Sio", new[] { "sio", "しお" }, 1.2f, 0.045f, 20f, 1.03f, 0.085f, 0.726f, -0.01f, 0.74f, -0.05f),
            P("Selestia", new[] { "selestia", "セレスティア" }, 1.124f, 0.078f, 25f, 0.96f, 0.1f, 0.67f, 0.03f, 0.68f, -0.02f),
            P("Shinra", new[] { "shinra", "森羅" }, 1.295f, 0.07f, 20f, 1.09f, 0.1f, 0.7495f, 0f, 0.756f, -0.05f),
            P("UltimateKissMa", new[] { "ultimatekissma", "kissma", "キスマ" }, 1.115f, 0.065f, 25f, 0.95f, 0.098f, 0.644f, 0.017f, 0.645f, -0.03f),
            P("Uruki", new[] { "uruki", "うるき" }, 1.135f, 0.085f, 15f, 0.96f, 0.11f, 0.675f, 0.018f, 0.686f, -0.02f),
            P("Uzuki", new[] { "uzuki", "卯月" }, 1.13f, 0.055f, 23f, 0.975f, 0.1035f, 0.702f, 0.035f, 0.705f, -0.006f),
            P("Velle", new[] { "velle", "ヴェール" }, 1.194f, 0.0835f, 30f, 1.02f, 0.11f, 0.698f, 0.025f, 0.712f, -0.018f),
            P("Wolferia", new[] { "wolferia", "ウルフェリア" }, 1.196f, 0.085f, 23f, 1f, 0.12f, 0.688f, 0.0125f, 0.69f, -0.03f),
        };

        public static readonly EPSSocketKind[] Spots = {
            EPSSocketKind.Mouth, EPSSocketKind.Chest, EPSSocketKind.Front, EPSSocketKind.Back,
            EPSSocketKind.RightHand, EPSSocketKind.LeftHand,
        };

        public static string SpotLabel(EPSSocketKind kind)
        {
            switch (kind)
            {
                case EPSSocketKind.Mouth: return "口";
                case EPSSocketKind.Chest: return "胸";
                case EPSSocketKind.Front: return "前穴";
                case EPSSocketKind.Back: return "後穴";
                case EPSSocketKind.Hand: return "手";
                case EPSSocketKind.RightHand: return "右手";
                case EPSSocketKind.LeftHand: return "左手";
                default: return "その他";
            }
        }

        public static string SpotId(EPSSocketKind kind)
        {
            return kind.ToString();
        }

        public static HumanBodyBones SpotBone(EPSSocketKind kind)
        {
            switch (kind)
            {
                case EPSSocketKind.Mouth: return HumanBodyBones.Head;
                case EPSSocketKind.Chest: return HumanBodyBones.Chest;
                case EPSSocketKind.RightHand: return HumanBodyBones.RightHand;
                case EPSSocketKind.LeftHand: return HumanBodyBones.LeftHand;
                default: return HumanBodyBones.Hips;
            }
        }

        /// <summary>アバターやメッシュ、モデルのファイルの名前から、合うプリセットを探す。</summary>
        public static AvatarPreset Detect(GameObject avatar)
        {
            if (avatar == null) return null;
            var names = new List<string> { avatar.name };
            var animator = avatar.GetComponent<Animator>();
            if (animator != null && animator.avatar != null)
            {
                names.Add(animator.avatar.name);
                names.Add(AssetDatabase.GetAssetPath(animator.avatar));
            }
            foreach (var smr in avatar.GetComponentsInChildren<SkinnedMeshRenderer>(true).Take(40))
            {
                if (smr.sharedMesh == null) continue;
                names.Add(AssetDatabase.GetAssetPath(smr.sharedMesh));
            }
            var source = PrefabUtility.GetCorrespondingObjectFromOriginalSource(avatar);
            if (source != null) names.Add(AssetDatabase.GetAssetPath(source));

            var tokens = new HashSet<string>();
            var joined = new List<string>();
            foreach (var n in names)
            {
                if (string.IsNullOrEmpty(n)) continue;
                joined.Add(n.ToLowerInvariant());
                foreach (Match m in Regex.Matches(n, "[A-Za-z]+")) tokens.Add(m.Value.ToLowerInvariant());
            }

            AvatarPreset best = null;
            var bestScore = 0;
            foreach (var preset in All)
            {
                var score = 0;
                foreach (var k in preset.keywords)
                {
                    var ascii = k.All(c => c < 128);
                    if (ascii)
                    {
                        // 短い英字は、単語として一致したときだけ数える（"Variant" の中の "aria" などを拾わないため）
                        if (tokens.Contains(k)) score += 10 + k.Length;
                        else if (k.Length >= 6 && joined.Any(j => j.Contains(k))) score += k.Length;
                    }
                    else if (joined.Any(j => j.Contains(k)))
                    {
                        score += 10 + k.Length;
                    }
                }
                if (score > bestScore)
                {
                    bestScore = score;
                    best = preset;
                }
            }
            return best;
        }

        /// <summary>プリセットが無いアバター向け：骨の位置からおおよその場所を求める。</summary>
        public static bool Generic(GameObject avatar, EPSSocketKind kind, out Vector3 worldPosition, out Quaternion worldRotation)
        {
            worldPosition = Vector3.zero;
            worldRotation = Quaternion.identity;
            var animator = avatar.GetComponent<Animator>();
            if (animator == null || !animator.isHuman) return false;
            var root = avatar.transform;
            var head = animator.GetBoneTransform(HumanBodyBones.Head);
            var neck = animator.GetBoneTransform(HumanBodyBones.Neck);
            var chest = animator.GetBoneTransform(HumanBodyBones.Chest);
            var spine = animator.GetBoneTransform(HumanBodyBones.Spine);
            var hips = animator.GetBoneTransform(HumanBodyBones.Hips);
            var leg = animator.GetBoneTransform(HumanBodyBones.LeftUpperLeg);
            var up = root.up;
            var forward = root.forward;
            var scale = EPSBuilder.WorldScale(root);

            switch (kind)
            {
                case EPSSocketKind.Mouth:
                {
                    if (head == null) return false;
                    var d = neck != null ? Vector3.Distance(neck.position, head.position) : 0.08f * scale;
                    worldPosition = head.position + forward * d;
                    worldRotation = root.rotation;
                    return true;
                }
                case EPSSocketKind.Chest:
                {
                    if (chest == null) chest = spine;
                    if (chest == null) return false;
                    var d = spine != null && spine != chest ? Vector3.Distance(spine.position, chest.position) : 0.1f * scale;
                    worldPosition = chest.position + up * (d / 1.3f) + forward * (d / 1.2f);
                    worldRotation = root.rotation * Quaternion.Euler(ChestPitch, 0, 0);
                    return true;
                }
                case EPSSocketKind.RightHand:
                case EPSSocketKind.LeftHand:
                {
                    var hand = animator.GetBoneTransform(SpotBone(kind));
                    if (hand == null) return false;
                    worldPosition = hand.position;
                    worldRotation = hand.rotation;
                    if (kind == EPSSocketKind.RightHand)
                    {
                        worldPosition = hand.TransformPoint(RightHandLocalPosition);
                        worldRotation = hand.rotation * RightHandLocalRotation;
                    }
                    return true;
                }
                case EPSSocketKind.Front:
                case EPSSocketKind.Back:
                {
                    if (hips == null) return false;
                    var d = leg != null ? Vector3.Distance(hips.position, leg.position) : 0.08f * scale;
                    var z = kind == EPSSocketKind.Front ? 0.02f : -0.05f;
                    worldPosition = hips.position - up * (d * 1.25f) + forward * (z * scale);
                    worldRotation = root.rotation * Quaternion.Euler(kind == EPSSocketKind.Front ? FrontPitch : BackPitch, 0, 0);
                    return true;
                }
            }
            return false;
        }

        /// <summary>プリセット（無ければ骨から推定）で、ワールドでの位置と向きを求める。</summary>
        public static bool Resolve(GameObject avatar, AvatarPreset preset, EPSSocketKind kind, out Vector3 worldPosition, out Quaternion worldRotation)
        {
            if (preset != null && kind != EPSSocketKind.RightHand && kind != EPSSocketKind.LeftHand)
            {
                var pose = preset.Get(kind);
                worldPosition = avatar.transform.TransformPoint(pose.position);
                worldRotation = avatar.transform.rotation * Quaternion.Euler(pose.euler);
                return true;
            }
            return Generic(avatar, kind, out worldPosition, out worldRotation);
        }
    }
}
#endif
