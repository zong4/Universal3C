using System;

namespace Universal3C.Controller
{
    /// <summary>
    /// 落地：往下落时，被能站的支撑托住了。从下落模式指向任何地面模式。
    /// 支撑是下落模式这一帧滑动时碰到的（能站的面，或者被两个面夹住时交线算的法线）。
    /// "能不能落地"就是"地面模式能不能站在这里"，所以用 To（地面模式）的 slopeLimit 判断；地面模式贴地也是找支撑，
    /// 用的是同一套，落下来一定站得住（不会刚落地就判定离开地面、来回切）。
    /// 只负责判断：贴到地面上、写地面状态是地面模式 Enter 做的（从哪里进地面模式都要做）
    /// </summary>
    [Serializable]
    public class LandTransition : MovementTransition<FallingMode, GroundedMode>
    {
        public override bool Evaluate(MoverContext ctx)
        {
            // 还在往上（比如刚起跳、离地面还很近）就不算落地，不然起跳的第一帧就会被当成落地
            return ctx.Internal.VerticalSpeed <= 0f && MoverCollision.IsWalkable(From.GetData(ctx).AirSupport, To.SlopeLimit);
        }
    }
}
