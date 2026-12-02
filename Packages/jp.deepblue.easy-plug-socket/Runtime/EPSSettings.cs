// Easy Plug Socket (EPS)
// SPDX-License-Identifier: MIT

using UnityEngine;
using VRC.SDK3.Avatars.ScriptableObjects;
using VRC.SDKBase;

namespace DeepBlue.EasyPlugSocket
{
    /// <summary>
    /// アバター全体の設定。アバターの中に 1 つだけ置く。無いときは初期値で動く。
    /// </summary>
    [AddComponentMenu("Easy Plug Socket/EPS Settings")]
    [DisallowMultipleComponent]
    public class EPSSettings : MonoBehaviour, IEditorOnly
    {
        [Tooltip("Expression Menu に出るサブメニューの名前。")]
        public string menuName = "EPS";

        public Texture2D menuIcon;

        [Tooltip("メニューを足す先。空のときはメニューの一番上に足します。")]
        public VRCExpressionsMenu installTarget;

        [Tooltip("オンのとき、メニューの状態をアバターに保存します。")]
        public bool saveState = false;

        [Tooltip("メニューに「自動」を足します（プラグが近づいたソケットを自動でオンにします）。")]
        public bool autoModeAvailable = true;

        [Tooltip("アバターを読み込んだときに「自動」をオンにします。")]
        public bool autoModeDefault = false;

        [Tooltip("旧方式（SPS1/2・TPS・DPS）のプラグ向けにライトを付けます。Performance Rank が下がります。")]
        public bool legacyAvailable = true;

        [Tooltip("アバターを読み込んだときに「旧方式対応」をオンにします。")]
        public bool legacyDefault = true;

        [Tooltip("メニューに「デュアル」を足します（オンのあいだは、複数のプラグをそれぞれ別のソケットに同時に入れられます）。")]
        public bool dualModeAvailable = true;

        [Tooltip("アバターを読み込んだときに「デュアル」をオンにします。")]
        public bool dualModeDefault = false;
    }
}
