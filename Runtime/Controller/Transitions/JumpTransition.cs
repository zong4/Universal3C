using System;

namespace Universal3C.Controller
{
    /// <summary>
    /// 起跳：在地面上按了跳跃。从任何模式指向下落模式，触发时调用它的 Jump()（起跳速度由下落模式的重力和跳跃高度决定）
    /// </summary>
    [Serializable]
    public class JumpTransition : MovementTransition<MovementMode, FallingMode>
    {
        public override bool Evaluate(MoverContext ctx) => ctx.Input.JumpPressed && ctx.State.IsGrounded;

        public override void OnTrigger(MoverContext ctx) => To.Jump(ctx);
    }
}
