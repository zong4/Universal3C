using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace Universal3C.Cameras
{
    /// <summary>
    /// 一个物体上的镜头模块，按执行顺序排好。Rig（Rig 阶段的模块）和调度者（全局模块）各持有一个。
    /// - 每次用之前调 Refresh：取一次组件，和上次的逐个比较，变了（加了、删了模块，或者改了修饰模块的 Order）才重新排序，马上生效
    /// - 挂错地方的模块（Rig 上挂了全局模块，或者反过来）不收进来，打警告
    /// - 执行顺序：先按阶段，同一阶段里先基础、后修饰，再按 Order；都一样的保持组件顺序
    /// 遍历用 Count 和下标（不暴露 IReadOnlyList：foreach 它会装箱分配内存，每帧都在调）
    /// </summary>
    internal sealed class CameraModuleList
    {
        // ---------------- 对外（属性、事件） ----------------

        public int Count => _modules.Count;

        public CameraModule this[int index] => _modules[index];

        // ---------------- 运行时状态 ----------------

        private readonly bool _global;   // true：收集全局模块；false：收集 Rig 阶段的模块
        private readonly List<CameraModule> _modules = new List<CameraModule>();    // 排好序、要执行的
        private readonly List<CameraModule> _previous = new List<CameraModule>();   // 上一次取到的组件（按组件顺序），用来比较有没有变
        private readonly List<CameraModule> _current = new List<CameraModule>();    // 这一次取到的组件。复用同一个列表，不用每次新建、分配内存
        private readonly List<int> _orders = new List<int>();                        // 上一次排序时每个组件的 Order（和 _previous 一一对应）

        // ---------------- 对外的方法 ----------------

        /// <param name="global">true：给调度者用，收集 Collision 和之后的全局模块；false：给 Rig 用，收集 Pivot / Orbit / Framing 的模块</param>
        public CameraModuleList(bool global)
        {
            _global = global;
        }

        /// <summary>
        /// 取 owner 物体上现在的模块组件，和上次的逐个比较引用，不一样才重新排序。
        /// 不靠 OnValidate 标脏：往物体上加、删别的组件时，物体自己的 OnValidate 不会被调用；
        /// 删组件时模块自己的 OnDestroy 在编辑器里也不会被调用。删掉的组件在 Unity 里等于 null，比较时会认成不一样
        /// </summary>
        public void Refresh(Component owner)
        {
            owner.GetComponents(_current);   // 这个重载复用列表，不分配内存
            bool changed = _current.Count != _previous.Count;
            for (int i = 0; !changed && i < _current.Count; i++)
                changed = _current[i] != _previous[i] || (_current[i] != null && _current[i].Order != _orders[i]);
            if (!changed)
                return;

            _previous.Clear();
            _previous.AddRange(_current);
            _orders.Clear();
            foreach (CameraModule m in _current)
                _orders.Add(m != null ? m.Order : 0);
            _modules.Clear();
            foreach (CameraModule m in _current
                         .OrderBy(m => m.Stage).ThenBy(m => m.IsRequired ? 0 : 1).ThenBy(m => m.Order))   // OrderBy 是稳定排序
            {
                if (m.IsGlobal == _global)
                    _modules.Add(m);
                else if (_global)
                    Debug.LogWarning($"{m.GetType().Name} 是 {m.Stage} 阶段的模块，要挂在 Rig 上，挂在 Director 上不会执行", owner);
                else
                    Debug.LogWarning($"{m.GetType().Name} 是 {m.Stage} 阶段的模块，要挂在 CameraDirector 上，挂在 Rig 上不会执行", owner);
            }
        }

        /// <summary>
        /// 按顺序（已经按阶段排好）执行所有开着的模块；skip 指定的阶段不执行。
        /// 调度者先跳过 Effects（要留一份没加效果的姿态）；Rig 在过渡中被压在下面时跳过 Orbit（朝向只由栈顶的 Rig 算）
        /// </summary>
        public void RunAll(CameraDirector director, ref CameraPose pose, CameraStage? skip = null)
        {
            for (int i = 0; i < _modules.Count; i++)
            {
                CameraModule m = _modules[i];
                if (m.Active && m.Stage != skip)
                    m.Process(director, ref pose);
            }
        }

        /// <summary>只执行 stage 这一个阶段里开着的模块</summary>
        public void RunStage(CameraDirector director, ref CameraPose pose, CameraStage stage)
        {
            for (int i = 0; i < _modules.Count; i++)
            {
                CameraModule m = _modules[i];
                if (m.Active && m.Stage == stage)
                    m.Process(director, ref pose);
            }
        }

        /// <summary>清掉所有模块的平滑状态</summary>
        public void ResetAll()
        {
            for (int i = 0; i < _modules.Count; i++)
                _modules[i].ResetState();
        }
    }
}
