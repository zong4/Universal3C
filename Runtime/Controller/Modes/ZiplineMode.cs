using Universal3C.Algorithms;
using Universal3C.World;
using UnityEngine;

namespace Universal3C.Controller
{
    /// <summary>
    /// 挂在滑索上往终点滑。
    /// - 速度：沿线的速度从挂上去那一刻的速度在线方向上的分量开始（往回的算 0），按 acceleration 变到 ziplineSpeed，不看坡度
    /// - 不判断什么时候下来：滑过终点由离开的 Transition 切走。滑过终点的那一帧照样沿线往外走（Distance 超过线长），速度不断
    /// - 每帧把沿线速度拆成水平（MoveSpeed）和竖直（VerticalSpeed）写回，切到下落时接着用
    /// </summary>
    [ModeId("u3c:ZiplineMode")]
    [DisallowMultipleComponent]
    [AddComponentMenu("Universal3C/Controller/ZiplineMode")]
    public class ZiplineMode : AttachLineMode<Zipline, ZiplineMode.Data>
    {
        // ---------------- 类型和常量 ----------------

        /// <summary>滑索模式自己的状态</summary>
        public class Data : AttachLineData
        {
            /// <summary>沿滑索的速度（米/秒，往终点是正）</summary>
            public float Speed;
        }

        // ---------------- 参数 ----------------

        [Tooltip("滑索上的速度（米/秒）：挂上去以后加速（或减速）到这个速度")]
        [SerializeField, Min(0f)] private float ziplineSpeed = 8f;

        [Tooltip("加速度（米/秒²）：从挂上去时的速度变到滑索速度")]
        [SerializeField, Min(0f)] private float acceleration = 6f;

        // ---------------- 对外的方法 ----------------

        /// <summary>
        /// 挂上去还有得滑：离手最近的点没到终点。到了终点还挂的话，这一帧就滑到头、又切走，
        /// 进入的条件要是还成立会来回切
        /// </summary>
        public override bool CanAttach(MoverContext ctx, Zipline zipline) =>
            base.CanAttach(ctx, zipline) && AttachDistance(ctx, zipline) < zipline.Length;

        // 沿线往终点
        public override Vector3 GetFaceDirection(MoverContext ctx, Component target) =>
            VectorMath.HorizontalDirection(((Zipline)target).Direction);

        public override void Enter(MoverContext ctx)
        {
            base.Enter(ctx);
            if (!IsAttached(ctx))
                return;
            // 挂上去之前的速度：水平按惯性起点，竖直用竖直速度
            Vector3 before = CarriedHorizontalVelocity(ctx) + Vector3.up * ctx.Internal.VerticalSpeed;
            Data data = GetData(ctx);
            data.Speed = Mathf.Max(0f, Vector3.Dot(before, data.Line.Direction));
        }

        public override void Tick(MoverContext ctx, float dt)
        {
            if (!IsAttached(ctx))
                return;
            Data data = GetData(ctx);
            data.Speed = Mathf.MoveTowards(data.Speed, ziplineSpeed, acceleration * dt);
            data.Distance += data.Speed * dt;
            PlaceOnLine(ctx);

            Vector3 velocity = data.Line.Direction * data.Speed;
            ctx.Internal.MoveSpeed = VectorMath.Horizontal(velocity).magnitude;
            ctx.Internal.VerticalSpeed = velocity.y;
        }
    }
}
