using Universal3C.Algorithms;
using UnityEngine;

namespace Universal3C.Controller
{
    /// <summary>
    /// 在地面上移动的模式的基类：贴着斜面走、滑墙、贴地都在这里，子类决定水平位移，也可以定制贴地。
    /// - 惯性的起点也在这里算好传给子类：上一帧实际的水平速度，不超过上一帧想走的速度（见 CarriedHorizontalVelocity）
    /// - 位移沿着地面的斜面：水平位移不变，补上让它贴着斜面的竖直分量（上坡往上、下坡往下）
    /// - 碰到站不上去的面（比 slopeLimit 陡）：不高于 stepHeight 的先试着迈上去；迈不上去当成垂直于地面的墙
    /// - 移动完以后往下找支撑，最多 groundSnapDistance 深（一帧走得远时放大到 水平位移 × tan(slopeLimit)）：
    ///   碰到能站的支撑就贴上去（下坡、走下台阶时不会离地）；找不到就设成不在地面上，由离地的 Transition 切到下落
    /// - 支撑可以是一个能站的面，也可以是被两个面夹住（V 形沟、陡坡靠墙），这时地面法线是交线算的
    ///   （交线水平时朝上，倾斜时往后倒，沿倾斜的沟走时按它补竖直分量）。落地判断用的是同一套
    /// - Enter 时也找一次支撑（开场、落地、地面模式之间切换都靠它把地面状态设对）
    /// - slopeLimit 也是"能不能落地"的标准
    ///
    /// 不标 [DisallowMultipleComponent]：Unity 会把所有子类当成同一种，一个物体上就只能挂一个地面模式
    /// （要同时挂两种操控、运行时切换就不行了）。具体的子类各自标
    /// </summary>
    public abstract class GroundedMode : MovementMode
    {
        // ---------------- 参数 ----------------

        [Tooltip("能站上去的最大坡度（度）。比它陡的面被当成墙（垂直于地面）")]
        [Range(0f, 45f)]   // 90° 时地面法线可能是水平的，Tick 里沿斜面补竖直分量会除以 0
        [SerializeField] private float slopeLimit = 45f;

        [Tooltip("能迈上去的台阶高度（米，从胶囊底部算）。碰到站不上去的面、不比这高的，先试着迈上去。0 是不迈")]
        [SerializeField, Min(0f)] private float stepHeight = 0.35f;

        [Tooltip("往下找支撑的距离（米，不算 skinWidth）。下坡、走下小坎时贴住地面，超过这个高度就是掉下去。" +
                 "一帧走得远（卡顿）时会自动放大到 水平位移 × tan(slopeLimit)")]
        [SerializeField, Min(0f)] private float groundSnapDistance = 0.2f;

        // ---------------- 对外（属性、事件） ----------------

        public float SlopeLimit => slopeLimit;

        // ---------------- 对外的方法 ----------------

        public override void Enter(MoverContext ctx)
        {
            ctx.Internal.VerticalSpeed = 0f;
            // 进来时先看一眼脚下。开场直接从地面模式开始时，地面状态还是默认的"不在地面上"，
            // 不检查的话第一帧会被当成离开地面，多下落一帧再落地。落地进来时也靠这里贴到地面上
            FindSupport(ctx, groundSnapDistance);
        }

        public override void Tick(MoverContext ctx, float dt)
        {
            // 沿着地面走：水平位移不变，补上让它贴着斜面的竖直分量
            Vector3 horizontal = HorizontalMove(ctx, CarriedHorizontalVelocity(ctx), dt);
            Vector3 delta = VectorMath.AlongSurface(horizontal, ctx.State.GroundNormal);
            ctx.MoveAndSlideGrounded(delta, slopeLimit, ctx.State.GroundNormal, stepHeight);

            // 贴地距离跟着这一帧的位移放大：从平地走上下坡时，越过坡顶的水平距离 × tan(坡度) 就是要往下贴的高度，
            // 坡度最大是 slopeLimit。帧长大（卡顿）时一帧走得远，固定的 groundSnapDistance 会不够、蹦一下。
            // 60 fps 时这一项很小，还是 groundSnapDistance 说了算；代价是卡顿那一帧走出小坎时也可能贴下去
            float snap = Mathf.Max(groundSnapDistance, horizontal.magnitude * Mathf.Tan(slopeLimit * Mathf.Deg2Rad));
            FindSupport(ctx, snap);
        }

        /// <summary>离开地面时带到空中的竖直速度（米/秒），往上是正。默认 0：贴着坡走的高度变化不算惯性，走出边缘直接往下落</summary>
        public virtual float TakeoffVerticalSpeed(MoverContext ctx) => 0f;

        /// <summary>
        /// 这一帧想走的水平位移（米）。carried 是惯性的起点（上一帧实际的水平速度，不超过上一帧想走的速度）。
        /// 要写回 ctx.Internal.MoveSpeed（这一帧想走的水平速度）；可以顺便更新状态里自己用的量（比如朝向）。
        /// 贴着斜面走、滑墙、贴地由 Tick 接着做
        /// </summary>
        protected abstract Vector3 HorizontalMove(MoverContext ctx, Vector3 carried, float dt);

        /// <summary>进入模式和移动后往下找支撑，找到就贴过去。写地面状态</summary>
        protected virtual void FindSupport(MoverContext ctx, float distance)
        {
            ctx.State.IsGrounded = ctx.FindSupport(distance, slopeLimit, out Vector3 supportNormal);
            ctx.State.GroundNormal = supportNormal;
        }
    }
}
