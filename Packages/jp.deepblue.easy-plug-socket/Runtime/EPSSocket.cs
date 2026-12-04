// Easy Plug Socket (EPS)
// SPDX-License-Identifier: MIT

using System;
using System.Collections.Generic;
using UnityEngine;
using VRC.SDKBase;

namespace DeepBlue.EasyPlugSocket
{
    /// <summary>ソケットを置く場所の種類。音の種類と、形の自動判定に使う。</summary>
    public enum EPSSocketKind
    {
        [InspectorName("口")] Mouth = 0,
        [InspectorName("胸")] Chest = 1,
        /// <summary>前穴。</summary>
        [InspectorName("前穴")] Front = 2,
        /// <summary>後穴。</summary>
        [InspectorName("後穴")] Back = 3,
        [InspectorName("手")] Hand = 4,
        [InspectorName("その他")] Other = 5,
        [InspectorName("右手")] RightHand = 6,
        [InspectorName("左手")] LeftHand = 7,
    }

    /// <summary>ソケットの形。</summary>
    public enum EPSSocketShape
    {
        /// <summary>場所の種類から決める（口・前穴・後穴は穴、それ以外は輪）。</summary>
        Auto = 0,
        /// <summary>穴。入った先は見えなくなる。</summary>
        Hole = 1,
        /// <summary>輪。どちら側からも通り抜ける。</summary>
        Ring = 2,
        /// <summary>輪。外側（+Z 側）からだけ通り抜ける。</summary>
        RingOneWay = 3,
    }

    /// <summary>深さに合わせて動かすブレンドシェイプ。</summary>
    [Serializable]
    public class EPSDepthBlendShape
    {
        public SkinnedMeshRenderer renderer;
        public string blendShape = "";
        [Tooltip("動き始める深さ（メートル）。")]
        public float startDepth = 0f;
        [Tooltip("動き終わる深さ（メートル）。")]
        public float endDepth = 0.1f;
        [Range(0, 100)] public float startValue = 0f;
        [Range(0, 100)] public float endValue = 100f;
    }

    /// <summary>
    /// ソケット（受ける側）。このオブジェクトの原点が入口、+Z が外向き（入口から出ていく向き）。
    /// シーンの黄緑の矢印は、その逆（プラグが入ってくる向き）を指す。
    /// </summary>
    [AddComponentMenu("Easy Plug Socket/EPS Socket")]
    [DisallowMultipleComponent]
    public class EPSSocket : MonoBehaviour, IEditorOnly
    {
        /// <summary>ソケットのオン・オフを持つパラメーターの名前の先頭。</summary>
        public const string ParameterPrefix = "EPS/Socket/";

        [Tooltip("メニューに出る名前。空のときはオブジェクトの名前を使います。")]
        public string displayName = "";

        [Tooltip("パラメーターの名前に使う英数字の ID。アバターの中で重ならないようにします。空のときはセットアップ時に自動で付きます。")]
        public string parameterId = "";

        public EPSSocketKind kind = EPSSocketKind.Other;
        public EPSSocketShape shape = EPSSocketShape.Auto;

        [Tooltip("オンのとき、メニューにこのソケットのオン・オフを足します。オフのときは常に有効です。")]
        public bool addMenuToggle = true;

        [Tooltip("アバターを読み込んだときの初期状態。")]
        public bool defaultOn = false;

        [Tooltip("自動モードの対象にします（プラグが近づくと自動でオンになります）。")]
        public bool autoMode = true;

        [Tooltip("自分のアバターのプラグに反応します。")]
        public bool allowSelf = true;

        [Tooltip("ほかの人のプラグに反応します。")]
        public bool allowOthers = true;

        public Texture2D menuIcon;

        [Tooltip("プラグの深さに合わせて動かすブレンドシェイプ。")]
        public List<EPSDepthBlendShape> depthBlendShapes = new List<EPSDepthBlendShape>();

        /// <summary>メニューに出る名前。</summary>
        public string MenuName => string.IsNullOrWhiteSpace(displayName) ? gameObject.name : displayName;

        /// <summary>
        /// 以前の版のセットアップが付けていた名前かどうか（前穴 =「前」、後穴 =「後ろ」）。
        /// 表記を「前穴」「後穴」に統一したので、この名前のままのものは新しい表記に直す。
        /// </summary>
        public static bool IsOldDefaultName(EPSSocketKind kind, string name)
        {
            return (kind == EPSSocketKind.Front && name == "前") || (kind == EPSSocketKind.Back && name == "後ろ");
        }

        // エディターで読み込まれたとき・値が変わったときに呼ばれる。以前の版が付けた名前を、いまの表記に直す。
        private void OnValidate()
        {
            if (IsOldDefaultName(kind, displayName)) displayName = kind == EPSSocketKind.Front ? "前穴" : "後穴";
        }

        /// <summary>
        /// このソケットのオン・オフを持つ Bool パラメーターの名前（同期・固定名）。
        /// parameterId が空、またはアバター内で重なっているときは、ビルド時に決まる名前と違うことがある。
        /// 確実な名前は EPSNames.GetSocketParameter を使う。
        /// </summary>
        public string ParameterName => ParameterPrefix + EPSNames.Sanitize(string.IsNullOrWhiteSpace(parameterId) ? MenuName : parameterId);

        /// <summary>形の自動判定を済ませた結果。</summary>
        public EPSSocketShape ResolvedShape
        {
            get
            {
                if (shape != EPSSocketShape.Auto) return shape;
                switch (kind)
                {
                    case EPSSocketKind.Mouth:
                    case EPSSocketKind.Front:
                    case EPSSocketKind.Back:
                        return EPSSocketShape.Hole;
                    default:
                        return EPSSocketShape.Ring;
                }
            }
        }

#if UNITY_EDITOR
        // シーンに描く目印：紫の輪が入口、黄緑の矢印が「プラグが入ってくる向き」（外から入口へ）。
        private void OnDrawGizmos()
        {
            EPSGizmos.DrawSocket(this, false);
        }

        // 選んでいるときは、太く・濃く重ねて描く。
        private void OnDrawGizmosSelected()
        {
            EPSGizmos.DrawSocket(this, true);
        }
#endif
    }
}
