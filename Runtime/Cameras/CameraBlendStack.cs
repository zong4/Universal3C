using System.Collections.Generic;
using UnityEngine;

namespace Universal3C.Cameras
{
    /// <summary>
    /// 镜头的过渡栈（思路同 UE Gameplay Cameras 的 Blend Stack）。
    /// 每一层是一个 Rig 和它自己的过渡进度。最底下一层是起点，每往上一层，就在下面所有层混合出来的结果上，按自己的进度混合到自己的 Rig。
    /// - 切换 = 在最上面压一层，下面的层照样每帧算（跟着角色走）；最上面一层的过渡走完，下面的层就没用了，弹掉
    /// - 所以过渡中途又切换（比如还没过渡完就落地了），新过渡从"屏幕上现在的样子"开始，画面不跳
    /// - 朝向只由最上面一层（当前 Rig）算：只有它跑 Orbit 阶段（读输入、自动回正），下面的层跳过 Orbit、直接用这个朝向
    /// - 同一个 Rig 在栈里出现两次（A → B 中途又切回 A）时每帧只算一次，不然它的平滑状态一帧会走两步
    /// 不知道单个 Rig 的姿态怎么算（要目标、默认视野、全局模块的默认参数），由调用的人传进来。
    /// 已知问题：下面的层还在推进自己的进度，切回去时镜头会先往旧目标冲一下再掉头
    /// </summary>
    internal sealed class CameraBlendStack
    {
        // ---------------- 类型和常量 ----------------

        /// <summary>算一个 Rig 这一帧的姿态。runOrbit = false 时跳过 Orbit 阶段，朝向就是传进来的 yaw / pitch</summary>
        public delegate CameraPose RigEvaluator(CameraRig rig, bool runOrbit, float yaw, float pitch);

        // 过渡栈的一层：一个 Rig 和它自己的过渡进度
        private struct Layer
        {
            public CameraRig Rig;
            public float Duration;   // 过渡多久（秒），0 = 直接到位
            public float Elapsed;    // 已经过了多久

            public float Weight => Duration > 0f ? Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(Elapsed / Duration)) : 1f;
            public bool Done => Duration <= 0f || Elapsed >= Duration;
        }

        // 最多几层。连续切换比过渡还快、超过这个数时，丢掉最底下一层（会有一点跳，几乎遇不到）
        private const int MaxLayers = 4;

        // ---------------- 对外（属性、事件） ----------------

        /// <summary>现在用的 Rig：最上面一层（过渡中是要切过去的那个）。栈是空的时候是 null</summary>
        public CameraRig Current => _layers.Count > 0 ? _layers[_layers.Count - 1].Rig : null;

        /// <summary>正从哪个 Rig 过渡过来：最上面一层的下面那层。不在过渡中是 null</summary>
        public CameraRig Previous => _layers.Count > 1 ? _layers[_layers.Count - 2].Rig : null;

        /// <summary>最上面一层占多少（0～1），不在过渡中是 1</summary>
        public float Weight => _layers.Count > 1 ? _layers[_layers.Count - 1].Weight : 1f;

        public bool IsEmpty => _layers.Count == 0;

        // ---------------- 运行时状态 ----------------

        private readonly List<Layer> _layers = new List<Layer>();
        private readonly CameraPose[] _poses = new CameraPose[MaxLayers];

        // ---------------- 对外的方法 ----------------

        /// <summary>
        /// 切换到 rig：在最上面压一层。blendTime ≤ 0 或者栈是空的时候直接到位（清空栈，只剩这一层）。
        /// 已经在栈里的 Rig 一直在算、状态是连续的，不清；新进来的清掉平滑状态，从头算，过渡会把它和下面的结果接上
        /// </summary>
        public void Push(CameraRig rig, float blendTime)
        {
            if (rig == null)
                return;
            bool inStack = false;
            foreach (Layer layer in _layers)
                inStack |= layer.Rig == rig;
            if (!inStack)
                rig.ResetState();

            if (blendTime <= 0f || _layers.Count == 0)
                _layers.Clear();
            if (_layers.Count >= MaxLayers)
            {
                _layers.RemoveAt(0);
                Debug.LogWarning($"镜头过渡栈超过 {MaxLayers} 层，丢掉了最底下一层，画面会跳一下（切换比过渡还快）。", rig);
            }
            _layers.Add(new Layer { Rig = rig, Duration = Mathf.Max(0f, blendTime) });
        }

        /// <summary>
        /// 丢掉 Rig 已经被删掉的层（运行中删了一个还在过渡里的 Rig）。下面的层被丢掉时画面会跳一下；
        /// 最上面一层被丢掉时，下面那层变成当前 Rig，调用的人下一次判断会再切走。全丢光了栈就是空的
        /// </summary>
        public void RemoveMissing()
        {
            for (int i = _layers.Count - 1; i >= 0; i--)
                if (_layers[i].Rig == null)
                    _layers.RemoveAt(i);
        }

        /// <summary>取消过渡：只留最上面一层（比如传送以后镜头直接到位）</summary>
        public void Cut()
        {
            if (_layers.Count > 1)
                _layers.RemoveRange(0, _layers.Count - 1);
        }

        /// <summary>
        /// 推进每层的进度，弹掉被完全盖住的层，再从下往上混合。yaw / pitch 是上一帧的朝向，最上面一层从它开始算。
        /// 返回混合后的姿态：Blend 取的是上面一层的 yaw / pitch，所以就是最上面一层算出来的朝向。栈不能是空的
        /// </summary>
        public CameraPose Evaluate(float dt, float yaw, float pitch, RigEvaluator evaluate)
        {
            for (int i = 0; i < _layers.Count; i++)
            {
                Layer layer = _layers[i];
                layer.Elapsed += dt;
                _layers[i] = layer;
            }

            // 从上往下找第一层过渡走完的：它下面的层权重都是 0，不用再算
            for (int i = _layers.Count - 1; i > 0; i--)
            {
                if (_layers[i].Done)
                {
                    _layers.RemoveRange(0, i);
                    break;
                }
            }

            // 先算最上面一层（当前 Rig），只有它跑 Orbit（读输入、自动回正），得到这一帧的 yaw / pitch；
            // 下面的层跳过 Orbit，直接用这个朝向，只算自己的跟随点、距离、偏移
            int top = _layers.Count - 1;
            _poses[top] = evaluate(_layers[top].Rig, true, yaw, pitch);
            float yawNow = _poses[top].Yaw, pitchNow = _poses[top].Pitch;

            // 同一个 Rig 可能在栈里出现两次（A → B 中途又切回 A）：只算一次，不然它的平滑状态一帧会走两步
            for (int i = 0; i < top; i++)
            {
                int same = top;
                if (_layers[i].Rig != _layers[top].Rig)
                {
                    same = -1;
                    for (int j = 0; j < i && same < 0; j++)
                        if (_layers[j].Rig == _layers[i].Rig)
                            same = j;
                }
                _poses[i] = same >= 0 ? _poses[same] : evaluate(_layers[i].Rig, false, yawNow, pitchNow);
            }

            CameraPose pose = _poses[0];   // 最底下一层是起点，权重当成 1
            for (int i = 1; i < _layers.Count; i++)
                pose = CameraPose.Blend(pose, _poses[i], _layers[i].Weight);
            return pose;
        }
    }
}
