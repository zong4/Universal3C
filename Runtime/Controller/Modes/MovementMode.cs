using Universal3C.Algorithms;
using UnityEngine;

namespace Universal3C.Controller
{
    /// <summary>镜头绑定用的稳定标识。重命名或移动类型时保持此值不变。不会继承到派生类。</summary>
    [System.AttributeUsage(System.AttributeTargets.Class, Inherited = false)]
    public sealed class ModeIdAttribute : System.Attribute
    {
        public string Id { get; }
        public ModeIdAttribute(string id) => Id = id;
    }

    /// <summary>
    /// 移动模式的基类（参考 UE Mover 的 Movement Mode），也是状态机里的一个状态。
    /// 一种移动方式就是一个模式：走路、下落、滑索……
    ///
    /// - 挂在角色上（和驱动者同一个物体），参数在 Inspector / 面板里随时改
    /// - 只管"怎么动"：拿到上下文（输入 + 状态 + 碰撞工具），在状态上计算，不知道驱动者、Transition 和别的模式
    /// - 组件上只存参数，不存运行时状态（轨迹预测时会拷贝状态往后模拟）：共用的量在上下文的状态里，
    ///   自己用的量定义成一个 ModeData 子类，用 ctx.GetData 拿，切进来时自动是新的，不用自己清
    /// - 什么时候切走，由从它出发的 Transition 决定
    /// </summary>
    // 同一种模式只能挂一个（面板按类型区分节点）：每个具体的模式自己标 [DisallowMultipleComponent]。
    // 不标在这个基类上：Unity 会把所有子类当成同一种，一个物体上只能挂一个模式
    [RequireComponent(typeof(Mover))]
    public abstract class MovementMode : MonoBehaviour
    {
        // 节点在面板里的位置（只给编辑器用）
        [SerializeField, HideInInspector] private Vector2 graphPosition;

        /// <summary>
        /// 这个模式里的位移不自动算成速度（把角色摆到某个位置的过场，不是走出来的）：模式不写的话，速度一直是切进来之前的，
        /// 下一个模式、朝向、镜头接着用
        /// </summary>
        public virtual bool KeepsVelocity => false;

        /// <summary>切换到这个模式时调用</summary>
        public virtual void Enter(MoverContext ctx) { }

        /// <summary>切换走时调用</summary>
        public virtual void Exit(MoverContext ctx) { }

        /// <summary>当前是这个模式时被传送了（位置已经改好、速度已经清零）。默认换一份新的状态、重新 Enter 一次，把地面状态按新位置算</summary>
        public virtual void OnTeleport(MoverContext ctx)
        {
            ctx.ResetData(this);
            Enter(ctx);
        }

        /// <summary>走一步：执行一帧，再按实际走的位移算速度。真实的角色、轨迹预测都用它</summary>
        public void Step(MoverContext ctx, float dt)
        {
            ctx.Internal.ReattachDelay = Mathf.Max(0f, ctx.Internal.ReattachDelay - dt);
            Vector3 start = ctx.Internal.Position;
            Tick(ctx, dt);
            if (dt > 0f && !KeepsVelocity)
                ctx.State.Velocity = (ctx.Internal.Position - start) / dt;
        }

        /// <summary>执行一帧：读 ctx.Input，读写 ctx.State，用 ctx 上的碰撞工具移动</summary>
        public abstract void Tick(MoverContext ctx, float dt);

        /// <summary>
        /// 要惯性的模式接着算的水平速度：上一帧实际的水平速度，大小不超过上一帧想走的速度（MoveSpeed）。
        /// 撞墙、被挡住时实际速度变小，就从那个速度接着算；迈台阶那一帧多走的、推出重叠推的不算，
        /// 不然楼梯上一级一级越走越快
        /// </summary>
        protected static Vector3 CarriedHorizontalVelocity(MoverContext ctx) =>
            Vector3.ClampMagnitude(VectorMath.Horizontal(ctx.State.Velocity), ctx.Internal.MoveSpeed);
    }
}
