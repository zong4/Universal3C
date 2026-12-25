using Universal3C.Algorithms;
using UnityEngine;

namespace Universal3C.Controller
{
    /// <summary>
    /// 载具（坦克这类只能沿车头方向前进、后退的车）的基类：用角色的那套"扫描 + 滑动"开车（UE 用 CharacterMovementComponent 做载具的思路），不用物理车轮。
    /// 贴地时让横向胶囊随坡面俯仰，控制和惯性仍按水平车头计算：
    /// - 只能沿车身朝向前进、后退，不能横着走；车身按 turnSpeed 转
    /// - 有惯性：这一帧的速度从惯性起点（上一帧实际的水平速度，不超过上一帧想走的速度，见 GroundedMode）在车头方向上的分量开始，
    ///   按加速度 / 刹车减速度往目标速度变。撞墙停下以后速度自然没了，贴着墙滑时也自然变慢，迈台阶那一帧多走的不算；
    ///   不同操控之间切换时也不停车
    /// 子类只决定操控（Controls：油门、这一帧转多少度）。
    /// </summary>
    public abstract class VehicleModeBase : GroundedMode
    {
        // ---------------- 类型和常量 ----------------

        /// <summary>贴地方式</summary>
        public enum GroundFollow
        {
            FixedDistance,   // 固定距离：贴地距离内有地面就吸附过去，冲过坡沿、够不着地面了才离地
            Gravity,         // 按重力：地面往下弯得比自由落体还快就离地，速度够快能从坡顶飞出去
        }

        // 按重力贴地时，允许比自由落体多降这么多（米）：扫描的误差。一帧本来就只降零点几到几毫米，
        // 取大了帧率高时就飞不起来
        private const float DropMargin = 2e-4f;

        private sealed class Data : ModeData
        {
            // 这一帧贴地最多往下降多少、是不是在倒车。刚进这个模式时不限：落地一定要贴住
            public float MaxDrop = float.PositiveInfinity;
            public bool Reversing;
            public MoverCollision.SupportSweeps Sweeps;
            public Vector3 PlaneNormal, PlanePosition;
            public Vector3 TakeoffNormal = Vector3.up;
            // 贴着地面走时的竖直速度。地面只能往上托，所以每帧最多被重力减掉 g·dt，不会一下子跟着弯降下去
            public float VerticalSpeed;
        }

        // ---------------- 参数 ----------------

        [Tooltip("最高前进速度（米/秒）")]
        [SerializeField, Min(0f)] private float moveSpeed = 4f;

        [Tooltip("最高倒车速度（米/秒）")]
        [SerializeField, Min(0f)] private float reverseSpeed = 2.5f;

        [Tooltip("加速度（米/秒²）：往目标速度加速时用")]
        [SerializeField, Min(0f)] private float acceleration = 3f;

        [Tooltip("刹车减速度（米/秒²）：松开油门、反方向推、目标速度比现在小时用")]
        [SerializeField, Min(0f)] private float braking = 6f;

        [Tooltip("车身转向速度（度/秒）")]
        [SerializeField, Min(0f)] private float turnSpeed = 60f;

        [Tooltip("贴地方式。FixedDistance：贴地距离内有地面就吸附过去，冲过坡沿才离地。Gravity：地面往下弯得比自由落体还快就离地，能从坡顶飞出去。运行时可以随时改")]
        [SerializeField] private GroundFollow groundFollow = GroundFollow.FixedDistance;

        // ---------------- 对外（属性、事件） ----------------

        /// <summary>车身转向速度（度/秒），子类的操控按它算这一帧转多少度</summary>
        protected float TurnSpeed => turnSpeed;

        // ---------------- 对外的方法 ----------------

        public override void Enter(MoverContext ctx)
        {
            base.Enter(ctx);
            ctx.GetData<Data>(this).VerticalSpeed = SpeedAlong(CarriedHorizontalVelocity(ctx), ctx.State.GroundNormal);
        }

        protected sealed override Vector3 HorizontalMove(MoverContext ctx, Vector3 carried, float dt)
        {
            MoverState state = ctx.State;
            Data data = ctx.GetData<Data>(this);
            data.VerticalSpeed = Mathf.Max(SpeedAlong(carried, state.GroundNormal), data.VerticalSpeed - ctx.Gravity * dt);

            Vector3 facing = VectorMath.HorizontalDirection(state.Facing);
            if (VectorMath.IsNearlyZero(facing))
                facing = Vector3.forward;

            // 油门（-1～1）和这一帧转多少度
            Controls(ctx, facing, dt, out float throttle, out float turn);
            // 先试转向。被挡住只取消这次转向，油门和惯性仍沿实际车头方向计算
            if (turn != 0f)
            {
                Vector3 turned = Quaternion.AngleAxis(turn, Vector3.up) * facing;
                if (ctx.CanTurn(turned))
                    facing = turned;
            }
            state.Facing = facing;

            // 惯性：从惯性起点（车头方向上的分量）往目标速度变
            float current = Vector3.Dot(carried, facing);
            float target = throttle >= 0f ? throttle * moveSpeed : throttle * reverseSpeed;
            // 同方向、要更快：加速；其他（松油门、反方向推、要更慢）：刹车
            bool speedingUp = Mathf.Abs(target) > Mathf.Abs(current) && target * current >= 0f;
            float speed = Mathf.MoveTowards(current, target, (speedingUp ? acceleration : braking) * dt);
            ctx.Internal.MoveSpeed = Mathf.Abs(speed);   // 别的模式（下落）接着用

            // 停着时不限：原地转身时地面也可能变低，不该离地
            data.Reversing = speed < 0f;
            data.MaxDrop = groundFollow == GroundFollow.Gravity && speed != 0f
                ? 0.5f * ctx.Gravity * dt * dt + DropMargin
                : float.PositiveInfinity;

            return facing * (speed * dt);
        }

        protected sealed override void FindSupport(MoverContext ctx, float distance)
        {
            Data data = ctx.GetData<Data>(this);
            ctx.State.IsGrounded = ctx.Collision.FindVehicleSupport(ref ctx.Internal.Position, ctx.State.Facing,
                ref ctx.Internal.CapsuleSlope, distance, SlopeLimit, data.MaxDrop, data.Reversing, out ctx.State.GroundNormal, out data.Sweeps);
            if (!ctx.State.IsGrounded)
                return;

            // 球绕过坡沿时法线会逐渐转向下坡。只给离地速度保留最近一个车长内两端一致的坡面
            ref readonly var sweeps = ref data.Sweeps;
            if (sweeps.PitchApplied && (sweeps.FrontHit.normal - sweeps.RearHit.normal).sqrMagnitude <= Tolerance.ParallelSqr)
            {
                data.PlaneNormal = sweeps.FrontHit.normal;
                data.PlanePosition = ctx.Position;
            }
            else if (data.PlaneNormal != Vector3.zero)
            {
                float length = ctx.Collision.CapsuleHeight;
                if ((ctx.Position - data.PlanePosition).sqrMagnitude > length * length)
                    data.PlaneNormal = Vector3.zero;
            }

            data.TakeoffNormal = data.PlaneNormal != Vector3.zero ? data.PlaneNormal : ctx.State.GroundNormal;
        }

        // 切换时上一帧的实际位移已写回。水平速度与下落模式一致，不把贴地或俯仰修正算进竖直速度
        public sealed override float TakeoffVerticalSpeed(MoverContext ctx)
        {
            Data data = ctx.GetData<Data>(this);
            float speed = SpeedAlong(CarriedHorizontalVelocity(ctx), data.TakeoffNormal);
            // 按重力贴地时，离地前可能已经顺着弯走了一段，还按弯之前的坡面算会往上蹦。
            // 坡面的速度仍是上限：压过矮坎时会短暂沿很陡的方向往上走，不能照着弹起来
            return groundFollow == GroundFollow.Gravity ? Mathf.Min(speed, data.VerticalSpeed) : speed;
        }

        internal MoverCollision.SupportSweeps GetSupportSweeps(MoverContext ctx) => ctx.GetData<Data>(this).Sweeps;

        /// <summary>操控：这一帧的油门（-1～1，负数是倒车）和车身转多少度（正数往右转）。facing 是现在的车头方向（水平单位向量）</summary>
        protected abstract void Controls(MoverContext ctx, Vector3 facing, float dt, out float throttle, out float turn);

        // ---------------- 内部 ----------------

        // 以这个水平速度沿坡面走，竖直速度是多少
        private static float SpeedAlong(Vector3 horizontalVelocity, Vector3 normal) =>
            VectorMath.AlongSurface(horizontalVelocity, normal).y;
    }
}
