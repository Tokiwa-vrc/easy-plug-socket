// Easy Plug Socket (EPS)
// SPDX-License-Identifier: MIT

using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace DeepBlue.EasyPlugSocket.Editor
{
    /// <summary>#if の入れ子 1 段分。</summary>
    internal class CondFrame
    {
        public string current;                       // いまの枝の条件
        public List<string> prior = new List<string>(); // 同じ #if の、前の枝の条件
        public bool guard;                           // インクルードガード（#ifndef X / #define X）なら true

        public CondFrame Clone()
        {
            return new CondFrame { current = current, prior = new List<string>(prior), guard = guard };
        }

        public string Expression
        {
            get
            {
                var sb = new StringBuilder();
                sb.Append(current);
                foreach (var p in prior) sb.Append(" && !(").Append(p).Append(")");
                return sb.ToString();
            }
        }
    }

    internal class ParamInfo
    {
        public string type;
        public string name;
        public string semantic;
        public bool isOut;
        // 引数の並びの中に #if があるとき（Poiyomi など）、その引数が有効になる条件
        public List<CondFrame> conditions = new List<CondFrame>();
    }

    internal class FunctionDef
    {
        public string returnType;
        public string parameterText;
        public string returnSemantic;
        public List<ParamInfo> parameters = new List<ParamInfo>();
        public List<CondFrame> conditions = new List<CondFrame>();
    }

    internal class FieldInfo
    {
        public string name;
        public string semantic;   // POSITION / NORMAL / TANGENT
        public List<CondFrame> conditions = new List<CondFrame>();
    }

    /// <summary>
    /// 展開済みのシェーダーコードから、関数の定義と構造体のフィールドを見つける。
    /// 本物の前処理はしない。代わりに、見つけたものがどの #if の中にあったかを覚えておき、
    /// 書き足すコードを同じ条件で囲む。
    /// </summary>
    internal class ShaderAnalyzer
    {
        private readonly string _text;
        private readonly List<int> _lineStarts = new List<int>();
        private readonly List<List<CondFrame>> _lineConditions = new List<List<CondFrame>>();

        private static readonly Regex Directive = new Regex(@"^[ \t]*#[ \t]*(if|ifdef|ifndef|elif|else|endif|define)\b[ \t]*(.*)$");
        private static readonly HashSet<string> NotTypes = new HashSet<string>
        {
            "return", "else", "case", "goto", "typedef", "new", "if", "while", "for", "do", "switch", "define", "in", "out", "inout",
        };
        private static readonly HashSet<string> Modifiers = new HashSet<string>
        {
            "in", "out", "inout", "const", "uniform", "struct", "nointerpolation", "linear", "centroid", "noperspective", "sample",
            "precise", "static", "inline", "lowp", "mediump", "highp",
        };

        public ShaderAnalyzer(string flattened)
        {
            _text = flattened;
            Scan();
        }

        private void Scan()
        {
            var lines = _text.Split('\n');
            var stack = new List<CondFrame>();
            var pos = 0;
            for (var i = 0; i < lines.Length; i++)
            {
                var line = lines[i];
                _lineStarts.Add(pos);
                var m = Directive.Match(line);
                if (m.Success)
                {
                    var kind = m.Groups[1].Value;
                    var arg = m.Groups[2].Value.Trim();
                    switch (kind)
                    {
                        case "if":
                            stack.Add(new CondFrame { current = "(" + arg + ")", guard = IsGuard(lines, i, arg, true) });
                            break;
                        case "ifdef":
                            stack.Add(new CondFrame { current = "defined(" + FirstToken(arg) + ")" });
                            break;
                        case "ifndef":
                            stack.Add(new CondFrame { current = "!defined(" + FirstToken(arg) + ")", guard = IsGuard(lines, i, FirstToken(arg), false) });
                            break;
                        case "elif":
                            if (stack.Count > 0)
                            {
                                var top = stack[stack.Count - 1].Clone();
                                top.prior.Add(top.current);
                                top.current = "(" + arg + ")";
                                top.guard = false;
                                stack[stack.Count - 1] = top;
                            }
                            break;
                        case "else":
                            if (stack.Count > 0)
                            {
                                var top = stack[stack.Count - 1].Clone();
                                top.prior.Add(top.current);
                                top.current = "1";
                                top.guard = false;
                                stack[stack.Count - 1] = top;
                            }
                            break;
                        case "endif":
                            if (stack.Count > 0) stack.RemoveAt(stack.Count - 1);
                            break;
                    }
                }
                _lineConditions.Add(new List<CondFrame>(stack));
                pos += line.Length + 1;
            }
        }

        private static string FirstToken(string s)
        {
            var m = Regex.Match(s, @"[A-Za-z_]\w*");
            return m.Success ? m.Value : s;
        }

        /// <summary>#ifndef X のすぐ後に #define X があれば、インクルードガードとみなす。</summary>
        private static bool IsGuard(string[] lines, int index, string arg, bool isIf)
        {
            string name;
            if (isIf)
            {
                var m = Regex.Match(arg, @"^!\s*defined\s*\(?\s*([A-Za-z_]\w*)\s*\)?\s*$");
                if (!m.Success) return false;
                name = m.Groups[1].Value;
            }
            else
            {
                name = arg;
            }
            for (var j = index + 1; j < lines.Length && j < index + 6; j++)
            {
                var t = lines[j].Trim();
                if (t.Length == 0) continue;
                return Regex.IsMatch(t, @"^#\s*define\s+" + Regex.Escape(name) + @"\b");
            }
            return false;
        }

        private List<CondFrame> ConditionsAt(int position)
        {
            var lo = 0;
            var hi = _lineStarts.Count - 1;
            while (lo < hi)
            {
                var mid = (lo + hi + 1) / 2;
                if (_lineStarts[mid] <= position) lo = mid;
                else hi = mid - 1;
            }
            return _lineConditions[lo].Where(f => !f.guard).Select(f => f.Clone()).ToList();
        }

        /// <summary>条件の入れ子を #if の行にする。</summary>
        public static string OpenConditions(List<CondFrame> frames, List<CondFrame> skipPrefix = null)
        {
            var sb = new StringBuilder();
            var skip = skipPrefix == null ? 0 : skipPrefix.Count;
            for (var i = skip; i < frames.Count; i++) sb.Append("#if ").Append(frames[i].Expression).Append('\n');
            return sb.ToString();
        }

        public static string CloseConditions(List<CondFrame> frames, List<CondFrame> skipPrefix = null)
        {
            var sb = new StringBuilder();
            var skip = skipPrefix == null ? 0 : skipPrefix.Count;
            for (var i = skip; i < frames.Count; i++) sb.Append("#endif\n");
            return sb.ToString();
        }

        // ------------------------------------------------------------------
        // 関数
        // ------------------------------------------------------------------
        public List<FunctionDef> FindFunctions(string name)
        {
            var result = new List<FunctionDef>();
            var pattern = new Regex(
                @"(?<![\w.])(?<ret>(?:struct\s+)?[A-Za-z_]\w*)\s+" + Regex.Escape(name) +
                @"\s*\((?<params>[^(){};]*(?:\([^(){};]*\)[^(){};]*)*)\)\s*(?::\s*(?<sem>[A-Za-z_]\w*)\s*)?\{");
            foreach (Match m in pattern.Matches(_text))
            {
                var ret = m.Groups["ret"].Value.Trim();
                var bare = ret.StartsWith("struct") ? ret.Substring(6).Trim() : ret;
                if (NotTypes.Contains(bare)) continue;
                var def = new FunctionDef
                {
                    returnType = ret,
                    parameterText = m.Groups["params"].Value,
                    returnSemantic = m.Groups["sem"].Success ? m.Groups["sem"].Value : null,
                    conditions = ConditionsAt(m.Index),
                };
                def.parameters = ParseParameters(def.parameterText);
                result.Add(def);
            }
            return result;
        }

        /// <summary>
        /// 引数の並びを読む。並びの途中に #if / #else / #endif の行があってもよい
        /// （その場合は、引数ごとに「どの条件のときに有効か」を覚える）。
        /// </summary>
        public static List<ParamInfo> ParseParameters(string text)
        {
            var list = new List<ParamInfo>();
            if (string.IsNullOrWhiteSpace(text) || text.Trim() == "void") return list;

            var stack = new List<CondFrame>();
            var pending = new StringBuilder();
            List<CondFrame> pendingConditions = null;

            void Flush()
            {
                foreach (var raw in SplitTopLevel(pending.ToString()))
                {
                    var info = ParseOne(raw);
                    if (info == null) continue;
                    info.conditions = pendingConditions ?? new List<CondFrame>();
                    list.Add(info);
                }
                pending.Length = 0;
                pendingConditions = null;
            }

            foreach (var line in text.Split('\n'))
            {
                var m = Directive.Match(line);
                if (!m.Success)
                {
                    if (pendingConditions == null) pendingConditions = stack.Select(f => f.Clone()).ToList();
                    pending.Append(line).Append(' ');
                    continue;
                }
                Flush();
                var kind = m.Groups[1].Value;
                var arg = m.Groups[2].Value.Trim();
                switch (kind)
                {
                    case "if": stack.Add(new CondFrame { current = "(" + arg + ")" }); break;
                    case "ifdef": stack.Add(new CondFrame { current = "defined(" + FirstToken(arg) + ")" }); break;
                    case "ifndef": stack.Add(new CondFrame { current = "!defined(" + FirstToken(arg) + ")" }); break;
                    case "elif":
                        if (stack.Count > 0)
                        {
                            var top = stack[stack.Count - 1].Clone();
                            top.prior.Add(top.current);
                            top.current = "(" + arg + ")";
                            stack[stack.Count - 1] = top;
                        }
                        break;
                    case "else":
                        if (stack.Count > 0)
                        {
                            var top = stack[stack.Count - 1].Clone();
                            top.prior.Add(top.current);
                            top.current = "1";
                            stack[stack.Count - 1] = top;
                        }
                        break;
                    case "endif":
                        if (stack.Count > 0) stack.RemoveAt(stack.Count - 1);
                        break;
                }
            }
            Flush();
            return list;
        }

        private static ParamInfo ParseOne(string raw)
        {
            var part = raw;
            var eq = part.IndexOf('=');
            if (eq >= 0) part = part.Substring(0, eq);
            string semantic = null;
            var colon = part.IndexOf(':');
            if (colon >= 0)
            {
                semantic = part.Substring(colon + 1).Trim();
                part = part.Substring(0, colon);
            }
            var tokens = Regex.Matches(part, @"[A-Za-z_]\w*").Cast<Match>().Select(x => x.Value).ToList();
            var isOut = tokens.Contains("out");
            tokens = tokens.Where(t => !Modifiers.Contains(t)).ToList();
            if (tokens.Count < 2) return null;
            return new ParamInfo
            {
                type = tokens[tokens.Count - 2],
                name = tokens[tokens.Count - 1],
                semantic = semantic,
                isOut = isOut,
            };
        }

        private static IEnumerable<string> SplitTopLevel(string text)
        {
            var depth = 0;
            var start = 0;
            for (var i = 0; i < text.Length; i++)
            {
                var c = text[i];
                if (c == '(' || c == '[' || c == '<') depth++;
                else if (c == ')' || c == ']' || c == '>') depth--;
                else if (c == ',' && depth == 0)
                {
                    yield return text.Substring(start, i - start);
                    start = i + 1;
                }
            }
            yield return text.Substring(start);
        }

        // ------------------------------------------------------------------
        // 構造体
        // ------------------------------------------------------------------
        /// <summary>#define A B の形の別名をたどる（1 段だけ）。</summary>
        public string ResolveAlias(string type)
        {
            var m = Regex.Match(_text, @"^[ \t]*#[ \t]*define[ \t]+" + Regex.Escape(type) + @"[ \t]+([A-Za-z_]\w*)[ \t]*$", RegexOptions.Multiline);
            return m.Success ? m.Groups[1].Value : type;
        }

        public bool HasStruct(string type)
        {
            return Regex.IsMatch(_text, @"\bstruct\s+" + Regex.Escape(type) + @"\s*\{");
        }

        /// <summary>
        /// 構造体の中から、位置・法線・接線のフィールドを集める。同じ名前の構造体が複数の #if の枝にあれば、すべて返す。
        /// </summary>
        public List<FieldInfo> FindVertexFields(string type)
        {
            var result = new List<FieldInfo>();
            var head = new Regex(@"\bstruct\s+" + Regex.Escape(type) + @"\s*\{");
            var field = new Regex(@"(?<![\w.])[A-Za-z_]\w*\s+(?<name>[A-Za-z_]\w*)\s*(?:\[[^\]]*\])?\s*:\s*(?<sem>[A-Za-z_]\w*)\s*;");
            foreach (Match m in head.Matches(_text))
            {
                var start = m.Index + m.Length;
                var end = _text.IndexOf('}', start);
                if (end < 0) continue;
                var body = _text.Substring(start, end - start);
                foreach (Match f in field.Matches(body))
                {
                    var sem = NormalizeSemantic(f.Groups["sem"].Value);
                    if (sem == null) continue;
                    result.Add(new FieldInfo
                    {
                        name = f.Groups["name"].Value,
                        semantic = sem,
                        conditions = ConditionsAt(start + f.Index),
                    });
                }
            }
            return result;
        }

        public static string NormalizeSemantic(string semantic)
        {
            if (semantic == null) return null;
            var s = semantic.Trim().ToUpperInvariant();
            if (s == "POSITION" || s == "POSITION0") return "POSITION";
            if (s == "NORMAL" || s == "NORMAL0") return "NORMAL";
            if (s == "TANGENT" || s == "TANGENT0") return "TANGENT";
            return null;
        }
    }
}
