using Universal3C.Algorithms;
using UnityEngine;

namespace Universal3C.Controller
{
    /// <summary>
    /// 下落（也包括起跳后的上升）：重力、起跳、空中控制。
    /// - 竖直方向用精确积分（位移 = v·dt − ½·g·dt²），跳跃轨迹不受帧率影响，和抛物线公式一致
    /// - 起跳：起跳的 Transition 触发时调用 Jump()，按这里的 gravity 和 jumpHeight 算起跳速度 √(2gh)；
    ///   从哪个模式起跳都一样
    /// - 空中碰到东西：沿着滑，但不能被推高；再用这一帧实际走的竖直位移反推速度（参考 UE 的 PhysFalling），
    ///   往上、往下被挡都按实际的：撞到天花板 → 往上的速度没了；贴着前倾的墙 → 跳跃基本不受影响；
    ///   下落时被挡住（卡在站不住的面上、沿陡坡滑）→ 速度不再白白累计。碰撞不会让速度比积分的更往上
    /// - 水平速度接着离地前的（照 UE CMC 的 Falling）：起点是上一帧实际的水平速度，但不超过上一帧想走的速度
    ///   （撞墙、被挡住会变慢；迈台阶多走的、推出重叠推的不算）。空中控制有限：有输入时按 airAcceleration 往输入方向加速，
    ///   靠输入最多加到 airSpeed，本来就比它快的（冲刺起跳）不会被拉慢，往侧面推转向、往后推减速；没有输入时保持原来的速度。
    ///   每帧把水平速度的大小写回"上一帧想走的速度"，落地以后地面模式从它接着走
    /// - 不判断落地：落地是 Transition 的事（用它指向的地面模式的 slopeLimit）。
    ///   滑动时被什么托住（支撑：能站的面，或者被两个面夹住）写进自己的状态交给它
    /// </summary>
    [ModeId("u3c:FallingMode")]
    [DisallowMultipleComponent]
    [AddComponentMenu("Universal3C/Controller/FallingMode")]
    public class FallingMode : MovementMode
    {
        // ---------------- 类型和常量 ----------------

        /// <summary>下落模式自己的状态</summary>
        public class Data : ModeData
        {
            /// <summary>这一帧被什么托住：下落时滑动碰到的支撑法线，没碰到东西是 0。落地判断读它（能站就落地），所以要跨帧传</summary>
            public Vector3 AirSupport;
        }

        // ---------------- 参数 ----------------

        [Tooltip("跳跃高度（米）。起跳速度 v = √(2gh)")]
        [SerializeField, Min(0f)] private float jumpHeight = 1.2f;

        [Tooltip("重力加速度（米/秒²）")]
        [SerializeField, Min(0f)] private float gravity = 20f;

        [Tooltip("空中靠输入最多加到多快（米/秒）。离地时已经比它快的（比如冲刺起跳）不会被拉慢")]
        [SerializeField, Min(0f)] private float airSpeed = 4f;

        [Tooltip("空中控制的加速度（米/秒²）：往输入方向加速、转向、减速都按它。没有输入时保持原来的水平速度")]
        [SerializeField, Min(0f)] private float airAcceleration = 8f;

        // ---------------- 对外（属性、事件） ----------------

        /// <summary>重力加速度（米/秒²）</summary>
        public float Gravity => gravity;

        /// <summary>空中靠输入最多加到多快（米/秒）</summary>
        public float AirSpeed => airSpeed;

        // ---------------- 对外的方法 ----------------

        /// <summary>这个模式自己的状态</summary>
        public Data GetData(MoverContext ctx) => ctx.GetData<Data>(this);

        /// <summary>起跳：给起跳速度。由起跳的 Transition 在切到这个模式之前调用</summary>
        public void Jump(MoverContext ctx)
        {
            ctx.Internal.VerticalSpeed = Mathf.Sqrt(2f * gravity * jumpHeight);
        }

        public override void Enter(MoverContext ctx)
        {
            ctx.State.ClearGround();
        }

        public override void Tick(MoverContext ctx, float dt)
        {
            MoverInternalState inner = ctx.Internal;
            float v = inner.VerticalSpeed;
            float dy = v * dt - 0.5f * gravity * dt * dt;
            inner.VerticalSpeed = v - gravity * dt;

            Vector3 delta = AirHorizontalVelocity(ctx, dt) * dt + Vector3.up * dy;
            float startY = inner.Position.y;
            bool hit = ctx.MoveAndSlideAirborne(delta, out Vector3 support);
            GetData(ctx).AirSupport = support;   // 被什么托住，落地判断用
            if (hit)
            {
                // 按实际走的路反推帧末速度：实际位移 / dt 是这一帧的平均速度，减去 ½·g·dt 换算成帧末速度。
                // 没被挡住时，算出来正好等于上面精确积分的 v − g·dt
                float actualDy = inner.Position.y - startY;
                float derived = actualDy / dt - 0.5f * gravity * dt;
                float integrated = inner.VerticalSpeed;

                // 一般就用反推的（撞天花板：上升速度没了；落在陡坡上：不会每帧白白累加 g·dt），
                // 只是碰撞不能让角色比没碰撞时更往上（防推高允许交线有 0.1 毫米的容差，加上浮点误差，实际可能多升一点点）：
                if (integrated > 0f)
                    inner.VerticalSpeed = Mathf.Min(derived, integrated);   // 还在上升：不超过积分的
                else
                    inner.VerticalSpeed = Mathf.Min(derived, 0f);           // 已经在下落：不会变成往上
            }
        }

        // ---------------- 内部 ----------------

        // 这一帧的水平速度：接着离地前的速度，再按输入有限地修正（见类的说明）。顺便写回"上一帧想走的速度"
        private Vector3 AirHorizontalVelocity(MoverContext ctx, float dt)
        {
            Vector3 velocity = CarriedHorizontalVelocity(ctx);
            float speed = velocity.magnitude;

            Vector3 input = ctx.Input.Move;   // 水平，长度 0～1
            if (!VectorMath.IsNearlyZero(input))
            {
                velocity += input * (airAcceleration * dt);
                // 靠输入最多加到 airSpeed；本来就更快的不拉慢（只能转向、往后减速）
                velocity = Vector3.ClampMagnitude(velocity, Mathf.Max(airSpeed, speed));
            }

            ctx.Internal.MoveSpeed = velocity.magnitude;
            return velocity;
        }
    }
}
