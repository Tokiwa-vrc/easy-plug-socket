// Easy Plug Socket (EPS)
// SPDX-License-Identifier: MIT

using System;
using DeepBlue.EasyPlugSocket.Editor;
using nadena.dev.ndmf;
using UnityEngine;

[assembly: ExportsPlugin(typeof(EPSPlugin))]

namespace DeepBlue.EasyPlugSocket.Editor
{
    /// <summary>
    /// NDMF のプラグイン。アップロード時と再生時に、EPS の部品から Contact・アニメーター・メニューを作る。
    ///
    /// 1. Generating（Modular Avatar より前）：オブジェクトと MA の部品（Merge Animator・Parameters・Menu）を作る。
    ///    パラメーターの固定名（EPSNames）はこの段階で決まる。
    /// 2. Transforming（Modular Avatar より後）：ボーンへの移動が済んだあとの大きさで Contact の寸法を決め、
    ///    プラグのメッシュとマテリアルを仕上げる。
    /// 3. Optimizing（VRCFury より後、Avatar Optimizer より前）：旧方式（TPS・DPS）向けの部品を入れ、
    ///    自分の SPS プラグ向けのタグを足す。VRCFury は旧方式の部品を見つけると自分の SPS ソケットに作り替えるので、
    ///    その処理が済んでから入れる。
    /// </summary>
    internal class EPSPlugin : Plugin<EPSPlugin>
    {
        public override string QualifiedName => "jp.deepblue.easy-plug-socket";
        public override string DisplayName => "Easy Plug Socket";
        public override Color? ThemeColor => new Color(1f, 0.35f, 0.6f, 1f);

        protected override void Configure()
        {
            InPhase(BuildPhase.Generating)
                .BeforePlugin("nadena.dev.modular-avatar")
                .Run("EPS: 部品を作る", ctx =>
                {
                    try
                    {
                        EPSBuilder.Generate(ctx);
                    }
                    catch (Exception e)
                    {
                        Debug.LogException(e);
                        ErrorReport.ReportException(e);
                    }
                });

            InPhase(BuildPhase.Transforming)
                .AfterPlugin("nadena.dev.modular-avatar")
                .Run("EPS: 寸法とマテリアルを仕上げる", ctx =>
                {
                    try
                    {
                        EPSBuilder.Finish(ctx);
                    }
                    catch (Exception e)
                    {
                        Debug.LogException(e);
                        ErrorReport.ReportException(e);
                    }
                });

            // VRCFury は NDMF の Transforming と Optimizing のあいだで動く。そのあと、Avatar Optimizer より前。
            InPhase(BuildPhase.Optimizing)
                .BeforePlugin("com.anatawa12.avatar-optimizer")
                .Run("EPS: ほかの道具のあとの仕上げ", ctx =>
                {
                    try
                    {
                        EPSBuilder.Late(ctx);
                    }
                    catch (Exception e)
                    {
                        Debug.LogException(e);
                        ErrorReport.ReportException(e);
                    }
                });
        }
    }
}
