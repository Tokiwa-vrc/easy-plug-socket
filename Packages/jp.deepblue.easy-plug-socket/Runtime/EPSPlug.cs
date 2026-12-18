// Easy Plug Socket (EPS)
// SPDX-License-Identifier: MIT

using System;
using System.Collections.Generic;
using UnityEngine;
using VRC.SDKBase;

namespace DeepBlue.EasyPlugSocket
{
    /// <summary>
    /// 1 本のプラグで切り替えて使う形の 1 つ（0.4.0 から）。
    /// 形ごとにメッシュを分けておき、使う形の番号を Int のパラメーターで選ぶ。
    /// 長さと太さは形ごとに測り（または手で入れ）、曲げる計算と、ソケットへ伝える大きさを形ごとに変える。
    /// </summary>
    [Serializable]
    public class EPSPlugShape
    {
        [Tooltip("形の名前（画面に出すだけ）。")]
        public string name = "";

        [Tooltip("この形のメッシュ。形を見せる・隠すのは、使う側のギミックが行います。")]
        public List<Renderer> renderers = new List<Renderer>();

        [Tooltip("オンのとき、この形のメッシュから長さと太さを測ります。")]
        public bool autoSize = true;

        [Tooltip("根元から先端までの長さ（プラグのオブジェクトのローカル単位）。")]
        [Min(0.001f)] public float length = 0.15f;

        [Tooltip("太さ（半径、プラグのオブジェクトのローカル単位）。")]
        [Min(0.001f)] public float radius = 0.02f;
    }

    /// <summary>
    /// プラグ（差し込む側）。このオブジェクトの原点が根元、+Z が先端の向き。
    /// 長さと太さは、このオブジェクトのローカル単位で持つ。
    /// </summary>
    [AddComponentMenu("Easy Plug Socket/EPS Plug")]
    [DisallowMultipleComponent]
    [HelpURL("https://github.com/")]
    public class EPSPlug : MonoBehaviour, IEditorOnly
    {
        [Tooltip("オンのとき、このオブジェクトの下にあるメッシュを自動で探します。")]
        public bool autoRenderers = true;

        [Tooltip("曲げる対象のメッシュ。自動がオフのときに使います。")]
        public List<Renderer> renderers = new List<Renderer>();

        [Tooltip("オンのとき、メッシュの形から長さと太さを測ります。")]
        public bool autoSize = true;

        [Tooltip("根元から先端までの長さ（このオブジェクトのローカル単位）。")]
        [Min(0.001f)] public float length = 0.15f;

        [Tooltip("太さ（半径、このオブジェクトのローカル単位）。")]
        [Min(0.001f)] public float radius = 0.02f;

        [Tooltip("オンのとき、ソケットに近づくとメッシュが曲がって入ります。オフにすると Contact だけを出します。")]
        public bool deform = true;

        [Tooltip("自分のアバターのソケットに反応します。")]
        public bool allowSelf = true;

        [Tooltip("ほかの人のソケットに反応します。")]
        public bool allowOthers = true;

        [Tooltip("ソケットに入っている間、このプラグの PhysBone を止めて真っすぐに戻します。")]
        public bool stopPhysBones = true;

        [Tooltip("形の一覧（0.4.0 から）。1 本のプラグで、いくつかの形を切り替えて使うときに入れます。"
                 + "空のときは今までどおり 1 つの形で、上の「メッシュ」「大きさ」を使います。")]
        public List<EPSPlugShape> shapes = new List<EPSPlugShape>();

        [Tooltip("どの形を使うかを選ぶ Int のパラメーターの名前。値が形の番号（0 から）です。"
                 + "パラメーターは使う側のギミックが用意します。空のときは、いつも最初の形です。")]
        public string shapeParameter = "";

        [Tooltip("このプラグのオン・オフを決める Bool のパラメーターの名前（0.4.0 から）。"
                 + "オフのあいだは Contact を止め、メッシュは曲がりません（見た目はそのまま）。"
                 + "パラメーターは使う側のギミックが用意します。空のときは、いつもオンです。")]
        public string enableParameter = "";

        /// <summary>形の一覧を使うか（メッシュの入った形が 1 つ以上ある）。</summary>
        public bool UsesShapes
        {
            get
            {
                if (shapes == null) return false;
                foreach (var s in shapes)
                {
                    if (s == null || s.renderers == null) continue;
                    foreach (var r in s.renderers) if (r != null) return true;
                }
                return false;
            }
        }

#if UNITY_EDITOR
        // シーンに描く目印（選んでいるときだけ）：黄緑の筒が長さと太さ、中の矢印が先端の向き。
        private void OnDrawGizmosSelected()
        {
            EPSGizmos.DrawPlug(this);
        }
#endif
    }
}
