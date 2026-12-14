using Universal3C.Algorithms;
using Universal3C.World;
using UnityEngine;

namespace Universal3C.Controller
{
    /// <summary>
    /// 挂在单杠上。
    /// - 挂上去：抓离手最近的点，不抓两头 edgeMargin 以内的
    /// - 挂着时位置不动，摆荡只是表现
    /// - 荡的方向（前面）水平、垂直于杠，挂上去那一刻的速度往哪边就朝哪边
    /// - 不判断什么时候下来：由离开的 Transition 切走，松手飞出去的速度是这里的 Release 给的，固定往前上方
    /// </summary>
    [ModeId("u3c:BarMode")]
    [DisallowMultipleComponent]
    [AddComponentMenu("Universal3C/Controller/BarMode")]
    public class BarMode : AttachLineMode<Bar, BarMode.Data>
    {
        // ---------------- 类型和常量 ----------------

        /// <summary>单杠模式自己的状态</summary>
        public class Data : AttachLineData
        {
            /// <summary>荡的方向（水平的单位向量，垂直于杠）</summary>
            public Vector3 Forward;
        }

        // ---------------- 参数 ----------------

        [Tooltip("离杠的两头多近（米）以内不抓，人不会挂到柱子上")]
        [SerializeField, Min(0f)] private float edgeMargin = 0.4f;

        [Tooltip("松手时往前的速度（米/秒）")]
        [SerializeField, Min(0f)] private float releaseForwardSpeed = 5f;

        [Tooltip("松手时往上的速度（米/秒）")]
        [SerializeField, Min(0f)] private float releaseUpSpeed = 6f;

        // ---------------- 对外的方法 ----------------

        // 垂直于杠，速度往哪边就朝哪边
        public override Vector3 GetFaceDirection(MoverContext ctx, Component target)
        {
            Vector3 forward = Vector3.Cross(Vector3.up, VectorMath.HorizontalDirection(((Bar)target).Direction));
            return Vector3.Dot(ctx.State.Velocity, forward) < 0f ? -forward : forward;
        }

        /// <summary>松手：往前上方飞出去。由离开的 Transition 在切走之前调用</summary>
        public void Release(MoverContext ctx)
        {
            ctx.State.Velocity = GetData(ctx).Forward * releaseForwardSpeed + Vector3.up * releaseUpSpeed;
            ctx.Internal.MoveSpeed = releaseForwardSpeed;
            ctx.Internal.VerticalSpeed = releaseUpSpeed;
        }

        public override void Enter(MoverContext ctx)
        {
            base.Enter(ctx);
            ctx.Internal.MoveSpeed = 0f;
            ctx.Internal.VerticalSpeed = 0f;
            GetData(ctx).Forward = ctx.State.FaceDirection;
        }

        public override void Tick(MoverContext ctx, float dt)
        {
            if (IsAttached(ctx))
                PlaceOnLine(ctx);
        }

        // 避开两头。杠太短避不开就抓中间
        protected override float AttachDistance(MoverContext ctx, Bar bar)
        {
            float margin = Mathf.Min(edgeMargin, bar.Length * 0.5f);
            return Mathf.Clamp(base.AttachDistance(ctx, bar), margin, bar.Length - margin);
        }
    }
}
