using System;

namespace Universal3C.Controller
{
    /// <summary>
    /// 离开单杠，切到下落：按跳跃松手飞出去；单杠没了（传送、被删掉）就直接掉下去
    /// </summary>
    [Serializable]
    public class BarEndTransition : MovementTransition<BarMode, FallingMode>
    {
        public override bool Evaluate(MoverContext ctx) => ctx.Input.JumpPressed || !From.IsAttached(ctx);

        public override void OnTrigger(MoverContext ctx)
        {
            if (From.IsAttached(ctx))
                From.Release(ctx);
        }
    }
}
