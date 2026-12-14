using System;
using System.Collections.Generic;
using Universal3C.Controller;

[assembly: System.Runtime.CompilerServices.InternalsVisibleTo("Universal3C.Editor")]

namespace Universal3C.Cameras
{
    // 编辑器和运行时共用。旧场景只存短类名，只有当前角色上能唯一解析的旧名才参与匹配。
    internal sealed class ModeBindings
    {
        private readonly Dictionary<string, Type> _types = new();
        private readonly Dictionary<Type, string> _ids = new();
        internal IEnumerable<Type> Types => _ids.Keys;

        internal ModeBindings(IEnumerable<MovementMode> modes)
        {
            foreach (var mode in modes)
            {
                Type type = mode.GetType();
                if (_ids.ContainsKey(type))
                    continue;
                var attr = (ModeIdAttribute)Attribute.GetCustomAttribute(type, typeof(ModeIdAttribute), false);
                string id = string.IsNullOrWhiteSpace(attr?.Id)
                    ? $"{type.Assembly.GetName().Name}:{type.FullName}"
                    : attr.Id;
                _ids.Add(type, id);
                Register(id, type);
                Register(type.Name, type);
            }
        }

        private void Register(string key, Type type)
        {
            if (_types.TryGetValue(key, out Type existing) && existing != type)
                _types[key] = null;
            else
                _types[key] = type;
        }

        internal string Id(Type type) => _ids[type];
        internal bool Ambiguous(string key) => key != null && _types.TryGetValue(key, out Type type) && type == null;
        internal Type Resolve(string key) => key != null && _types.TryGetValue(key, out Type type) ? type : null;

        internal string Binding(CameraRig rig, Type type)
        {
            var keys = rig.Modes;
            for (int i = 0; i < keys.Count; i++)
                if (Resolve(keys[i]) == type)
                    return keys[i];
            return null;
        }
    }

    /// <summary>
    /// 镜头的状态机（和移动的状态机对应）：Rig 是状态，过渡规则是 Rig 之间的线。
    /// 只负责"移动在某个模式时，镜头该切到哪个 Rig、用哪条过渡"：
    /// - 用哪个 Rig：每个 Rig 写着自己用于哪些移动模式（稳定 ID），按模式找；找不到用默认 Rig（为空用第一个 Rig）
    /// - 用哪条过渡：一对 from → to 只有一条，不分先后；对上好几条时越具体越优先：A → B ＞ 任何 → B ＞ A → 任何 ＞ 任何 → 任何；
    ///   都对不上就用默认过渡时长、不触发效果
    ///
    /// 不存"当前在哪个 Rig"：当前 Rig 是过渡栈最上面一层，由调用的人管，判断时传进来。
    /// 也不做过渡和效果：调用的人拿结果去压过渡栈、触发震动。不知道 GameObject：Rig 和线从外面传进来。
    /// 数据存在调用的人那里，变了就重建状态机
    /// </summary>
    internal sealed class CameraStateMachine
    {
        // ---------------- 对外（属性、事件） ----------------

        /// <summary>默认 Rig：指定的那个，为空时用第一个 Rig；一个 Rig 都没有时是 null。编辑器预览、模式没有对应的 Rig 时用它</summary>
        public CameraRig DefaultRig { get; }

        // ---------------- 运行时状态 ----------------

        private readonly ModeBindings _bindings;
        private readonly IReadOnlyList<CameraRig> _rigs;
        // 调用的人那份列表（引用，不拷贝：面板改了马上生效）
        private readonly IReadOnlyList<RigTransition> _transitions;
        private readonly float _defaultBlendTime;

        // ---------------- 对外的方法 ----------------

        /// <param name="bindings">目标角色上可用的模式标识</param>
        /// <param name="rigs">所有 Rig（状态）</param>
        /// <param name="defaultRig">默认 Rig，为空时用 rigs 里第一个</param>
        /// <param name="transitions">所有线（过渡规则）</param>
        /// <param name="defaultBlendTime">没有对得上的线时，过渡多久（秒）</param>
        public CameraStateMachine(ModeBindings bindings, IReadOnlyList<CameraRig> rigs, CameraRig defaultRig,
                                  IReadOnlyList<RigTransition> transitions, float defaultBlendTime)
        {
            _bindings = bindings;
            _rigs = rigs;
            foreach (var rig in rigs)
                if (rig != null)
                    foreach (string key in rig.Modes)
                        if (bindings.Ambiguous(key))
                            UnityEngine.Debug.LogWarning($"移动模式 {key} 对应多个类型，请在镜头图中重新绑定。", rig);
            _transitions = transitions;
            _defaultBlendTime = defaultBlendTime;
            DefaultRig = defaultRig != null ? defaultRig : FirstRig();
        }

        /// <summary>移动模式 mode 对应哪个 Rig：Rig 的模式列表里有它的标识就是它；没有（或者 mode 为空）用默认 Rig</summary>
        public CameraRig RigFor(MovementMode mode)
        {
            if (mode != null)
            {
                Type type = mode.GetType();
                foreach (CameraRig rig in _rigs)
                    if (rig != null && _bindings.Binding(rig, type) != null)
                        return rig;
            }
            return DefaultRig;
        }

        /// <summary>
        /// 移动在 mode 时，镜头要不要切、怎么切。对应的 Rig 就是 current（或者一个 Rig 都没有）时不切，返回 false。
        /// 要切时返回 true，transition 是这次用的过渡：from = current、to = 要切过去的 Rig，
        /// 时长和效果来自对得上的线里最具体的那条；都对不上时是默认时长、不震
        /// </summary>
        public bool Evaluate(CameraRig current, MovementMode mode, out RigTransition transition)
        {
            transition = default;
            CameraRig next = RigFor(mode);
            if (next == null || next == current)
                return false;
            transition = FindTransition(current, next) ?? new RigTransition { blendTime = _defaultBlendTime };
            transition.from = current;   // 对上的可能是「任何 Rig」（空），换成实际的两端
            transition.to = next;
            return true;
        }

        // ---------------- 内部 ----------------

        private CameraRig FirstRig()
        {
            foreach (CameraRig rig in _rigs)
                if (rig != null)
                    return rig;
            return null;
        }

        // 对得上的里面取最具体的：两头都指定（3）＞ 只指定终点（2）＞ 只指定起点（1）＞ 两头都是任何（0）。
        // 终点比起点优先：过渡的感觉多半由切到哪个 Rig 决定（比如落地切到地面 Rig 时震一下）。
        // 一对 from → to 只该有一条（面板保证）；万一重复了，取前面那条
        private RigTransition? FindTransition(CameraRig from, CameraRig to)
        {
            RigTransition? best = null;
            int bestScore = -1;
            foreach (RigTransition r in _transitions)
            {
                if ((r.from != null && r.from != from) || (r.to != null && r.to != to))
                    continue;
                int score = (r.to != null ? 2 : 0) + (r.from != null ? 1 : 0);
                if (score > bestScore)
                {
                    best = r;
                    bestScore = score;
                }
            }
            return best;
        }
    }
}
