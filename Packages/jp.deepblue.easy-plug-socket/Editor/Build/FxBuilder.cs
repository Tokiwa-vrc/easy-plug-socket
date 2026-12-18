// Easy Plug Socket (EPS)
// SPDX-License-Identifier: MIT

using System.Collections.Generic;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;

namespace DeepBlue.EasyPlugSocket.Editor
{
    /// <summary>条件 1 つ分。</summary>
    internal struct Cond
    {
        public AnimatorConditionMode mode;
        public float threshold;
        public string parameter;

        public static Cond Greater(string p, float v) => new Cond { mode = AnimatorConditionMode.Greater, parameter = p, threshold = v };
        public static Cond Less(string p, float v) => new Cond { mode = AnimatorConditionMode.Less, parameter = p, threshold = v };
        public static Cond True(string p) => new Cond { mode = AnimatorConditionMode.If, parameter = p, threshold = 0 };
        public static Cond False(string p) => new Cond { mode = AnimatorConditionMode.IfNot, parameter = p, threshold = 0 };
        public static Cond Is(string p, int v) => new Cond { mode = AnimatorConditionMode.Equals, parameter = p, threshold = v };
    }

    /// <summary>FX に足すアニメーターを組み立てる小さな道具。</summary>
    internal class FxBuilder
    {
        public readonly AnimatorController controller;
        private readonly HashSet<string> _params = new HashSet<string>();
        private AnimationClip _empty;

        public FxBuilder(string name)
        {
            controller = new AnimatorController { name = name };
        }

        public bool HasLayers => controller.layers.Length > 0;

        public void Float(string name, float def = 0f)
        {
            if (!_params.Add(name)) return;
            controller.AddParameter(new AnimatorControllerParameter { name = name, type = AnimatorControllerParameterType.Float, defaultFloat = def });
        }

        public void Int(string name, int def = 0)
        {
            if (!_params.Add(name)) return;
            controller.AddParameter(new AnimatorControllerParameter { name = name, type = AnimatorControllerParameterType.Int, defaultInt = def });
        }

        public void Bool(string name, bool def = false)
        {
            if (!_params.Add(name)) return;
            controller.AddParameter(new AnimatorControllerParameter { name = name, type = AnimatorControllerParameterType.Bool, defaultBool = def });
        }

        /// <summary>作ってあるパラメーターの初期値を変える（音の層のように、先に仮の初期値で作るもの向け）。</summary>
        public void SetBoolDefault(string name, bool def)
        {
            var ps = controller.parameters;
            for (var i = 0; i < ps.Length; i++)
            {
                if (ps[i].name != name) continue;
                ps[i].defaultBool = def;
                controller.parameters = ps;
                return;
            }
        }

        public AnimatorStateMachine Layer(string name)
        {
            var sm = new AnimatorStateMachine { name = name, hideFlags = HideFlags.HideInHierarchy };
            sm.entryPosition = new Vector3(0, 0);
            sm.anyStatePosition = new Vector3(0, -60);
            sm.exitPosition = new Vector3(0, -120);
            var layer = new AnimatorControllerLayer { name = name, defaultWeight = 1f, stateMachine = sm };
            controller.AddLayer(layer);
            return sm;
        }

        /// <summary>長さ 1 秒の空のクリップ（終了時間つきの遷移の基準になる）。</summary>
        public AnimationClip Empty
        {
            get
            {
                if (_empty == null)
                {
                    _empty = new AnimationClip { name = "EPS Empty" };
                    // 何も動かさないが、長さを 1 秒にするためのカーブ
                    _empty.SetCurve("__EPS_None__", typeof(GameObject), "m_IsActive", AnimationCurve.Constant(0f, 1f, 0f));
                }
                return _empty;
            }
        }

        public static AnimationClip Clip(string name)
        {
            return new AnimationClip { name = name };
        }

        public static void SetActive(AnimationClip clip, string path, bool on)
        {
            clip.SetCurve(path, typeof(GameObject), "m_IsActive", AnimationCurve.Constant(0f, 1f / 60f, on ? 1f : 0f));
        }

        public static void SetEnabled(AnimationClip clip, string path, System.Type type, bool on)
        {
            clip.SetCurve(path, type, "m_Enabled", AnimationCurve.Constant(0f, 1f / 60f, on ? 1f : 0f));
        }

        public static void SetFloat(AnimationClip clip, string path, System.Type type, string property, float value)
        {
            clip.SetCurve(path, type, property, AnimationCurve.Constant(0f, 1f / 60f, value));
        }

        public static void SetScale(AnimationClip clip, string path, Vector3 scale)
        {
            clip.SetCurve(path, typeof(Transform), "m_LocalScale.x", AnimationCurve.Constant(0f, 1f / 60f, scale.x));
            clip.SetCurve(path, typeof(Transform), "m_LocalScale.y", AnimationCurve.Constant(0f, 1f / 60f, scale.y));
            clip.SetCurve(path, typeof(Transform), "m_LocalScale.z", AnimationCurve.Constant(0f, 1f / 60f, scale.z));
        }

        /// <summary>アニメーターのパラメーターを動かすクリップ（AAP）。</summary>
        public static void SetParameter(AnimationClip clip, string parameter, float value)
        {
            clip.SetCurve("", typeof(Animator), parameter, AnimationCurve.Constant(0f, 1f / 60f, value));
        }

        public AnimatorState State(AnimatorStateMachine sm, string name, Motion motion, int column, int row)
        {
            var st = sm.AddState(name, new Vector3(260 * column, 70 * row));
            st.motion = motion != null ? motion : Empty;
            st.writeDefaultValues = false;
            return st;
        }

        /// <summary>すぐに移る遷移（条件はすべて AND）。</summary>
        public static AnimatorStateTransition Go(AnimatorState from, AnimatorState to, params Cond[] conds)
        {
            var t = from.AddTransition(to);
            Setup(t, false, 0f, conds);
            return t;
        }

        /// <summary>
        /// 状態に入ってから seconds 秒たったら、条件なしで移る遷移。
        /// わざと条件を付けられないようにしてある。終了時刻と条件を両方付けると、条件はその時刻の 1 フレームでしか
        /// 見られず、外れると 2 度と移らない。条件つきで待ちたいときは「待つための状態」を別に作り、
        /// そこから条件だけの遷移（Go）で戻れるようにする。
        ///
        /// 終了時刻は「クリップの長さの何倍か」で表すので、状態のクリップの長さで割って秒に合わせる
        /// （オン・オフを切り替えるだけのクリップは 1/60 秒しかない）。クリップを作り終えてから呼ぶこと。
        /// </summary>
        public static AnimatorStateTransition GoAfter(AnimatorState from, AnimatorState to, float seconds)
        {
            var clip = from.motion as AnimationClip;
            var length = clip != null && clip.length > 1e-4f ? clip.length : 1f;
            var t = from.AddTransition(to);
            Setup(t, true, seconds / length, new Cond[0]);
            return t;
        }

        public static AnimatorStateTransition Any(AnimatorStateMachine sm, AnimatorState to, params Cond[] conds)
        {
            var t = sm.AddAnyStateTransition(to);
            Setup(t, false, 0f, conds);
            t.canTransitionToSelf = false;
            return t;
        }

        private static void Setup(AnimatorStateTransition t, bool exitTime, float seconds, Cond[] conds)
        {
            t.hasExitTime = exitTime;
            t.exitTime = seconds;
            t.hasFixedDuration = true;
            t.duration = 0f;
            t.offset = 0f;
            t.interruptionSource = TransitionInterruptionSource.None;
            foreach (var c in conds) t.AddCondition(c.mode, c.threshold, c.parameter);
        }

        public static BlendTree DirectTree(string name)
        {
            return new BlendTree { name = name, blendType = BlendTreeType.Direct, useAutomaticThresholds = false, hideFlags = HideFlags.HideInHierarchy };
        }

        public static void AddDirect(BlendTree tree, Motion motion, string weightParameter)
        {
            var children = new List<ChildMotion>(tree.children)
            {
                new ChildMotion { motion = motion, directBlendParameter = weightParameter, timeScale = 1f }
            };
            tree.children = children.ToArray();
        }

        public static BlendTree Tree1D(string name, string parameter, params (float threshold, Motion motion)[] items)
        {
            var tree = new BlendTree { name = name, blendType = BlendTreeType.Simple1D, blendParameter = parameter, useAutomaticThresholds = false, hideFlags = HideFlags.HideInHierarchy };
            var children = new List<ChildMotion>();
            foreach (var (threshold, motion) in items)
            {
                children.Add(new ChildMotion { motion = motion, threshold = threshold, timeScale = 1f });
            }
            tree.children = children.ToArray();
            return tree;
        }

        public static string PathOf(Transform t, Transform root)
        {
            return AnimationUtility.CalculateTransformPath(t, root);
        }
    }
}
