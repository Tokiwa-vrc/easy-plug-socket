// Easy Plug Socket (EPS)
// SPDX-License-Identifier: MIT

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEngine;

namespace DeepBlue.EasyPlugSocket.Editor
{
    /// <summary>
    /// どのシェーダーでもプラグを曲げられるように、シェーダーのソースに変形の処理を差し込んだ写しを作る。
    ///
    /// やっていること：
    ///   1. 各パスの「#pragma vertex 関数名」を、EPS の包み関数に付け替える。
    ///   2. 包み関数は、頂点の位置・法線・接線を EPS_DeformVertex で曲げてから、元の頂点関数を呼ぶ。
    ///   3. マテリアルに値を保存できるよう、Properties に EPS の項目を足す。
    /// 元のシェーダーのファイルは書き換えない。写しは Assets/EasyPlugSocket_Generated/Shaders に置く（消しても作り直される）。
    /// </summary>
    internal static class ShaderPatcher
    {
        public const string DeformInclude = "Packages/jp.deepblue.easy-plug-socket/Shaders/EPS_Deform.cginc";
        public const string OutputFolder = "Assets/EasyPlugSocket_Generated/Shaders";
        private const string Version = "6";
        private const string WrapperPrefix = "eps_vert_";

        private static readonly Dictionary<Shader, Shader> Cache = new Dictionary<Shader, Shader>();
        private static readonly Dictionary<Shader, string> Failures = new Dictionary<Shader, string>();

        private const string PropertyLines =
            "        [HideInInspector] _EPS_Enabled (\"EPS Enabled\", Float) = 0\n" +
            "        [HideInInspector] _EPS_Length (\"EPS Length\", Float) = 0.1\n" +
            "        [HideInInspector] _EPS_Radius (\"EPS Radius\", Float) = 0.02\n" +
            "        [HideInInspector] _EPS_LocalScaled (\"EPS Local Scaled\", Float) = 0\n" +
            "        [HideInInspector] _EPS_O2P0 (\"EPS O2P0\", Vector) = (1,0,0,0)\n" +
            "        [HideInInspector] _EPS_O2P1 (\"EPS O2P1\", Vector) = (0,1,0,0)\n" +
            "        [HideInInspector] _EPS_O2P2 (\"EPS O2P2\", Vector) = (0,0,1,0)\n" +
            "        [HideInInspector] _EPS_P2O0 (\"EPS P2O0\", Vector) = (1,0,0,0)\n" +
            "        [HideInInspector] _EPS_P2O1 (\"EPS P2O1\", Vector) = (0,1,0,0)\n" +
            "        [HideInInspector] _EPS_P2O2 (\"EPS P2O2\", Vector) = (0,0,1,0)\n";

        public static void ClearCache()
        {
            Cache.Clear();
            Failures.Clear();
            ShaderSource.ClearCache();
        }

        public static bool IsAlreadyPatched(Shader shader)
        {
            return shader != null && shader.FindPropertyIndex("_EPS_Enabled") >= 0;
        }

        /// <summary>変形に対応したシェーダーを返す。対応できないときは null（message に理由）。</summary>
        public static Shader GetPatched(Shader shader, out string message)
        {
            message = "";
            if (shader == null) return null;
            if (IsAlreadyPatched(shader)) return shader;
            if (Cache.TryGetValue(shader, out var cached) && cached != null) return cached;
            if (Failures.TryGetValue(shader, out var why))
            {
                message = why;
                return null;
            }
            try
            {
                var result = PatchShader(shader, new HashSet<string>(), out message);
                if (result != null) Cache[shader] = result;
                else Failures[shader] = message;
                return result;
            }
            catch (Exception e)
            {
                message = e.Message;
                Failures[shader] = message;
                Debug.LogException(e);
                return null;
            }
        }

        private static Shader PatchShader(Shader shader, HashSet<string> visiting, out string message)
        {
            message = "";
            var path = AssetDatabase.GetAssetPath(shader);
            if (string.IsNullOrEmpty(path) || !path.EndsWith(".shader", StringComparison.OrdinalIgnoreCase) || !File.Exists(path))
            {
                message = "ソースのファイル（.shader）が見つからないシェーダーです。";
                return null;
            }
            if (!visiting.Add(path))
            {
                message = "UsePass が循環しています。";
                return null;
            }

            var source = File.ReadAllText(path);
            var hash = Hash(Version + "\n" + shader.name + "\n" + source).Substring(0, 12);
            var newName = "Hidden/EPS/" + shader.name + "/" + hash;
            var outPath = OutputFolder + "/" + SafeFileName(shader.name) + "_" + hash + ".shader";

            var existing = File.Exists(outPath) ? AssetDatabase.LoadAssetAtPath<Shader>(outPath) : null;
            if (existing != null && !ShaderUtil.ShaderHasError(existing))
            {
                visiting.Remove(path);
                return existing;
            }

            var patched = PatchSource(source, path, newName, visiting, out message);
            visiting.Remove(path);
            if (patched == null) return null;

            Directory.CreateDirectory(OutputFolder);
            File.WriteAllText(outPath, patched, new UTF8Encoding(false));
            AssetDatabase.ImportAsset(outPath, ImportAssetOptions.ForceSynchronousImport | ImportAssetOptions.ForceUpdate);
            var result = AssetDatabase.LoadAssetAtPath<Shader>(outPath);
            if (result == null)
            {
                // アセットの取り込みが止められている最中（NDMF の手動ベイクなど）。メモリ上に作って使う。
                result = ShaderUtil.CreateShaderAsset(patched, false);
                if (result != null) result.name = newName;
            }
            if (result == null)
            {
                message = "書き換えたシェーダーを読み込めませんでした。";
                return null;
            }
            if (ShaderUtil.ShaderHasError(result))
            {
                var errors = ShaderUtil.GetShaderMessages(result)
                    .Where(m => m.severity == UnityEditor.Rendering.ShaderCompilerMessageSeverity.Error)
                    .Select(m => m.message + " (" + m.file + ":" + m.line + ")")
                    .Distinct().Take(3);
                message = "書き換えたシェーダーにエラーがあります：" + string.Join(" / ", errors);
                return null;
            }
            return result;
        }

        private static string Hash(string text)
        {
            using (var sha = SHA1.Create())
            {
                var bytes = sha.ComputeHash(Encoding.UTF8.GetBytes(text));
                return string.Concat(bytes.Select(b => b.ToString("x2")));
            }
        }

        private static string SafeFileName(string name)
        {
            var sb = new StringBuilder();
            foreach (var c in name)
            {
                sb.Append((c >= 'a' && c <= 'z') || (c >= 'A' && c <= 'Z') || (c >= '0' && c <= '9') || c == '_' || c == '-' ? c : '_');
            }
            var s = sb.ToString();
            return s.Length > 60 ? s.Substring(s.Length - 60) : s;
        }

        // ------------------------------------------------------------------
        // ソースの書き換え
        // ------------------------------------------------------------------
        private struct Edit
        {
            public int start;
            public int length;
            public string text;
        }

        private class Block
        {
            public bool isProgram;   // CGPROGRAM / HLSLPROGRAM（false は CGINCLUDE / HLSLINCLUDE）
            public int start;        // 中身の最初
            public int end;          // 終わりのキーワードの位置
        }

        private static readonly Regex BlockOpen = new Regex(@"\b(CGPROGRAM|HLSLPROGRAM|CGINCLUDE|HLSLINCLUDE)\b");
        private static readonly Regex BlockClose = new Regex(@"\b(ENDCG|ENDHLSL)\b");
        private static readonly Regex PragmaVertex = new Regex(@"^([ \t]*#[ \t]*pragma[ \t]+vertex[ \t]+)([A-Za-z_]\w*)", RegexOptions.Multiline);
        private static readonly Regex PragmaSurface = new Regex(@"^([ \t]*#[ \t]*pragma[ \t]+surface[ \t]+[A-Za-z_]\w*[ \t]+[A-Za-z_]\w*)([^\r\n]*)", RegexOptions.Multiline);
        private static readonly Regex IncludeQuoted = new Regex(@"^([ \t]*#[ \t]*include[ \t]*"")([^""\r\n]+)("")", RegexOptions.Multiline);
        private static readonly Regex UsePass = new Regex(@"\bUsePass\s*""([^""]+)""");
        private static readonly Regex ShaderName = new Regex(@"\bShader\s*""([^""]*)""");
        private static readonly Regex PropertiesOpen = new Regex(@"\bProperties\s*\{");
        private static readonly Regex CustomEditor = new Regex(@"^[ \t]*CustomEditor\s*""[^""]*""[ \t]*\r?$", RegexOptions.Multiline);

        // 旧方式（Poiyomi の TPS）の変形を止める。TPS の処理は「TPS_Penetrator」というキーワードが立っているときだけ入る。
        // ロックした（最適化した）シェーダーでは #define で立ててあり、していないシェーダーでは #pragma shader_feature で切り替える。
        // どちらの行も写しの側でコメントにして、キーワードが立たないようにする（行数は変えない）。
        private static readonly Regex LegacyTpsLine = new Regex(
            @"^([ \t]*)(#[ \t]*(?:define[ \t]+TPS_Penetrator\b|pragma[ \t]+(?:shader_feature|multi_compile)\w*[^\r\n]*\bTPS_Penetrator\b)[^\r\n]*)",
            RegexOptions.Multiline);

        internal static string StripLegacyDeform(string source)
        {
            return LegacyTpsLine.Replace(source, "$1// (EPS) $2");
        }

        private static string PatchSource(string source, string shaderPath, string newName, HashSet<string> visiting, out string message)
        {
            message = "";
            source = StripLegacyDeform(source);
            var masked = ShaderSource.MaskComments(source);
            var directory = ShaderSource.DirectoryOf(shaderPath);
            var edits = new List<Edit>();

            // ---- コードのかたまりを探す ----
            var blocks = new List<Block>();
            var search = 0;
            while (true)
            {
                var open = BlockOpen.Match(masked, search);
                if (!open.Success) break;
                var close = BlockClose.Match(masked, open.Index + open.Length);
                if (!close.Success) break;
                blocks.Add(new Block
                {
                    isProgram = open.Value.EndsWith("PROGRAM"),
                    start = open.Index + open.Length,
                    end = close.Index,
                });
                search = close.Index + close.Length;
            }

            // コード以外（ShaderLab）の部分だけを残したテキスト
            var lab = new StringBuilder(masked);
            foreach (var b in blocks)
            {
                for (var i = b.start; i < b.end; i++)
                {
                    if (lab[i] != '\n' && lab[i] != '\r') lab[i] = ' ';
                }
            }
            var labText = lab.ToString();

            // ---- シェーダー名 ----
            var nameMatch = ShaderName.Match(labText);
            if (!nameMatch.Success)
            {
                message = "Shader \"名前\" の行が見つかりません。";
                return null;
            }
            edits.Add(new Edit { start = nameMatch.Groups[1].Index, length = nameMatch.Groups[1].Length, text = newName });

            // ---- Properties ----
            var props = PropertiesOpen.Match(labText, nameMatch.Index);
            if (props.Success)
            {
                edits.Add(new Edit { start = props.Index + props.Length, length = 0, text = "\n" + PropertyLines });
            }
            else
            {
                var brace = labText.IndexOf('{', nameMatch.Index + nameMatch.Length);
                if (brace < 0)
                {
                    message = "シェーダーの構造を読み取れません。";
                    return null;
                }
                edits.Add(new Edit { start = brace + 1, length = 0, text = "\n    Properties\n    {\n" + PropertyLines + "    }\n" });
            }

            // ---- CustomEditor は外す（写しは表示用ではないため）----
            foreach (Match m in CustomEditor.Matches(labText))
            {
                edits.Add(new Edit { start = m.Index, length = m.Length, text = "" });
            }

            // ---- UsePass：参照先のシェーダーも書き換えて、そちらを指すようにする ----
            foreach (Match m in UsePass.Matches(labText))
            {
                var full = m.Groups[1].Value;
                var slash = full.LastIndexOf('/');
                if (slash <= 0) continue;
                var targetName = full.Substring(0, slash);
                var passName = full.Substring(slash + 1);
                var target = Shader.Find(targetName);
                if (target == null) continue;
                var patchedTarget = PatchShader(target, visiting, out var sub);
                if (patchedTarget == null)
                {
                    message = "UsePass の参照先（" + targetName + "）を書き換えられませんでした。" + sub;
                    return null;
                }
                edits.Add(new Edit { start = m.Groups[1].Index, length = m.Groups[1].Length, text = patchedTarget.name + "/" + passName });
            }

            // ---- インクルードの相対パスを、プロジェクトの直下からのパスに直す（写しは別のフォルダに置くため）----
            foreach (var b in blocks)
            {
                var code = masked.Substring(b.start, b.end - b.start);
                foreach (Match m in IncludeQuoted.Matches(code))
                {
                    var include = m.Groups[2].Value.Trim();
                    if (include.StartsWith("Assets/") || include.StartsWith("Packages/")) continue;
                    var local = ShaderSource.Normalize(directory + "/" + include);
                    if (!File.Exists(local)) continue;
                    edits.Add(new Edit { start = b.start + m.Groups[2].Index, length = m.Groups[2].Length, text = local });
                }
            }

            // ---- 頂点関数の付け替え ----
            var common = new StringBuilder();
            foreach (var b in blocks.Where(x => !x.isProgram)) common.Append(source, b.start, b.end - b.start).Append('\n');
            var commonCode = common.ToString();

            // 共通のかたまり（CGINCLUDE）に #pragma vertex があるときは、それを使う全パスに包み関数が要る
            string sharedVertex = null;
            foreach (var b in blocks.Where(x => !x.isProgram))
            {
                var code = masked.Substring(b.start, b.end - b.start);
                var m = PragmaVertex.Match(code);
                if (!m.Success) continue;
                sharedVertex = m.Groups[2].Value;
                edits.Add(new Edit { start = b.start + m.Groups[2].Index, length = m.Groups[2].Length, text = WrapperPrefix + sharedVertex });
            }

            var patchedAny = false;
            foreach (var b in blocks.Where(x => x.isProgram))
            {
                var code = masked.Substring(b.start, b.end - b.start);
                var rawCode = source.Substring(b.start, b.end - b.start);
                string appended = null;

                var vm = PragmaVertex.Match(code);
                var vertexName = vm.Success ? vm.Groups[2].Value : sharedVertex;
                var sm = PragmaSurface.Match(code);

                if (vertexName != null)
                {
                    var flattened = ShaderSource.Flatten(commonCode + "\n" + rawCode, directory);
                    appended = BuildWrapper(new ShaderAnalyzer(flattened), vertexName, out var why);
                    if (appended == null)
                    {
                        message = "頂点関数 " + vertexName + " を扱えませんでした。" + why;
                        return null;
                    }
                    if (vm.Success)
                    {
                        edits.Add(new Edit { start = b.start + vm.Groups[2].Index, length = vm.Groups[2].Length, text = WrapperPrefix + vertexName });
                    }
                }
                else if (sm.Success)
                {
                    var flattened = ShaderSource.Flatten(commonCode + "\n" + rawCode, directory);
                    appended = BuildSurfaceWrapper(new ShaderAnalyzer(flattened), sm.Groups[2].Value, out var newOptions, out var why);
                    if (appended == null)
                    {
                        message = "サーフェスシェーダーを扱えませんでした。" + why;
                        return null;
                    }
                    edits.Add(new Edit { start = b.start + sm.Groups[2].Index, length = sm.Groups[2].Length, text = newOptions });
                }

                if (appended != null)
                {
                    edits.Add(new Edit { start = b.end, length = 0, text = "\n" + appended + "\n" });
                    patchedAny = true;
                }
            }

            if (!patchedAny && !UsePass.IsMatch(labText))
            {
                message = "頂点シェーダー（#pragma vertex）が見つかりません。";
                return null;
            }

            // ---- 編集を後ろから当てる ----
            var result = new StringBuilder(source);
            foreach (var e in edits.OrderByDescending(x => x.start).ThenByDescending(x => x.length))
            {
                result.Remove(e.start, e.length);
                result.Insert(e.start, e.text);
            }
            return "// Easy Plug Socket が自動で作ったファイルです。消しても、次のビルドで作り直されます。\n// 元：" + shaderPath + "\n" + result;
        }

        // ------------------------------------------------------------------
        // 包み関数
        // ------------------------------------------------------------------
        private static string BuildWrapper(ShaderAnalyzer analyzer, string vertexName, out string why)
        {
            why = "";
            var defs = analyzer.FindFunctions(vertexName);
            if (defs.Count == 0)
            {
                why = "定義が見つかりません。";
                return null;
            }

            // 同じファイルが複数の #if の枝から読み込まれていると、定義がいくつも見つかる。
            // 実際に有効になるのはそのうち 1 つなので、最初に有効になったものだけを使う（EPS_WRAPPED_... で二重定義を防ぐ）。
            var guard = "EPS_WRAPPED_" + vertexName;
            var sb = new StringBuilder();
            sb.Append("// ---- Easy Plug Socket ----\n");
            sb.Append("#include \"").Append(DeformInclude).Append("\"\n");
            var made = 0;
            var seen = new HashSet<string>();
            foreach (var def in defs)
            {
                var body = BuildDeformBody(analyzer, def, out var bodyWhy);
                if (body == null)
                {
                    why = bodyWhy;
                    continue;
                }
                var one = new StringBuilder();
                one.Append(ShaderAnalyzer.OpenConditions(def.conditions));
                one.Append("#ifndef ").Append(guard).Append("\n#define ").Append(guard).Append("\n");
                one.Append(def.returnType).Append(' ').Append(WrapperPrefix).Append(vertexName)
                    .Append('(').Append(ParameterList(def.parameterText)).Append(')');
                if (def.returnSemantic != null) one.Append(" : ").Append(def.returnSemantic);
                one.Append("\n{\n");
                one.Append(body);
                var args = string.Join(", ", def.parameters.Select(p => p.name).Distinct());
                var isVoid = def.returnType.Trim() == "void";
                one.Append("    ").Append(isVoid ? "" : "return ").Append(vertexName).Append('(').Append(args).Append(");\n");
                one.Append("}\n");
                one.Append("#endif\n");
                one.Append(ShaderAnalyzer.CloseConditions(def.conditions));
                var text = one.ToString();
                if (!seen.Add(text)) continue;
                sb.Append(text);
                made++;
            }
            return made > 0 ? sb.ToString() : null;
        }

        /// <summary>引数の並びを書き出す。中に #if の行があるときは、行の形を保つ。</summary>
        private static string ParameterList(string raw)
        {
            if (raw.IndexOf('#') < 0) return Regex.Replace(raw, @"\s+", " ").Trim();
            var sb = new StringBuilder("\n");
            foreach (var line in raw.Split('\n'))
            {
                var t = line.Trim();
                if (t.Length > 0) sb.Append(t).Append('\n');
            }
            return sb.ToString();
        }

        /// <summary>入力の位置・法線・接線を読み、曲げて、書き戻すコード。</summary>
        private static string BuildDeformBody(ShaderAnalyzer analyzer, FunctionDef def, out string why)
        {
            why = "";
            var sb = new StringBuilder();
            sb.Append("    float3 eps_p = float3(0.0, 0.0, 0.0);\n");
            sb.Append("    float3 eps_n = float3(0.0, 0.0, 1.0);\n");
            sb.Append("    float3 eps_t = float3(1.0, 0.0, 0.0);\n");
            var load = new StringBuilder();
            var store = new StringBuilder();
            var foundPosition = false;
            var seenFields = new HashSet<string>();

            foreach (var p in def.parameters)
            {
                if (p.isOut) continue;
                // 引数に直接セマンティクスが付いている形（float4 vertex : POSITION）
                var direct = ShaderAnalyzer.NormalizeSemantic(p.semantic);
                if (direct != null)
                {
                    var v = Variable(direct);
                    var po = ShaderAnalyzer.OpenConditions(p.conditions);
                    var pc = ShaderAnalyzer.CloseConditions(p.conditions);
                    load.Append(po).Append("    ").Append(v).Append(" = ").Append(p.name).Append(".xyz;\n").Append(pc);
                    store.Append(po).Append("    ").Append(p.name).Append(".xyz = ").Append(v).Append(";\n").Append(pc);
                    if (direct == "POSITION") foundPosition = true;
                    continue;
                }

                var type = analyzer.HasStruct(p.type) ? p.type : analyzer.ResolveAlias(p.type);
                if (!analyzer.HasStruct(type)) continue;
                var fields = analyzer.FindVertexFields(type);
                if (!fields.Any(f => f.semantic == "POSITION")) continue;
                foreach (var f in fields)
                {
                    var v = Variable(f.semantic);
                    // 引数が有効になる条件（引数の並びの中の #if）と、フィールドが有効になる条件の両方で囲む
                    var open = ShaderAnalyzer.OpenConditions(p.conditions) + ShaderAnalyzer.OpenConditions(f.conditions);
                    var close = ShaderAnalyzer.CloseConditions(f.conditions) + ShaderAnalyzer.CloseConditions(p.conditions);
                    if (!seenFields.Add(p.name + "|" + f.semantic + "|" + f.name + "|" + open)) continue;
                    load.Append(open).Append("    ").Append(v).Append(" = ").Append(p.name).Append('.').Append(f.name).Append(".xyz;\n").Append(close);
                    store.Append(open).Append("    ").Append(p.name).Append('.').Append(f.name).Append(".xyz = ").Append(v).Append(";\n").Append(close);
                }
                foundPosition = true;
                // 条件なしの引数で見つかったら、それで決まり。#if の枝ごとに型が違うときは、残りの枝も見る。
                if (p.conditions.Count == 0) break;
            }

            if (!foundPosition)
            {
                why = "頂点の位置（POSITION）の入力が見つかりません。";
                return null;
            }
            sb.Append(load);
            sb.Append("    EPS_DeformVertex(eps_p, eps_n, eps_t);\n");
            sb.Append(store);
            return sb.ToString();
        }

        private static string Variable(string semantic)
        {
            switch (semantic)
            {
                case "POSITION": return "eps_p";
                case "NORMAL": return "eps_n";
                default: return "eps_t";
            }
        }

        // ------------------------------------------------------------------
        // サーフェスシェーダー（#pragma surface）
        // ------------------------------------------------------------------
        private static string BuildSurfaceWrapper(ShaderAnalyzer analyzer, string options, out string newOptions, out string why)
        {
            why = "";
            newOptions = options;
            var sb = new StringBuilder();
            sb.Append("// ---- Easy Plug Socket ----\n");
            sb.Append("#include \"").Append(DeformInclude).Append("\"\n");

            var vm = Regex.Match(options, @"\bvertex\s*:\s*([A-Za-z_]\w*)");
            if (vm.Success)
            {
                var original = vm.Groups[1].Value;
                var defs = analyzer.FindFunctions(original);
                if (defs.Count == 0)
                {
                    why = "vertex:" + original + " の定義が見つかりません。";
                    return null;
                }
                var made = 0;
                foreach (var def in defs)
                {
                    var input = def.parameters.FirstOrDefault(p => !p.isOut);
                    if (input == null) continue;
                    sb.Append(ShaderAnalyzer.OpenConditions(def.conditions));
                    sb.Append("#ifndef EPS_WRAPPED_").Append(original).Append("\n#define EPS_WRAPPED_").Append(original).Append("\n");
                    sb.Append("void eps_surf_").Append(original).Append('(').Append(ParameterList(def.parameterText)).Append(")\n{\n");
                    sb.Append("    float3 eps_p = ").Append(input.name).Append(".vertex.xyz;\n");
                    sb.Append("    float3 eps_n = ").Append(input.name).Append(".normal;\n");
                    sb.Append("    float3 eps_t = ").Append(input.name).Append(".tangent.xyz;\n");
                    sb.Append("    EPS_DeformVertex(eps_p, eps_n, eps_t);\n");
                    sb.Append("    ").Append(input.name).Append(".vertex.xyz = eps_p;\n");
                    sb.Append("    ").Append(input.name).Append(".normal = eps_n;\n");
                    sb.Append("    ").Append(input.name).Append(".tangent.xyz = eps_t;\n");
                    sb.Append("    ").Append(original).Append('(').Append(string.Join(", ", def.parameters.Select(p => p.name).Distinct())).Append(");\n");
                    sb.Append("}\n#endif\n");
                    sb.Append(ShaderAnalyzer.CloseConditions(def.conditions));
                    made++;
                }
                if (made == 0)
                {
                    why = "vertex:" + original + " の引数を読み取れません。";
                    return null;
                }
                newOptions = options.Substring(0, vm.Groups[1].Index) + "eps_surf_" + original + options.Substring(vm.Groups[1].Index + vm.Groups[1].Length);
            }
            else
            {
                sb.Append("void eps_surf_vert(inout appdata_full v)\n{\n");
                sb.Append("    float3 eps_p = v.vertex.xyz;\n");
                sb.Append("    float3 eps_n = v.normal;\n");
                sb.Append("    float3 eps_t = v.tangent.xyz;\n");
                sb.Append("    EPS_DeformVertex(eps_p, eps_n, eps_t);\n");
                sb.Append("    v.vertex.xyz = eps_p;\n");
                sb.Append("    v.normal = eps_n;\n");
                sb.Append("    v.tangent.xyz = eps_t;\n");
                sb.Append("}\n");
                newOptions = options + " vertex:eps_surf_vert";
            }
            // 影のパスにも頂点の変形を反映させる
            if (!Regex.IsMatch(newOptions, @"\baddshadow\b") && !Regex.IsMatch(newOptions, @"\bnoshadow\b"))
            {
                newOptions += " addshadow";
            }
            return sb.ToString();
        }
    }
}
