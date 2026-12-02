// Easy Plug Socket (EPS)
// SPDX-License-Identifier: MIT

using System.Collections.Generic;
using UnityEngine;
using VRC.SDKBase;

namespace DeepBlue.EasyPlugSocket
{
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

#if UNITY_EDITOR
        // シーンに描く目印（選んでいるときだけ）：黄緑の筒が長さと太さ、中の矢印が先端の向き。
        private void OnDrawGizmosSelected()
        {
            EPSGizmos.DrawPlug(this);
        }
#endif
    }
}
