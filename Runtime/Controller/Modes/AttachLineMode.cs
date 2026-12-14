using Universal3C.World;
using UnityEngine;

namespace Universal3C.Controller
{
    /// <summary>挂在一根线上的模式自己的状态</summary>
    public abstract class AttachLineData : ModeData
    {
        /// <summary>挂着的线。还没挂上、已经放开是 null</summary>
        public AttachLine Line;

        /// <summary>手在线上离起点多远（米）</summary>
        public float Distance;
    }

    /// <summary>
    /// 用手挂在一根线（AttachLine）上的模式的基类，滑索、单杠共用：找线、算挂在哪、挂上去、把角色放在线上。
    /// 子类只管自己特有的：身体朝哪、挂上以后怎么动。
    /// - 挂上去：挂在线上离手最近的点；手在脚底往上 hangHeight 的地方
    /// - 位置直接放在线上，不扫描、不做碰撞
    /// TLine 是挂哪种线，TData 是子类自己的状态
    /// </summary>
    public abstract class AttachLineMode<TLine, TData> : AttachMode
        where TLine : AttachLine
        where TData : AttachLineData, new()
    {
        // ---------------- 参数 ----------------

        [Tooltip("手离脚底多高（米）：挂着时手在线上，脚底在线下面这么多。挂着的动画、道具按它做，改了手就对不上")]
        [SerializeField, Min(0f)] private float hangHeight = 2f;

        // ---------------- 对外（属性、事件） ----------------

        /// <summary>手离脚底多高（米）</summary>
        public float HangHeight => hangHeight;

        // ---------------- 对外的方法 ----------------

        /// <summary>这个模式自己的状态</summary>
        public TData GetData(MoverContext ctx) => ctx.GetData<TData>(this);

        /// <summary>现在挂着线（线还在、有效）。放开了、线没了是 false</summary>
        public bool IsAttached(MoverContext ctx) => IsUsable(GetData(ctx).Line);

        /// <summary>从现在的位置能不能挂到 line 上（可以是 null）</summary>
        public virtual bool CanAttach(MoverContext ctx, TLine line) => IsUsable(line);

        public override Component FindAttachTarget(MoverContext ctx)
        {
            TLine line = ctx.FindTrigger<TLine>();
            return CanAttach(ctx, line) ? line : null;
        }

        public override bool TryGetAttachPosition(MoverContext ctx, Component target, out Vector3 position)
        {
            position = default;
            if (!(target is TLine line) || !CanAttach(ctx, line))
                return false;
            position = HangPosition(line, AttachDistance(ctx, line));
            return true;
        }

        public override void Attach(MoverContext ctx, Component target)
        {
            var line = (TLine)target;
            TData data = GetData(ctx);
            data.Line = line;
            data.Distance = AttachDistance(ctx, line);
        }

        public override void Enter(MoverContext ctx)
        {
            ctx.State.ClearGround();
            if (!IsAttached(ctx))
            {
                Debug.LogError($"切到 {GetType().Name} 之前没有挂到有效的线上（进入的 Transition 要调用 Attach）", this);
                return;
            }
            ctx.State.FaceDirection = GetFaceDirection(ctx, GetData(ctx).Line);
            PlaceOnLine(ctx);
        }

        /// <summary>传送时放开，不重新 Enter（会又放回线上）。没挂着了，下一帧由离开的 Transition 切走</summary>
        public override void OnTeleport(MoverContext ctx) => ctx.ResetData(this);

        protected override Component AttachedTo(MoverContext ctx) => GetData(ctx).Line;

        /// <summary>从现在的位置挂到 line 上，手在线上离起点多远：离手最近的点</summary>
        protected virtual float AttachDistance(MoverContext ctx, TLine line) =>
            line.ClosestDistance(ctx.Internal.Position + Vector3.up * hangHeight);

        /// <summary>手放在线上（要挂着）</summary>
        protected void PlaceOnLine(MoverContext ctx)
        {
            TData data = GetData(ctx);
            ctx.Internal.Position = HangPosition(data.Line, data.Distance);
        }

        // ---------------- 内部 ----------------

        private static bool IsUsable(AttachLine line) => line != null && line.IsValid;

        // 手在线上离起点 distance 米的地方时，脚底的位置（在下面 hangHeight）
        private Vector3 HangPosition(AttachLine line, float distance) => line.PointAt(distance) - Vector3.up * hangHeight;
    }
}
