using System.Collections.Generic;
using UnityEngine;

namespace Universal3C.Controller
{
    /// <summary>
    /// 挂在一个东西上的模式（滑索、单杠这类）的基类：告诉进入的 Transition 现在能挂上什么、挂上去在哪，再由它挂上去。
    /// 放开（或者移到了却没挂上）以后一小段时间里不能再挂上同一个东西：人还在检测范围里，不然马上又挂回去。
    /// 位置都从 ctx 读，所以在拷贝的状态上也能问（轨迹预测）
    /// </summary>
    public abstract class AttachMode : MovementMode
    {
        // ---------------- 类型和常量 ----------------

        private static readonly List<AttachMode> Modes = new List<AttachMode>();   // 复用

        // ---------------- 参数 ----------------

        [Tooltip("放开、或者没挂上以后多久（秒）才能再挂上同一个东西")]
        [SerializeField, Min(0f)] private float reattachDelay = 0.5f;

        // ---------------- 对外的方法 ----------------

        /// <summary>
        /// 和 from 同一个角色的所有 AttachMode 里，在现在的位置有东西能挂的第一个，target 是那个东西。都没有返回 null
        /// </summary>
        public static AttachMode FindTarget(MovementMode from, MoverContext ctx, out Component target)
        {
            target = null;
            from.GetComponents(Modes);
            foreach (AttachMode mode in Modes)
            {
                target = mode.FindAttachTarget(ctx);
                if (target == null)
                    continue;
                if (target != ctx.Internal.ReleasedFrom || ctx.Internal.ReattachDelay <= 0f)
                    return mode;
                target = null;
            }
            return null;
        }

        /// <summary>在现在的位置能挂上的东西（胶囊碰到了它的检测范围），没有返回 null</summary>
        public abstract Component FindAttachTarget(MoverContext ctx);

        /// <summary>从现在的位置挂到 target 上的话，角色（脚底）会在哪。挂不了（包括 target 是 null、不是自己认识的东西）返回 false</summary>
        public abstract bool TryGetAttachPosition(MoverContext ctx, Component target, out Vector3 position);

        /// <summary>挂在 target 上（要能挂）身体朝哪（水平的单位向量），没要求是 0。过场一开始就会问，身体和镜头提前转过去</summary>
        public abstract Vector3 GetFaceDirection(MoverContext ctx, Component target);

        /// <summary>从现在的位置挂到 target 上（要能挂）。由进入的 Transition 在切到这个模式之前调用</summary>
        public abstract void Attach(MoverContext ctx, Component target);

        public override void Exit(MoverContext ctx)
        {
            BlockReattach(ctx, AttachedTo(ctx));
            ctx.State.FaceDirection = Vector3.zero;
        }

        /// <summary>接下来一小段时间里不能再挂上 target</summary>
        public void BlockReattach(MoverContext ctx, Component target)
        {
            ctx.Internal.ReleasedFrom = target;
            ctx.Internal.ReattachDelay = reattachDelay;
        }

        /// <summary>现在挂着的东西，没有是 null</summary>
        protected abstract Component AttachedTo(MoverContext ctx);
    }
}
