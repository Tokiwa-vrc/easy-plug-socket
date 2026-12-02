// Easy Plug Socket (EPS)
// SPDX-License-Identifier: MIT

using System.Collections.Generic;
using System.Text;
using UnityEngine;

namespace DeepBlue.EasyPlugSocket
{
    /// <summary>
    /// ほかのギミックから参照してよい、固定の名前の一覧。
    /// ここにある名前は公開の取り決めとして扱い、変えるときはメジャー版を上げて更新履歴に書く。
    /// </summary>
    public static class EPSNames
    {
        /// <summary>自動モードのオン・オフ（Bool、同期しない、装着者のクライアントだけで使う）。</summary>
        public const string AutoParameter = "EPS/Auto";

        /// <summary>旧方式（SPS1/2・TPS・DPS）対応のオン・オフ（Bool、同期）。</summary>
        public const string LegacyParameter = "EPS/Legacy";

        /// <summary>音（EPS Sound）全体のオン・オフ（Bool、同期）。</summary>
        public const string SoundParameter = "EPS/Sound";

        /// <summary>
        /// デュアルモードのオン・オフ（Bool、同期しない、装着者のクライアントだけで使う）。
        /// オンのあいだは、旧方式対応や自動モードがオンでも、複数のソケットを同時に有効にできる。
        /// </summary>
        public const string DualParameter = "EPS/Dual";

        /// <summary>ソケットごとのオン・オフ（Bool、同期）の名前の先頭。後ろにソケットの ID が付く。</summary>
        public const string SocketParameterPrefix = EPSSocket.ParameterPrefix;

        /// <summary>
        /// アバターの中のソケットと、ビルド時に使われるパラメーター名の対応を返す。
        /// 並びはヒエラルキーの順。ID が空のものは名前から作り、重なったものには _2、_3… が付く。
        /// </summary>
        public static List<KeyValuePair<EPSSocket, string>> GetSocketParameters(GameObject avatarRoot)
        {
            var result = new List<KeyValuePair<EPSSocket, string>>();
            if (avatarRoot == null) return result;
            var used = new HashSet<string>();
            foreach (var socket in avatarRoot.GetComponentsInChildren<EPSSocket>(true))
            {
                var baseId = Sanitize(string.IsNullOrWhiteSpace(socket.parameterId) ? socket.MenuName : socket.parameterId);
                var id = baseId;
                var n = 2;
                while (!used.Add(id)) id = baseId + "_" + n++;
                result.Add(new KeyValuePair<EPSSocket, string>(socket, SocketParameterPrefix + id));
            }
            return result;
        }

        /// <summary>1 つのソケットの、ビルド時に使われるパラメーター名を返す。</summary>
        public static string GetSocketParameter(EPSSocket socket)
        {
            if (socket == null) return null;
            var root = FindAvatarRoot(socket.transform);
            if (root == null) return socket.ParameterName;
            foreach (var pair in GetSocketParameters(root))
            {
                if (pair.Key == socket) return pair.Value;
            }
            return socket.ParameterName;
        }

        /// <summary>パラメーター名に使える文字だけにする（英数字と _ - 。それ以外は UTF-8 の 16 進にする）。</summary>
        public static string Sanitize(string s)
        {
            if (string.IsNullOrEmpty(s)) return "Socket";
            var sb = new StringBuilder();
            foreach (var c in s.Trim())
            {
                if ((c >= 'a' && c <= 'z') || (c >= 'A' && c <= 'Z') || (c >= '0' && c <= '9') || c == '_' || c == '-')
                {
                    sb.Append(c);
                }
                else if (c == ' ' || c == '/' || c == '.')
                {
                    sb.Append('_');
                }
                else
                {
                    foreach (var b in Encoding.UTF8.GetBytes(c.ToString())) sb.Append(b.ToString("X2"));
                }
            }
            return sb.Length == 0 ? "Socket" : sb.ToString();
        }

        private static GameObject FindAvatarRoot(Transform t)
        {
            while (t != null)
            {
                if (t.GetComponent<VRC.SDKBase.VRC_AvatarDescriptor>() != null) return t.gameObject;
                t = t.parent;
            }
            return null;
        }
    }
}
