// Easy Plug Socket (EPS)
// SPDX-License-Identifier: MIT

using UnityEngine;

namespace DeepBlue.EasyPlugSocket
{
    /// <summary>
    /// 音のセット。強さの 4 段（浅め・普通目・やや激し目・かなり激し目）ごとに、
    /// 入れる動きの音と抜く動きの音を並べる。同じ枠の中からは毎回ちがう 1 つが選ばれる。
    ///
    /// 段の決まり方：
    ///   プラグが半分より浅いあいだ → 浅め
    ///   半分以上入っているとき → 動きの速さで 普通目 → やや激し目 → かなり激し目
    /// 空の枠は、近い段の音で埋める。
    /// </summary>
    [CreateAssetMenu(menuName = "Easy Plug Socket/EPS Sound Set", fileName = "EPS Sound Set")]
    public class EPSSoundSet : ScriptableObject
    {
        [Tooltip("浅め：入れる動きが始まったときの音。")]
        public AudioClip[] shallowIn = new AudioClip[0];

        [Tooltip("浅め：抜く動きが始まったときの音。")]
        public AudioClip[] shallowOut = new AudioClip[0];

        [Tooltip("普通目：入れる動きが始まったときの音。")]
        public AudioClip[] normalIn = new AudioClip[0];

        [Tooltip("普通目：抜く動きが始まったときの音。")]
        public AudioClip[] normalOut = new AudioClip[0];

        [Tooltip("やや激し目：入れる動きが始まったときの音。")]
        public AudioClip[] fastIn = new AudioClip[0];

        [Tooltip("やや激し目：抜く動きが始まったときの音。")]
        public AudioClip[] fastOut = new AudioClip[0];

        [Tooltip("かなり激し目：入れる動きが始まったときの音。")]
        public AudioClip[] hardIn = new AudioClip[0];

        [Tooltip("かなり激し目：抜く動きが始まったときの音。")]
        public AudioClip[] hardOut = new AudioClip[0];

        [Tooltip("当たった音。速い動きで奥まで入って止まったときに鳴る。")]
        public AudioClip[] hit = new AudioClip[0];

        [Tooltip("抜けた音。プラグが完全に抜けたときに鳴る。")]
        public AudioClip[] exit = new AudioClip[0];

        /// <summary>入っている音声の数。</summary>
        public int ClipCount
        {
            get
            {
                var n = 0;
                foreach (var list in new[] { shallowIn, shallowOut, normalIn, normalOut, fastIn, fastOut, hardIn, hardOut, hit, exit })
                {
                    if (list == null) continue;
                    foreach (var c in list) if (c != null) n++;
                }
                return n;
            }
        }
    }
}
