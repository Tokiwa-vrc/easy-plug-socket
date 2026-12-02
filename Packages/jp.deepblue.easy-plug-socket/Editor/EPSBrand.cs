// Easy Plug Socket (EPS)
// SPDX-License-Identifier: MIT

using UnityEditor;
using UnityEngine;

namespace DeepBlue.EasyPlugSocket.Editor
{
    /// <summary>同梱のアイコンとロゴ。</summary>
    internal static class EPSBrand
    {
        private const string Folder = "Packages/jp.deepblue.easy-plug-socket/Images/";

        /// <summary>ロゴ（横長・背景は透明・文字は黒）。Unity の画面では白い帯の上に置いて使う。</summary>
        public const string LogoPath = Folder + "EPS_Logo.png";

        /// <summary>アイコン（白い板の上に載せたもの）。部品のアイコンと、メニューの既定のアイコンに使う。</summary>
        public const string IconPath = Folder + "EPS_Icon_OnWhite.png";

        /// <summary>シーンに映すアイコン（背景なし・濃さ 35%）。絵は同じで、不透明度だけを下げてある。</summary>
        public const string SceneIconPath = Folder + "EPS_Icon_Scene.png";

        private static Texture2D _logo;
        private static Texture2D _icon;

        public static Texture2D Logo
        {
            get
            {
                if (_logo == null) _logo = AssetDatabase.LoadAssetAtPath<Texture2D>(LogoPath);
                return _logo;
            }
        }

        public static Texture2D Icon
        {
            get
            {
                if (_icon == null) _icon = AssetDatabase.LoadAssetAtPath<Texture2D>(IconPath);
                return _icon;
            }
        }
    }
}
