#if UNITY_EDITOR
// Easy Plug Socket (EPS)
// SPDX-License-Identifier: MIT

using System.Collections.Generic;
using System.Linq;
using nadena.dev.ndmf;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;
using VRC.SDK3.Avatars.Components;
using VRC.SDKBase;

namespace DeepBlue.EasyPlugSocket.Editor
{
    internal static partial class EPSBuilder
    {
        private const string SoundSetFolder = "Packages/jp.deepblue.easy-plug-socket/SoundSets/";

        /// <summary>場所の種類に合った、同梱の音のセットを探す。</summary>
        internal static EPSSoundSet DefaultSoundSet(EPSSocketKind kind)
        {
            string file;
            switch (kind)
            {
                case EPSSocketKind.Mouth: file = "EPS Sound Mouth.asset"; break;
                case EPSSocketKind.Chest: file = "EPS Sound Chest.asset"; break;
                case EPSSocketKind.Front: file = "EPS Sound Front.asset"; break;
                case EPSSocketKind.Back: file = "EPS Sound Back.asset"; break;
                case EPSSocketKind.Hand:
                case EPSSocketKind.RightHand:
                case EPSSocketKind.LeftHand: file = "EPS Sound Hand.asset"; break;
                default: file = "EPS Sound Other.asset"; break;
            }
            return AssetDatabase.LoadAssetAtPath<EPSSoundSet>(SoundSetFolder + file);
        }

        private static AudioClip[] Clips(AudioClip[] clips)
        {
            return clips == null ? new AudioClip[0] : clips.Where(c => c != null).ToArray();
        }

        /// <summary>空の段を、近い段の音で埋める（まず弱い側、次に強い側）。</summary>
        private static AudioClip[][] FillTiers(params AudioClip[][] tiers)
        {
            var result = new AudioClip[tiers.Length][];
            for (var i = 0; i < tiers.Length; i++)
            {
                result[i] = tiers[i];
                if (result[i].Length > 0) continue;
                for (var d = 1; d < tiers.Length; d++)
                {
                    if (i - d >= 0 && tiers[i - d].Length > 0) { result[i] = tiers[i - d]; break; }
                    if (i + d < tiers.Length && tiers[i + d].Length > 0) { result[i] = tiers[i + d]; break; }
                }
            }
            return result;
        }

        private static readonly string[] TierNames = { "Shallow", "Normal", "Fast", "Hard" };

        /// <summary>
        /// 音のレイヤーを作る。音は全員のクライアントでそれぞれ計算して鳴らすので、同期パラメーターは「音」のオン・オフ 1 つだけ。
        ///
        /// 判定に使うのは、入口に置いた小さな受け手の 3 つの値：
        ///   値そのもの（0 より大きい = プラグが入口を通っている）
        ///   _SenderVelocityZ（外向きの速さ、メートル毎秒。負が「入れる向き」）
        ///   _SenderLocalPositionZ（プラグの真ん中の位置。負 = 半分以上入っている）
        ///
        /// 鳴らし方：
        ///   入れる動き・抜く動きが始まるたびに、そのときの強さの段から 1 回分を 1 つ鳴らす。
        ///   段は 4 つ。プラグが半分より浅いあいだは「浅め」。半分以上入っているときは、
        ///   動きの速さで「普通目」→「やや激し目」→「かなり激し目」。
        ///   速い動きで奥まで入って止まったときは「当たった音」、完全に抜けたときは「抜けた音」。
        ///
        /// 時間待ちは、どれも「条件なしで時間だけ待つ遷移」にしてある。
        /// 終了時刻と条件を 1 つの遷移に両方付けると、条件はその時刻の 1 フレームでしか見られないため。
        /// </summary>
        private static bool BuildSound(BuildContext ctx, FxBuilder fx, SocketBuild s, Transform avatarRoot)
        {
            var sound = s.sound;
            if (sound == null) return false;

            var set = sound.soundSet != null ? sound.soundSet : DefaultSoundSet(s.component.kind);
            // 音声ファイルが入っていないセットのときは、レイヤーを作らない
            if (set == null || set.ClipCount == 0)
            {
                DropTouch(s);
                return false;
            }

            var ins = FillTiers(Clips(set.shallowIn), Clips(set.normalIn), Clips(set.fastIn), Clips(set.hardIn));
            var outs = FillTiers(Clips(set.shallowOut), Clips(set.normalOut), Clips(set.fastOut), Clips(set.hardOut));
            var hit = Clips(set.hit);
            var exit = Clips(set.exit);

            // 手で触れたときの音（プラグの検出が無いソケットでも、これだけは作れる）
            var touchBuilt = BuildTouch(fx, s, avatarRoot, sound, ins[0].Concat(outs[0]).Distinct().ToArray());
            if (s.senseParamO == null && s.senseParamS == null) return touchBuilt;

            // ---- AudioSource ----
            // 入れる音と抜く音は別々に鳴らす（次の音が前の音の余韻を切らないように）。
            // 当たった音と抜けた音は、鳴る場面が重ならないので 1 つを共用する。
            var audioRoot = Child(s.container.transform, "Audio");
            s.inSource = AddAudio(audioRoot.transform, "In", sound, false);
            s.outSource = AddAudio(audioRoot.transform, "Out", sound, false);
            s.accentSource = AddAudio(audioRoot.transform, "Accent", sound, false);
            var inPath = FxBuilder.PathOf(s.inSource.transform, avatarRoot);
            var outPath = FxBuilder.PathOf(s.outSource.transform, avatarRoot);
            var accentPath = FxBuilder.PathOf(s.accentSource.transform, avatarRoot);

            // ---- パラメーター ----
            var parties = new List<(string present, string velocity, string position)>();
            foreach (var p in new[] { s.senseParamO, s.senseParamS })
            {
                if (p == null) continue;
                var v = p + "_SenderVelocityZ";
                var z = p + "_SenderLocalPositionZ";
                fx.Float(p);
                fx.Float(v);
                fx.Float(z);
                // 使わない成分も、受け手が書き込むので用意しておく
                fx.Float(p + "_SenderVelocityX");
                fx.Float(p + "_SenderVelocityY");
                fx.Float(p + "_SenderVelocityMagnitude");
                fx.Float(p + "_SenderLocalPositionX");
                fx.Float(p + "_SenderLocalPositionY");
                parties.Add((p, v, z));
            }
            var on = EPSNames.SoundParameter;
            fx.Bool(on, true);
            var tier = "EPS/T/" + s.index;
            fx.Float(tier);

            const float present = 0.0005f;
            const float move = 0.06f;   // 動き始めとみなす速さ（m/s）
            const float stop = 0.03f;   // 止まったとみなす速さ（m/s）
            var fast = Mathf.Max(move + 0.01f, sound.fastThreshold);
            var hard = Mathf.Max(fast + 0.01f, sound.hardThreshold);

            // ---- 速さの段を覚えておくレイヤー ----
            // 動きが始まった瞬間はまだ遅いので、その瞬間の速さだけでは段を決められない。
            // 直前までの動きの速さ（入れる向き・抜く向きのどちらも）を 0.7 秒ほど覚えておき、次の音の段に使う。
            //   0 = 普通目まで、1 = やや激し目、2 = かなり激し目
            {
                AnimationClip TierClip(int value)
                {
                    var clip = FxBuilder.Clip("EPS Tier " + s.index + " = " + value);
                    // 長さは 1 秒（時間待ちの基準）
                    clip.SetCurve("", typeof(Animator), tier, AnimationCurve.Constant(0f, 1f, value));
                    return clip;
                }
                var c0 = TierClip(0);
                var c1 = TierClip(1);
                var c2 = TierClip(2);
                var tm = fx.Layer("EPS Tier " + s.index);
                var t0 = fx.State(tm, "Normal", c0, 1, 0);
                var t1 = fx.State(tm, "Fast", c1, 2, 0);
                var t1Keep = fx.State(tm, "Fast (Keep)", c1, 2, 1);
                var t2 = fx.State(tm, "Hard", c2, 3, 0);
                var t2Keep = fx.State(tm, "Hard (Keep)", c2, 3, 1);
                tm.defaultState = t0;

                foreach (var (p, v, z) in parties)
                {
                    foreach (var st in new[] { t0, t1, t1Keep, t2Keep })
                    {
                        FxBuilder.Go(st, t2, Cond.Greater(p, present), Cond.Less(v, -hard));
                        FxBuilder.Go(st, t2, Cond.Greater(p, present), Cond.Greater(v, hard));
                    }
                    foreach (var st in new[] { t0, t1Keep })
                    {
                        FxBuilder.Go(st, t1, Cond.Greater(p, present), Cond.Less(v, -fast));
                        FxBuilder.Go(st, t1, Cond.Greater(p, present), Cond.Greater(v, fast));
                    }
                }
                // その速さを下回ったら「覚えている」状態へ。0.7 秒のあいだに速さが戻らなければ、1 段下げる。
                var belowHard = new List<Cond>();
                var belowFast = new List<Cond>();
                foreach (var (p, v, z) in parties)
                {
                    belowHard.Add(Cond.Greater(v, -hard));
                    belowHard.Add(Cond.Less(v, hard));
                    belowFast.Add(Cond.Greater(v, -fast));
                    belowFast.Add(Cond.Less(v, fast));
                }
                FxBuilder.Go(t2, t2Keep, belowHard.ToArray());
                FxBuilder.Go(t1, t1Keep, belowFast.ToArray());
                FxBuilder.GoAfter(t2Keep, t1Keep, 0.7f);
                FxBuilder.GoAfter(t1Keep, t0, 0.7f);
            }

            // ---- 抜き差しのレイヤー ----
            var sm = fx.Layer("EPS Sound " + s.index);
            var idle = fx.State(sm, "Idle", null, 1, 0);
            var inStart = fx.State(sm, "In (Start)", null, 2, 0);
            var inDecide = fx.State(sm, "In (Decide)", null, 3, 0);
            var inPlay = new AnimatorState[4];
            for (var i = 0; i < 4; i++) inPlay[i] = fx.State(sm, "In " + TierNames[i], null, 4, i);
            var track0 = fx.State(sm, "In (Slow)", null, 5, 0);
            var track1 = fx.State(sm, "In (Fast)", null, 5, 1);
            var track2 = fx.State(sm, "In (Hard)", null, 5, 2);
            var hitFast = fx.State(sm, "Hit", null, 6, 1);
            var hitHard = fx.State(sm, "Hit (Hard)", null, 6, 2);
            var hold = fx.State(sm, "Hold", null, 7, 0);
            var outStart = fx.State(sm, "Out (Start)", null, 2, 5);
            var outDecide = fx.State(sm, "Out (Decide)", null, 3, 5);
            var outPlay = new AnimatorState[4];
            for (var i = 0; i < 4; i++) outPlay[i] = fx.State(sm, "Out " + TierNames[i], null, 4, 5 + i);
            var outMove = fx.State(sm, "Out", null, 5, 5);
            var exitWait = fx.State(sm, "Exit (Wait)", null, 7, 5);
            var exitPlay = fx.State(sm, "Exit", null, 7, 6);
            sm.defaultState = idle;

            for (var i = 0; i < 4; i++)
            {
                Play(inPlay[i], inPath, ins[i], sound.volume);
                Play(outPlay[i], outPath, outs[i], sound.volume);
            }
            Play(hitFast, accentPath, hit, sound.volume * 0.75f);
            Play(hitHard, accentPath, hit, sound.volume);
            Play(exitPlay, accentPath, exit, sound.volume);

            // 「音」がオフになったら、どこからでも待機へ
            FxBuilder.Any(sm, idle, Cond.False(on));

            // 動き始めた（入れる向き／抜く向き）
            foreach (var (p, v, z) in parties)
            {
                FxBuilder.Go(idle, inStart, Cond.True(on), Cond.Greater(p, present), Cond.Less(v, -move));
                FxBuilder.Go(idle, outStart, Cond.True(on), Cond.Greater(p, present), Cond.Greater(v, move));
                // 当たった音の状態からは、入れる向きには移らない。当たった音は速さが落ちきる前に鳴らすので、
                // その時点ではまだ「入れる向きに動いている」と読めてしまい、入れる音が二重に鳴るため。
                foreach (var st in new[] { hold, outMove })
                {
                    FxBuilder.Go(st, inStart, Cond.Greater(p, present), Cond.Less(v, -move));
                }
                // （入れる動きを追っている状態から抜く向きへ移る遷移は、順番に意味があるので、下の Track でまとめて作る）
                foreach (var st in new[] { hold, hitFast, hitHard })
                {
                    FxBuilder.Go(st, outStart, Cond.Greater(p, present), Cond.Greater(v, move));
                }
            }

            // 動き始めてから少し待って（速さが乗るのを待つ）、段を決める
            FxBuilder.GoAfter(inStart, inDecide, 0.04f);
            FxBuilder.GoAfter(outStart, outDecide, 0.04f);

            // 段を決める。遷移は上から順に見られ、最初に当てはまったものが選ばれる。
            void Decide(AnimatorState from, AnimatorState[] to, bool inward)
            {
                // 1. プラグが半分より浅い → 浅め
                foreach (var (p, v, z) in parties) FxBuilder.Go(from, to[0], Cond.Greater(p, present), Cond.Greater(z, 0f));
                // 2. いまの速さ、または覚えている段 → かなり激し目
                foreach (var (p, v, z) in parties)
                {
                    FxBuilder.Go(from, to[3], inward ? Cond.Less(v, -hard) : Cond.Greater(v, hard));
                }
                FxBuilder.Go(from, to[3], Cond.Greater(tier, 1.5f));
                // 3. やや激し目
                foreach (var (p, v, z) in parties)
                {
                    FxBuilder.Go(from, to[2], inward ? Cond.Less(v, -fast) : Cond.Greater(v, fast));
                }
                FxBuilder.Go(from, to[2], Cond.Greater(tier, 0.5f));
                // 4. それ以外 → 普通目
                FxBuilder.Go(from, to[1], Cond.Less(tier, 0.5f));
            }
            Decide(inDecide, inPlay, true);
            Decide(outDecide, outPlay, false);

            // 音を鳴らしたら、動きを追う状態へ（「音」がオンのあいだは必ず次のフレームで移る）。
            // 「やや激し目」「かなり激し目」で鳴らしたときは、その段から追い始める
            // （とても速い往復では、段を 1 つずつ上げていると折り返しに間に合わない）。
            var trackOf = new[] { track0, track0, track1, track2 };
            for (var i = 0; i < 4; i++)
            {
                FxBuilder.Go(inPlay[i], trackOf[i], Cond.True(on));
                FxBuilder.Go(outPlay[i], outMove, Cond.True(on));
            }

            var gone = parties.Select(t => Cond.Less(t.present, present)).ToArray();

            // 入れる動きを追う。遷移は上から順に見られ、最初に当てはまったものが選ばれるので、並べる順番に意味がある：
            //   1. 速さの段を上げる（当たった音の強さを決めるため）
            //   2. 止まった・折り返した → 当たった音（速かったときだけ。半分以上入っているときだけ鳴らす設定もある）
            //   3. 抜く向きに動き始めた
            //   4. 止まった → 待つ
            //   5. プラグが見えなくなった
            // 2 を 3 より先にするのは、速い往復では「止まった」と「抜く向きに動き始めた」が同じフレームで成り立ち、
            // 3 が先だと当たった音が抜けるため。
            // VRChat が出す速さはなめらかにされていて、止まってから 0 に落ちるまで少し時間がかかる。
            // 速い段ほど「止まった」とみなす速さを上げて、音の遅れを小さくする。
            void Track(AnimatorState from, AnimatorState up, float upSpeed, AnimatorState hitState, float stopSpeed)
            {
                if (up != null)
                {
                    foreach (var (p, v, z) in parties) FxBuilder.Go(from, up, Cond.Less(v, -upSpeed));
                }
                var stopped = parties.Select(t => Cond.Greater(t.velocity, -stopSpeed)).ToArray();
                if (hitState != null && hit.Length > 0)
                {
                    foreach (var (p, v, z) in parties)
                    {
                        var conds = new List<Cond>(stopped) { Cond.Greater(p, present) };
                        if (sound.hitOnlyWhenDeep) conds.Add(Cond.Less(z, 0f));
                        FxBuilder.Go(from, hitState, conds.ToArray());
                    }
                }
                foreach (var (p, v, z) in parties) FxBuilder.Go(from, outStart, Cond.Greater(p, present), Cond.Greater(v, move));
                FxBuilder.Go(from, hold, stopped);
                FxBuilder.Go(from, exitWait, gone);
            }
            Track(track0, track1, fast, null, stop);
            Track(track1, track2, hard, hitFast, Mathf.Max(stop, fast * 0.3f));
            Track(track2, null, 0f, hitHard, Mathf.Max(stop, hard * 0.3f));
            FxBuilder.GoAfter(hitFast, hold, 0.08f);
            FxBuilder.GoAfter(hitHard, hold, 0.08f);

            // 抜く動きが止まった
            FxBuilder.Go(outMove, hold, parties.Select(t => Cond.Less(t.velocity, stop)).ToArray());

            // プラグが見えなくなった → 少し待って、戻らなければ「抜けた」
            // （まわりに Contact が多いと、値が一瞬だけ 0 になることがある。それを抜けたと数えないための猶予）
            foreach (var st in new[] { hold, outMove })
            {
                FxBuilder.Go(st, exitWait, gone);
            }
            foreach (var (p, v, z) in parties) FxBuilder.Go(exitWait, hold, Cond.Greater(p, present));
            FxBuilder.GoAfter(exitWait, exitPlay, 0.15f);
            FxBuilder.GoAfter(exitPlay, idle, 0.1f);
            return true;
        }

        private static void DropTouch(SocketBuild s)
        {
            if (s.touchRoot != null) UnityEngine.Object.DestroyImmediate(s.touchRoot);
            s.touchRoot = null;
            s.touch = null;
            s.touchParam = null;
        }

        /// <summary>
        /// 手で触れたときの音のレイヤーを作る。
        ///
        /// 手（自分の手・ほかの人の手）が入口に触れるたびに 1 つ、触れたまま動かすたびに 1 つ、「浅め」の音を鳴らす。
        /// メニューの「音」がオンなら、ソケットがオフでも鳴る。プラグが入口を通っているあいだは鳴らさない
        /// （小道具を持つ手が入口に近づいたときに、抜き差しの音と重ならないように）。
        ///
        /// 「動かすたび」は、次のどちらかで数える：
        ///   止まっていた手が動き始めた（左右・上下・前後のどれかの向きに、決めた速さを超えた）
        ///   動いていた向きの逆へ折り返した
        /// 速さの大きさだけで見ると、速い往復の折り返しでは値が 0 近くまで落ちる瞬間をフレームが飛び越えて、
        /// 数え漏らすことがある。向きの符号で見れば、飛び越えても折り返しが分かる。
        /// </summary>
        private static bool BuildTouch(FxBuilder fx, SocketBuild s, Transform avatarRoot, EPSSound sound, AudioClip[] clips)
        {
            if (s.touchRoot == null) return false;
            if (clips.Length == 0)
            {
                DropTouch(s);
                return false;
            }

            // 折り返しのたびに前の音の余韻を切らないように、向きごとに 2 つを交互に使う。
            var audioRoot = Child(s.touchRoot.transform, "Audio");
            var pathA = FxBuilder.PathOf(AddAudio(audioRoot.transform, "A", sound, false).transform, avatarRoot);
            var pathB = FxBuilder.PathOf(AddAudio(audioRoot.transform, "B", sound, false).transform, avatarRoot);

            var h = s.touchParam;
            var speed = h + "_SenderVelocityMagnitude";
            var axes = new[] { h + "_SenderVelocityX", h + "_SenderVelocityY", h + "_SenderVelocityZ" };
            fx.Float(h);
            fx.Float(speed);
            foreach (var a in axes) fx.Float(a);
            var on = EPSNames.SoundParameter;
            fx.Bool(on, true);

            const float present = 0.0005f;
            const float move = 0.10f;   // 動き始め・折り返しとみなす速さ（m/s）。手は細かく揺れるので、プラグより高め
            const float quick = 0.25f;  // 動き始めの向きを決めるとき、先に見る速さ（いちばん大きく動いている向きを選びやすくする）
            const float stop = 0.04f;   // 止まったとみなす速さ（m/s）

            // プラグが入口を通っているか。入口の受け手はソケットと一緒にオフになるので、
            // オン・オフのあるソケットでは「ソケットがオン」のときだけ、その値を信用する。
            var plugs = new[] { s.senseParamO, s.senseParamS }.Where(p => p != null).ToList();
            foreach (var p in plugs) fx.Float(p);
            if (s.hasToggle) fx.Bool(s.parameter, s.component.defaultOn);
            var plugGone = new List<Cond[]>();
            if (plugs.Count > 0)
            {
                if (s.hasToggle) plugGone.Add(new[] { Cond.False(s.parameter) });
                plugGone.Add(plugs.Select(p => Cond.Less(p, present)).ToArray());
            }
            else
            {
                plugGone.Add(new Cond[0]);
            }
            Cond[] With(Cond[] a, params Cond[] b) => a.Concat(b).ToArray();

            var sm = fx.Layer("EPS Touch " + s.index);
            var idle = fx.State(sm, "Idle", null, 1, 0);
            var blocked = fx.State(sm, "Plug (Wait)", null, 1, 2);
            var touch = fx.State(sm, "Touch", null, 2, 0);
            var rest = fx.State(sm, "Rest", null, 3, 0);
            var lost = fx.State(sm, "Lost (Wait)", null, 3, 2);
            // 向き：0 = +X、1 = -X、2 = +Y、3 = -Y、4 = +Z、5 = -Z（受け手の軸。逆向きは番号 ^ 1）
            var dirNames = new[] { "+X", "-X", "+Y", "-Y", "+Z", "-Z" };
            Cond Toward(int dir, float v) => dir % 2 == 0 ? Cond.Greater(axes[dir / 2], v) : Cond.Less(axes[dir / 2], -v);
            var play = new AnimatorState[6];
            var track = new AnimatorState[6];
            for (var i = 0; i < 6; i++)
            {
                play[i] = fx.State(sm, "Move " + dirNames[i], null, 4, i);
                track[i] = fx.State(sm, "Track " + dirNames[i], null, 5, i);
            }
            sm.defaultState = idle;

            Play(touch, pathA, clips, sound.volume);
            for (var i = 0; i < 6; i++) Play(play[i], i % 2 == 0 ? pathA : pathB, clips, sound.volume);

            // 「音」がオフになったら、どこからでも待機へ
            FxBuilder.Any(sm, idle, Cond.False(on));
            // プラグが入口を通り始めたら、どこからでも「プラグ待ち」へ
            foreach (var p in plugs)
            {
                if (s.hasToggle) FxBuilder.Any(sm, blocked, Cond.True(on), Cond.True(s.parameter), Cond.Greater(p, present));
                else FxBuilder.Any(sm, blocked, Cond.True(on), Cond.Greater(p, present));
            }
            // プラグが抜けた。手がまだ触れていても、ここでは鳴らさない（抜けた音と重なる）。そのあと動かしたら鳴る。
            foreach (var gone in plugGone)
            {
                if (plugs.Count == 0) break;
                FxBuilder.Go(blocked, rest, With(gone, Cond.Greater(h, present)));
                FxBuilder.Go(blocked, idle, With(gone, Cond.Less(h, present)));
            }

            // 触れた
            foreach (var gone in plugGone) FxBuilder.Go(idle, touch, With(gone, Cond.True(on), Cond.Greater(h, present)));
            // 触れた音のすぐあとに、同じ動きで「動かした音」が続けて鳴らないように、少し待つ
            FxBuilder.GoAfter(touch, rest, 0.2f);

            // 止まっている：手が離れたか、動き始めたか（遷移は上から順に見られる）
            FxBuilder.Go(rest, lost, Cond.Less(h, present));
            foreach (var v in new[] { quick, move })
            {
                for (var i = 0; i < 6; i++) FxBuilder.Go(rest, play[i], Toward(i, v));
            }

            for (var i = 0; i < 6; i++)
            {
                // 鳴らしてから少しのあいだは、次の音を鳴らさない
                FxBuilder.GoAfter(play[i], track[i], 0.14f);
                FxBuilder.Go(track[i], lost, Cond.Less(h, present));
                // 折り返した
                FxBuilder.Go(track[i], play[i ^ 1], Toward(i ^ 1, move));
                // 止まった
                FxBuilder.Go(track[i], rest, Cond.Less(speed, stop));
            }

            // 手が見えなくなった → 少し待って、戻らなければ「離れた」
            // （まわりに Contact が多いと、値が一瞬だけ 0 になることがある。それを離れたと数えないための猶予）
            FxBuilder.Go(lost, rest, Cond.Greater(h, present));
            FxBuilder.GoAfter(lost, idle, 0.15f);
            return true;
        }

        private static AudioSource AddAudio(Transform parent, string name, EPSSound sound, bool loop)
        {
            var go = Child(parent, name);
            var source = go.AddComponent<AudioSource>();
            source.playOnAwake = false;
            source.loop = loop;
            source.volume = sound.volume;
            source.spatialBlend = 1f;
            source.rolloffMode = AudioRolloffMode.Linear;
            source.minDistance = 0.1f;
            source.maxDistance = Mathf.Max(0.2f, sound.maxDistance);
            source.dopplerLevel = 0f;
            source.priority = 100;
            var spatial = go.AddComponent<VRCSpatialAudioSource>();
            spatial.Gain = 5f;
            spatial.Near = 0f;
            spatial.Far = Mathf.Max(0.2f, sound.maxDistance);
            spatial.VolumetricRadius = 0f;
            spatial.EnableSpatialization = true;
            spatial.UseAudioSourceVolumeCurve = true;
            return source;
        }

        /// <summary>状態に入ったときに、clips の中から 1 つ選んで鳴らす。空のときは何もしない。</summary>
        private static void Play(AnimatorState state, string sourcePath, AudioClip[] clips, float volume)
        {
            if (clips == null || clips.Length == 0) return;
            foreach (var clip in clips) EnsureLoadInBackground(clip);
            var play = state.AddStateMachineBehaviour<VRCAnimatorPlayAudio>();
            play.SourcePath = sourcePath;
            play.PlaybackOrder = clips.Length > 1 ? VRC_AnimatorPlayAudio.Order.UniqueRandom : VRC_AnimatorPlayAudio.Order.Random;
            play.Clips = clips;
            play.ClipsApplySettings = VRC_AnimatorPlayAudio.ApplySettings.AlwaysApply;
            play.Volume = new Vector2(volume * 0.9f, volume);
            play.VolumeApplySettings = VRC_AnimatorPlayAudio.ApplySettings.AlwaysApply;
            play.Pitch = new Vector2(0.95f, 1.06f);
            play.PitchApplySettings = VRC_AnimatorPlayAudio.ApplySettings.AlwaysApply;
            play.Loop = false;
            play.LoopApplySettings = VRC_AnimatorPlayAudio.ApplySettings.AlwaysApply;
            play.DelayInSeconds = 0f;
            play.PlayOnEnter = true;
            play.StopOnEnter = true;
            play.PlayOnExit = false;
            play.StopOnExit = false;
        }

        /// <summary>
        /// VRChat SDK は、VRC Animator Play Audio で鳴らす音のうち、読み込み方が「Decompress On Load」で
        /// 「Load In Background」がオフのものがあると、アップロードを止める。
        /// 同梱の音は最初からオンにしてある。利用者が音のセットに入れた音は、ここでその音の取り込み設定をオンにする。
        /// </summary>
        private static void EnsureLoadInBackground(AudioClip clip)
        {
            if (clip == null || clip.loadType != AudioClipLoadType.DecompressOnLoad || clip.loadInBackground) return;
            var path = AssetDatabase.GetAssetPath(clip);
            if (AssetImporter.GetAtPath(path) is AudioImporter importer)
            {
                importer.loadInBackground = true;
                importer.SaveAndReimport();
            }
            if (clip.loadInBackground)
            {
                Debug.Log("[EPS] 音「" + path + "」の「Load In Background」をオンにしました（VRChat のアップロードの条件です）。", clip);
            }
            else
            {
                Debug.LogError("[EPS] 音「" + (string.IsNullOrEmpty(path) ? clip.name : path) + "」の「Load In Background」をオンにできませんでした。"
                               + "このままだと VRChat にアップロードできません。Project ウィンドウでこの音を選び、Inspector の「Load In Background」にチェックを入れて「Apply」を押してください。", clip);
            }
        }
    }
}
#endif
