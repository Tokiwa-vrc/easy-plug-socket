// Easy Plug Socket (EPS)
// SPDX-License-Identifier: MIT

using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using UnityEditor;

namespace DeepBlue.EasyPlugSocket.Editor
{
    /// <summary>シェーダーのソースを調べるための下ごしらえ（コメントを消す、インクルードを展開する）。</summary>
    internal static class ShaderSource
    {
        /// <summary>コメントを同じ長さの空白に置き換える（位置がずれないので、元の文字列の編集位置にそのまま使える）。</summary>
        public static string MaskComments(string text)
        {
            var sb = new StringBuilder(text);
            var i = 0;
            var n = text.Length;
            while (i < n)
            {
                var c = text[i];
                if (c == '"')
                {
                    // 文字列（ShaderLab の名前や #include のパス）はそのまま残す
                    i++;
                    while (i < n && text[i] != '"' && text[i] != '\n')
                    {
                        if (text[i] == '\\' && i + 1 < n) i++;
                        i++;
                    }
                    i++;
                    continue;
                }
                if (c == '/' && i + 1 < n && text[i + 1] == '/')
                {
                    while (i < n && text[i] != '\n')
                    {
                        sb[i] = ' ';
                        i++;
                    }
                    continue;
                }
                if (c == '/' && i + 1 < n && text[i + 1] == '*')
                {
                    while (i < n && !(text[i] == '*' && i + 1 < n && text[i + 1] == '/'))
                    {
                        if (text[i] != '\n' && text[i] != '\r') sb[i] = ' ';
                        i++;
                    }
                    if (i < n)
                    {
                        sb[i] = ' ';
                        if (i + 1 < n) sb[i + 1] = ' ';
                        i += 2;
                    }
                    continue;
                }
                i++;
            }
            return sb.ToString();
        }

        private static readonly Regex IncludeLine = new Regex(@"^[ \t]*#[ \t]*include[ \t]*[""<]([^"">\r\n]+)["">]", RegexOptions.Multiline);

        /// <summary>インクルードを探す場所：そのファイルのフォルダ、プロジェクトの直下、Unity 同梱の CGIncludes。</summary>
        public static string ResolveInclude(string include, string currentDirectory)
        {
            include = include.Replace('\\', '/');
            if (include.StartsWith("Assets/") || include.StartsWith("Packages/"))
            {
                return File.Exists(include) ? include : null;
            }
            if (!string.IsNullOrEmpty(currentDirectory))
            {
                var local = Normalize(currentDirectory + "/" + include);
                if (File.Exists(local)) return local;
            }
            var builtin = EditorApplication.applicationContentsPath + "/CGIncludes/" + include;
            if (File.Exists(builtin)) return builtin;
            return null;
        }

        /// <summary>"a/b/../c" のような相対表記を整える。</summary>
        public static string Normalize(string path)
        {
            path = path.Replace('\\', '/');
            var parts = new List<string>();
            foreach (var part in path.Split('/'))
            {
                if (part == "." || part.Length == 0 && parts.Count > 0) continue;
                if (part == ".." && parts.Count > 0 && parts[parts.Count - 1] != "..")
                {
                    parts.RemoveAt(parts.Count - 1);
                    continue;
                }
                parts.Add(part);
            }
            return string.Join("/", parts);
        }

        public static string DirectoryOf(string path)
        {
            path = path.Replace('\\', '/');
            var i = path.LastIndexOf('/');
            return i < 0 ? "" : path.Substring(0, i);
        }

        private const int MaxFlattenedLength = 40 * 1024 * 1024;
        private static readonly Dictionary<string, string> FileCache = new Dictionary<string, string>();

        public static void ClearCache()
        {
            FileCache.Clear();
        }

        /// <summary>
        /// コメントを消し、#include を中身に置き換えたテキストを返す（調べる専用。出力には使わない）。
        ///
        /// 同じファイルが別々の #if の枝から読み込まれることがある（lilToon など）ので、読み込みのたびに展開する。
        /// 自分自身を読み込む循環だけは止める。
        /// </summary>
        public static string Flatten(string code, string currentDirectory)
        {
            var budget = MaxFlattenedLength;
            return Flatten(JoinContinuations(MaskComments(code)), currentDirectory, new HashSet<string>(), 0, ref budget);
        }

        private static string Flatten(string masked, string currentDirectory, HashSet<string> ancestors, int depth, ref int budget)
        {
            if (depth > 32 || budget <= 0) return masked;
            var sb = new StringBuilder();
            var last = 0;
            foreach (Match m in IncludeLine.Matches(masked))
            {
                sb.Append(masked, last, m.Index - last);
                last = m.Index + m.Length;
                var resolved = ResolveInclude(m.Groups[1].Value.Trim(), currentDirectory);
                if (resolved == null) continue;
                var key = Normalize(resolved);
                if (ancestors.Contains(key)) continue;
                if (!FileCache.TryGetValue(key, out var text))
                {
                    try
                    {
                        text = JoinContinuations(MaskComments(File.ReadAllText(resolved)));
                    }
                    catch (Exception)
                    {
                        text = "";
                    }
                    FileCache[key] = text;
                }
                budget -= text.Length;
                if (budget <= 0) break;
                ancestors.Add(key);
                sb.Append('\n').Append(Flatten(text, DirectoryOf(resolved), ancestors, depth + 1, ref budget)).Append('\n');
                ancestors.Remove(key);
            }
            sb.Append(masked, last, masked.Length - last);
            return sb.ToString();
        }

        /// <summary>行末の \ でつながった行を 1 行にする。</summary>
        public static string JoinContinuations(string text)
        {
            return Regex.Replace(text, @"\\\r?\n", " ");
        }
    }
}
