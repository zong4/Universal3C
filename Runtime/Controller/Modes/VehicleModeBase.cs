using Universal3C.Algorithms;
using UnityEngine;

namespace Universal3C.Controller
{
    /// <summary>
    /// 载具（坦克这类只能沿车头方向前进、后退的车）的基类：用角色的那套"扫描 + 滑动"开车（UE 用 CharacterMovementComponent 做载具的思路），不用物理车轮。
    /// 贴斜面、滑墙、贴地都在地面基类里，这里只算"这一帧水平走多少"：
    /// - 只能沿车身朝向前进、后退，不能横着走；车身按 turnSpeed 转
    /// - 有惯性：这一帧的速度从惯性起点（上一帧实际的水平速度，不超过上一帧想走的速度，见 GroundedMode）在车头方向上的分量开始，
    ///   按加速度 / 刹车减速度往目标速度变。撞墙停下以后速度自然没了，贴着墙滑时也自然变慢，迈台阶那一帧多走的不算；
    ///   不同操控之间切换时也不停车
    /// 子类只决定操控（Controls：油门、这一帧转多少度）。
    /// 碰撞还是竖直的胶囊（和 UE CMC 一样）
    /// </summary>
    public abstract class VehicleModeBase : GroundedMode
    {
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

        // ---------------- 对外（属性、事件） ----------------

        /// <summary>车身转向速度（度/秒），子类的操控按它算这一帧转多少度</summary>
        protected float TurnSpeed => turnSpeed;

        // ---------------- 对外的方法 ----------------

        protected sealed override Vector3 HorizontalMove(MoverContext ctx, Vector3 carried, float dt)
        {
            MoverState state = ctx.State;
            Vector3 facing = VectorMath.HorizontalDirection(state.Facing);
            if (VectorMath.IsNearlyZero(facing))
                facing = Vector3.forward;

            // 油门（-1～1）和这一帧转多少度
            Controls(ctx, facing, dt, out float throttle, out float turn);
            facing = Quaternion.AngleAxis(turn, Vector3.up) * facing;
            state.Facing = facing;

            // 惯性：从惯性起点（车头方向上的分量）往目标速度变
            float current = Vector3.Dot(carried, facing);
            float target = throttle >= 0f ? throttle * moveSpeed : throttle * reverseSpeed;
            // 同方向、要更快：加速；其他（松油门、反方向推、要更慢）：刹车
            bool speedingUp = Mathf.Abs(target) > Mathf.Abs(current) && target * current >= 0f;
            float speed = Mathf.MoveTowards(current, target, (speedingUp ? acceleration : braking) * dt);
            ctx.Internal.MoveSpeed = Mathf.Abs(speed);   // 别的模式（下落）接着用

            return facing * (speed * dt);
        }

        /// <summary>操控：这一帧的油门（-1～1，负数是倒车）和车身转多少度（正数往右转）。facing 是现在的车头方向（水平单位向量）</summary>
        protected abstract void Controls(MoverContext ctx, Vector3 facing, float dt, out float throttle, out float turn);
    }
}
