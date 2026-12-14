using Universal3C.Core;
using UnityEngine;

namespace Universal3C.Cameras
{
    /// <summary>
    /// 镜头模块的基类（参考 UE Gameplay Cameras 的 Camera Node）：一个模块只做一件事。
    /// 模块不自己 Update，由 Rig / 调度者按顺序调用 Process；模块之间只通过姿态传数据。
    ///
    /// 挂在哪：
    /// - Pivot / Orbit / Framing 阶段的模块挂在 Rig 上（每个 Rig 一套，参数可以不同）
    /// - Collision / Effects 阶段的模块挂在调度者上，所有 Rig 共用，混合之后执行
    /// 挂错了地方不会执行，会打警告。加、删模块马上生效（每次计算前检查组件有没有变）。
    ///
    /// 两种模块：
    /// - 基础模块（直接继承这个类）：决定跟随点、朝向、距离，缺了镜头就不能用。
    ///   Rig 用 RequireComponent 声明需要它们（删不掉）；没有开关，永远执行；在自己的阶段里排在最前面。
    ///   注意：这个类和基础模块里不能写 OnEnable / Start / Update 这类函数，写了 Inspector 上就会出现开关的勾。
    /// - 修饰模块（继承下面的可选基类）：在基础结果上加工（平滑、乘系数、加偏移……），组件的勾就是开关。
    ///
    /// 执行顺序在代码里定死，和组件在 Inspector 里的上下位置无关：先按阶段（Stage），同一阶段里先基础、后修饰，
    /// 修饰模块之间按 Order（小的先，在 Inspector 里改），一样的再按组件顺序。修饰模块之间大多是乘 / 加，顺序无所谓；有依赖的用 Order 排。
    /// Inspector 最上面灰着显示 Stage（改不了）
    /// </summary>
    public abstract class CameraModule : MonoBehaviour
    {
        // 只是给 Inspector 显示用的副本：阶段由代码定（下面的 Stage），这里在 Reset / OnValidate 时抄一份过来，灰色不能改。
        // 执行时不读它。OnValidate 不会让 Inspector 出现开关的勾，基础模块也能用
        [Tooltip("在哪个阶段执行（代码里定的）")]
        [SerializeField, ReadOnly] private CameraStage stage;

        protected virtual void Reset() => stage = Stage;

        protected virtual void OnValidate() => stage = Stage;

        /// <summary>在哪个阶段执行</summary>
        public abstract CameraStage Stage { get; }

        /// <summary>挂在调度者上、所有 Rig 共用的阶段（Collision 和之后）</summary>
        public bool IsGlobal => Stage >= CameraStage.Collision;

        /// <summary>基础模块：永远执行，阶段里排在最前面</summary>
        public virtual bool IsRequired => true;

        /// <summary>同一阶段里的先后（小的先）。基础模块固定是 0（反正排在修饰模块前面），修饰模块在 Inspector 里改</summary>
        public virtual int Order => 0;

        /// <summary>这一帧要不要执行：基础模块永远执行，修饰模块看开关</summary>
        public bool Active => IsRequired || isActiveAndEnabled;

        /// <summary>处理一帧：读写 pose。director 上有目标、移动组件、dt、输入等</summary>
        public abstract void Process(CameraDirector director, ref CameraPose pose);

        /// <summary>清掉跨帧的平滑状态，下一帧直接到位。Rig 被切换进来、镜头被直接挪走（传送）时调用</summary>
        public virtual void ResetState() { }
    }

    /// <summary>修饰模块：可以开关（组件的勾），在同一阶段的基础模块之后执行</summary>
    public abstract class OptionalCameraModule : CameraModule
    {
        public override bool IsRequired => false;

        [Tooltip("同一阶段的修饰模块之间的先后，小的先；一样的按组件顺序。最小是 1（0 留给基础模块），基础模块永远在修饰模块前面")]
        [SerializeField, Min(1)] private int order = 100;

        public override int Order => order;

        // 有 OnEnable，Inspector 里才会显示组件的勾（开关）
        protected virtual void OnEnable() { }
    }
}
