using System;

namespace Universal3C.Controller
{
    /// <summary>离开地面：脚下没有能站的地面了（走出平台边缘、地面变得太陡）。从地面模式指向下落模式</summary>
    [Serializable]
    public class LeaveGroundTransition : MovementTransition<GroundedMode, FallingMode>
    {
        public override bool Evaluate(MoverContext ctx) => !ctx.State.IsGrounded;

        public override void OnTrigger(MoverContext ctx) => ctx.Internal.VerticalSpeed = From.TakeoffVerticalSpeed(ctx);
    }
}
