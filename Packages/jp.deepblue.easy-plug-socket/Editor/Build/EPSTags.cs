// Easy Plug Socket (EPS)
// SPDX-License-Identifier: MIT

using UnityEngine;

namespace DeepBlue.EasyPlugSocket.Editor
{
    /// <summary>
    /// VRChat の中でほかの人のギミックと連動するための取り決め。
    /// SPS（VRCFury）と同じタグ・同じ符号化を使うので、SPS のプラグ・ソケットと相互に動く。
    /// </summary>
    internal static class EPSTags
    {
        // ---- 新方式（VRChat SDK 3.10.6 の Material Contacts を使う SPS3 と同じ取り決め）----
        // ソケットの入口：+Z が外向き、半径 0。ワールドスケールの X に情報を入れる。
        public const string SocketPrefix = "SPS/Socket/";
        public const string SocketPublic = "SPS/Socket/_public";
        // プラグの根元：+Z が先端向き、半径 = 長さ。ワールドスケール = (太さ, 太さ, 長さ)。
        public const string PlugPublic = "SPS/Plug/_public";
        // 「腰以外」のチャンネル。腰以外に付いたソケットが出し、腰に付いた自分のプラグが使う。
        public const string SocketNotHips = "SPS/Socket/nothips";
        public const string PlugNotHips = "SPS/Plug/nothips";
        public const string FlagCollapse = "SPS/Flag/Collapse";
        public const string FlagTwoway = "SPS/Flag/Twoway";

        // ---- 旧方式（SPS1/2・TPS）----
        public const string LegacySocketRoot = "TPS_Orf_Root";
        public const string LegacySocketRoot2 = "SPSLL_Socket_Root";
        public const string LegacySocketFront = "TPS_Orf_Norm";
        public const string LegacySocketHole = "SPSLL_Socket_Hole";
        public const string LegacySocketRing = "SPSLL_Socket_Ring";
        public const string LegacyPlugSphere = "TPS_Pen_Penetrating";
        public const string LegacyPlugWidth = "TPS_Pen_Width";
        public const string LegacyPlugRoot = "TPS_Pen_Root";
        /// <summary>プラグの形をしたカプセル。どの世代のプラグも出している。</summary>
        public const string PlugClose = "TPS_Pen_Close";

        // ---- VRChat が標準で用意している、手と指の Contact のタグ ----
        // アバターの「Colliders」の手・指に、VRChat が自動で付ける送り手のタグ（左右や指ごとのタグも別に付く）。
        public const string StandardHand = "Hand";
        public const string StandardFinger = "Finger";

        // ---- EPS 同士（公開の取り決め）----
        // ソケットの入口を中心にした球の Sender。プラグ側は細い受け手でこれを拾う。
        // 受け手を小さくできるので、まわりに Contact が多くても取りこぼしにくい（受け手 1 つにつき 32 個までの上限への対策）。
        // 向きとワールドスケールの符号化は SPS/Socket と同じ。
        public const string EpsSocket = "EPS/Socket";

        // ---- 自分のアバターの中だけで使うタグ（ビルドごとに変わる番号を付けて、ほかの人と混ざらないようにする）----
        public static string SelfSocket(uint id) => "EPS/Self/" + id + "/Socket";
        public static string SelfSocketNotHips(uint id) => "EPS/Self/" + id + "/SocketNotHips";
        public static string SelfPlug(uint id) => "EPS/Self/" + id + "/Plug";
        public static string SelfPlugNotHips(uint id) => "EPS/Self/" + id + "/PlugNotHips";

        // ---- シェーダー側の名前（Contact Receiver の Shader Parameter Override）----
        /// <summary>SPS・旧方式のソケット（点の Sender）を拾う受け手。</summary>
        public const string ShaderCompat = "EPS_A";
        /// <summary>ほかの人の EPS ソケットを拾う受け手。</summary>
        public const string ShaderOthers = "EPS_O";
        /// <summary>自分の EPS ソケットを拾う受け手。</summary>
        public const string ShaderSelf = "EPS_S";

        // ---- 旧方式のライト（DPS の取り決め：Range の小数第 2 位で種類を表す）----
        public const float LightRangeHole = 0.4104f;
        public const float LightRangeRing = 0.4204f;
        public const float LightRangeFront = 0.4504f;
        public const float LightFrontOffset = 0.01f;

        // ---- 大きさ（メートル。ビルド時のアバターの大きさでの値）----
        // VRChat の Contact は、受け手 1 つにつき重なっている形を 32 個までしか見ない（タグで選り分ける前に数える）。
        // そのため受け手はできるだけ小さくし、届く距離は送り手の側に持たせる。

        /// <summary>EPS ソケットの球の Sender の半径。プラグの細い受け手がこの球に触れると検出される。</summary>
        public const float SocketSenderRadius = 0.20f;
        /// <summary>プラグの細い受け手（EPS 同士用）の半径。</summary>
        public const float PlugThinRadius = 0.01f;
        /// <summary>SPS・旧方式のソケットを拾うカプセルの長さ（プラグの長さの何倍か）。</summary>
        public const float PlugCompatLengthInLengths = 1.5f;
        /// <summary>同カプセルの半径（プラグの長さの何倍か）と、その下限・上限。</summary>
        public const float PlugCompatRadiusInLengths = 0.5f;
        public const float PlugCompatRadiusMin = 0.04f;
        public const float PlugCompatRadiusMax = 0.08f;
        /// <summary>深さを測る箱の奥行き（ブレンドシェイプ用）。Contact の値 1.0 がこの深さに当たる。</summary>
        public const float DepthRange = 0.30f;
        /// <summary>深さを測る箱の幅（ブレンドシェイプ用）。</summary>
        public const float DepthWidth = 0.08f;
        /// <summary>自動モードで「プラグが近い」とみなす球の半径（装着者のクライアントだけにある）。</summary>
        public const float AutoRadius = 0.15f;

        public const int SocketFlagTwoway = 1 << 13;
        public const int SocketFlagCollapse = 1 << 14;
        public const int MaxSockets = 127;

        /// <summary>ソケットの入口の Sender に付けるワールドスケール。</summary>
        public static Vector3 EncodeSocketScale(int group, EPSSocketShape shape)
        {
            var flags = 0;
            if (shape == EPSSocketShape.Hole) flags |= SocketFlagCollapse;
            else if (shape == EPSSocketShape.Ring) flags |= SocketFlagTwoway;
            return new Vector3(group | flags, 1f, 1f);
        }
    }
}
