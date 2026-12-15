using System.Collections.Generic;
using UnityEngine;

namespace Universal3C.Controller
{
    /// <summary>
    /// 移动的状态机（参考 UE Mover 的 UMovementModeStateMachine）：模式是状态，Transition 是模式之间的单向箭头。
    /// 构造时按起点把 Transition 分给各个模式（顺带校验两端），之后只负责"从这个模式出发，这一步该切到哪"。
    ///
    /// 不存"当前在哪个模式"：当前模式由调用的人传进来、拿回去，
    /// 和"模式只存参数、不存运行时状态"是同一个思路。也不知道 GameObject：模式和 Transition 从外面传进来，
    /// 以后图存成资源也不用改这里
    /// </summary>
    internal sealed class MovementStateMachine
    {
        // ---------------- 类型和常量 ----------------

        // 一帧里最多连续切换几次（防止两个 Transition 写错了来回切）
        private const int MaxChainedSwitches = 4;

        // ---------------- 对外（属性、事件） ----------------

        /// <summary>一开始的模式：指定的那个，为空时用第一个模式；一个模式都没有时是 null（错误已经打印过了）</summary>
        public MovementMode StartMode { get; }

        // ---------------- 运行时状态 ----------------

        // 每个模式出发的 Transition（按列表顺序）。模式自己不知道 Transition，由状态机管
        private readonly Dictionary<MovementMode, List<MovementTransition>> _outgoing = new Dictionary<MovementMode, List<MovementTransition>>();
        // 打日志时指向的物体（点日志能选中它）
        private readonly Object _logContext;

        // ---------------- 对外的方法 ----------------

        /// <param name="modes">所有模式（状态）</param>
        /// <param name="startMode">一开始的模式，为空时用 modes 里第一个</param>
        /// <param name="transitions">所有 Transition（箭头）。两端不全、不在 modes 里、类型对不上的，报错并跳过</param>
        /// <param name="logContext">打日志时指向的物体</param>
        public MovementStateMachine(IReadOnlyList<MovementMode> modes, MovementMode startMode,
                                    IEnumerable<MovementTransition> transitions, Object logContext)
        {
            _logContext = logContext;

            foreach (MovementMode mode in modes)
                _outgoing[mode] = new List<MovementTransition>();

            foreach (MovementTransition t in transitions)
            {
                if (t == null)
                    continue;
                if (t.FromMode == null || t.ToMode == null || !_outgoing.ContainsKey(t.FromMode) || !_outgoing.ContainsKey(t.ToMode))
                {
                    Debug.LogError($"{t.GetType().Name} 的两端要是这个物体上的模式（From = {t.FromMode}, To = {t.ToMode}）", _logContext);
                    continue;
                }
                string error = t.Validate();
                if (error != null)
                {
                    Debug.LogError(error, _logContext);
                    continue;
                }
                _outgoing[t.FromMode].Add(t);
            }

            StartMode = startMode != null ? startMode : (modes.Count > 0 ? modes[0] : null);
            if (StartMode == null)
                Debug.LogError($"{(_logContext != null ? _logContext.name : "Mover")} 上没有移动模式（MovementMode 组件）", _logContext);
        }

        /// <summary>
        /// 按列表顺序检查 mode 出发的 Transition，第一个满足条件的触发：先给新模式换一份新的状态，再 OnTrigger（再通知 onTriggered），再 旧模式 Exit、新模式 Enter。
        /// 切换后接着检查新模式的，最多连续切换 MaxChainedSwitches 次（防止两个 Transition 写错了来回切），到了上限打警告。
        /// 返回切换完的模式（没切换就是 mode）。onTriggered 可以为空（不通知）
        /// </summary>
        public MovementMode Evaluate(MoverContext ctx, MovementMode mode, System.Action<MovementTransition> onTriggered)
        {
            for (int i = 0; i < MaxChainedSwitches; i++)
            {
                MovementTransition triggered = null;
                if (_outgoing.TryGetValue(mode, out List<MovementTransition> list))
                {
                    foreach (MovementTransition t in list)
                    {
                        if (t.Disabled || t.ToMode == mode)
                            continue;
                        if (t.Evaluate(ctx))
                        {
                            triggered = t;
                            break;
                        }
                    }
                }
                if (triggered == null)
                    break;
                ctx.ResetData(triggered.ToMode);   // 在 OnTrigger 之前：OnTrigger 可能往新模式的状态里写
                triggered.OnTrigger(ctx);
                onTriggered?.Invoke(triggered);
                mode.Exit(ctx);
                mode = triggered.ToMode;
                mode.Enter(ctx);
                if (i == MaxChainedSwitches - 1)
                    Debug.LogWarning($"一帧里连续切换了 {MaxChainedSwitches} 次（上限），停在 {mode.GetType().Name}。" +
                                     "多半是两个 Transition 的条件同时成立、在来回切，检查一下它们的条件", _logContext);
            }
            return mode;
        }
    }
}
