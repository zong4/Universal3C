using Universal3C.Algorithms;
using UnityEngine;

namespace Universal3C.Controller
{
    /// <summary>
    /// 过场：在一小段时间里把角色从现在的位置移到目标位置，给"进入"用：要挂到滑索、单杠这类东西上时，先移到挂点再切过去。
    /// - 进入的 Transition 在切过来之前调用 Begin 或 BeginArc，说移到哪、用多久、去的是什么东西
    /// - 两种走法：Begin 是匀速直线，速度保持进来之前的，给碰到了才移的（时间很短）；
    ///   BeginArc 是抛物线，速度是曲线上的，给提前预测、要飞一会儿的
    /// - 抛物线：水平匀速直线；竖直从现在的竖直速度开始，换一个正好落在终点的加速度（位移 = v·t + ½·a·t²），所以竖直速度是连续的
    /// - 到了以后去哪个模式由离开的 Transition 决定：看 Arrived，再看 Destination 是不是自己认识的
    /// - 位置直接放，不扫描、不做碰撞；输入不管
    /// </summary>
    [ModeId("u3c:LerpMode")]
    [DisallowMultipleComponent]
    [AddComponentMenu("Universal3C/Controller/LerpMode")]
    public class LerpMode : MovementMode
    {
        // ---------------- 类型和常量 ----------------

        /// <summary>过场自己的状态</summary>
        public class Data : ModeData
        {
            /// <summary>从哪移（脚底）</summary>
            public Vector3 Start;

            /// <summary>移到哪（脚底）</summary>
            public Vector3 Target;

            /// <summary>一共用多久（秒）</summary>
            public float Duration;

            /// <summary>过了多久（秒）</summary>
            public float Elapsed;

            /// <summary>走抛物线（否则匀速直线）</summary>
            public bool Arc;

            /// <summary>抛物线开始时的竖直速度（米/秒，往上是正）</summary>
            public float StartVerticalSpeed;

            /// <summary>去的是什么东西（比如一条滑索），离开的 Transition 按它认。没有去处（传送打断了）是 null</summary>
            public Component Destination;

            /// <summary>到了以后要切到的模式（只给外面看，切不切由离开的 Transition 决定）</summary>
            public AttachMode DestinationMode;

            /// <summary>到了（被打断也算，这时 Destination 是 null）</summary>
            public bool Arrived => Elapsed >= Duration;
        }

        // ---------------- 对外（属性、事件） ----------------

        public override bool KeepsVelocity => true;

        // ---------------- 对外的方法 ----------------

        /// <summary>这个模式自己的状态</summary>
        public Data GetData(MoverContext ctx) => ctx.GetData<Data>(this);

        /// <summary>从现在的位置用 duration 秒匀速直线移到 target（脚底），去的是 destination，到了用 mode 挂上去。由进入的 Transition 在切到这个模式之前调用</summary>
        public void Begin(MoverContext ctx, Vector3 target, float duration, Component destination, AttachMode mode)
        {
            Data data = GetData(ctx);
            data.Start = ctx.Internal.Position;
            data.Target = target;
            data.Duration = duration;
            data.Destination = destination;
            data.DestinationMode = mode;
        }

        /// <summary>和 Begin 一样，但走抛物线：从现在的竖直速度开始。duration 要大于 0</summary>
        public void BeginArc(MoverContext ctx, Vector3 target, float duration, Component destination, AttachMode mode)
        {
            Begin(ctx, target, duration, destination, mode);
            Data data = GetData(ctx);
            data.Arc = true;
            data.StartVerticalSpeed = ctx.Internal.VerticalSpeed;
        }

        public override void Enter(MoverContext ctx)
        {
            ctx.State.ClearGround();
            Data data = GetData(ctx);
            ctx.State.AttachTarget = data.Destination;
            ctx.State.AttachMode = data.DestinationMode;
            ctx.State.AttachTime = data.Duration;
            // 只给了去处、没说用哪个模式挂（自己写的 Transition 调 Begin 时传了 null）：不知道要朝哪，不转身
            if (data.Destination != null && data.DestinationMode != null)
                ctx.State.FaceDirection = data.DestinationMode.GetFaceDirection(ctx, data.Destination);
        }

        public override void Exit(MoverContext ctx) => ClearAttach(ctx);

        /// <summary>传送打断过场：没有去处了，下一帧由离开的 Transition 切走</summary>
        public override void OnTeleport(MoverContext ctx)
        {
            ctx.ResetData(this);
            ClearAttach(ctx);
        }

        public override void Tick(MoverContext ctx, float dt)
        {
            Data data = GetData(ctx);
            if (data.Arrived)
                return;
            data.Elapsed += dt;
            ctx.State.AttachTime = Mathf.Max(0f, data.Duration - data.Elapsed);
            if (data.Arc)
                MoveAlongArc(ctx, data);
            else
                ctx.Internal.Position = Vector3.Lerp(data.Start, data.Target, data.Elapsed / data.Duration);
        }

        // ---------------- 内部 ----------------

        private static void ClearAttach(MoverContext ctx)
        {
            ctx.State.AttachTarget = null;
            ctx.State.AttachMode = null;
            ctx.State.FaceDirection = Vector3.zero;
        }

        // 放到抛物线上现在的位置，速度也写成曲线上的，下一个模式接着用
        private static void MoveAlongArc(MoverContext ctx, Data data)
        {
            float duration = data.Duration;
            float t = Mathf.Min(data.Elapsed, duration);
            Vector3 delta = data.Target - data.Start;
            float v0 = data.StartVerticalSpeed;
            float acceleration = 2f * (delta.y - v0 * duration) / (duration * duration);

            Vector3 horizontal = VectorMath.Horizontal(delta) / duration;
            float verticalSpeed = v0 + acceleration * t;
            ctx.Internal.Position = data.Start + horizontal * t + Vector3.up * (v0 * t + 0.5f * acceleration * t * t);
            ctx.State.Velocity = horizontal + Vector3.up * verticalSpeed;
            ctx.Internal.MoveSpeed = horizontal.magnitude;
            ctx.Internal.VerticalSpeed = verticalSpeed;
        }
    }
}
