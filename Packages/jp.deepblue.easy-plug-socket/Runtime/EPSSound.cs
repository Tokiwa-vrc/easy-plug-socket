// Easy Plug Socket (EPS)
// SPDX-License-Identifier: MIT

using UnityEngine;
using VRC.SDKBase;

namespace DeepBlue.EasyPlugSocket
{
    /// <summary>手で触れたときの音を鳴らすかどうか。</summary>
    public enum EPSHandTouch
    {
        /// <summary>場所の種類から決める（前穴だけ鳴らす）。</summary>
        [InspectorName("自動（前穴だけ鳴らす）")] Auto = 0,
        [InspectorName("鳴らす")] On = 1,
        [InspectorName("鳴らさない")] Off = 2,
    }

    /// <summary>
    /// ソケットに付ける音の部品。EPS Socket と同じオブジェクトに付ける。
    /// 音は全員のクライアントでそれぞれ計算して鳴るので、同期パラメーターは増えない。
    /// </summary>
    [AddComponentMenu("Easy Plug Socket/EPS Sound")]
    [DisallowMultipleComponent]
    [RequireComponent(typeof(EPSSocket))]
    public class EPSSound : MonoBehaviour, IEditorOnly
    {
        [Tooltip("鳴らす音のセット。空のときは、場所の種類に合った同梱のセットを使います。")]
        public EPSSoundSet soundSet;

        [Range(0f, 1f)] public float volume = 0.8f;

        [Tooltip("音が聞こえる距離（メートル）。")]
        [Min(0.1f)] public float maxDistance = 3f;

        [Tooltip("入口の判定の広さ（半径、メートル）。プラグがこの範囲を通っているあいだ、入っているとみなします。小さいほど、まわりに Contact が多くても安定します。")]
        [Range(0.01f, 0.08f)] public float detectRadius = 0.03f;

        [Tooltip("「やや激し目」になる速さ（メートル毎秒）。これより遅い動きは「普通目」です。")]
        [Min(0.07f)] public float fastThreshold = 0.3f;

        [Tooltip("「かなり激し目」になる速さ（メートル毎秒）。")]
        [Min(0.08f)] public float hardThreshold = 0.65f;

        [Tooltip("オンのとき、プラグが半分以上入っているときだけ、当たった音を鳴らします。")]
        public bool hitOnlyWhenDeep = true;

        [Tooltip("手（自分の手・ほかの人の手）で入口に触れたとき、触れたまま動かしたときに、「浅め」の音を鳴らします。ソケットがオフでも、メニューの「音」がオンなら鳴ります。プラグが入口を通っているあいだは鳴りません。")]
        public EPSHandTouch handTouch = EPSHandTouch.Auto;

        [Tooltip("手で触れたとみなす広さ（入口からの半径、メートル）。")]
        [Range(0.02f, 0.1f)] public float touchRadius = 0.05f;

        /// <summary>手で触れたときの音を鳴らすか（「自動」は前穴だけ）。</summary>
        public bool ResolveHandTouch(EPSSocketKind kind)
        {
            if (handTouch == EPSHandTouch.Auto) return kind == EPSSocketKind.Front;
            return handTouch == EPSHandTouch.On;
        }
    }
}
