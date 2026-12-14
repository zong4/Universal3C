using System;

namespace Universal3C.Controller
{
    /// <summary>
    /// 过场移到了，去的是 To 能挂的东西：挂上去。不认识具体是滑索还是单杠，每个能挂的模式从过场连一条
    /// </summary>
    [Serializable]
    public class AttachTransition : MovementTransition<LerpMode, AttachMode>
    {
        public override bool Evaluate(MoverContext ctx)
        {
            LerpMode.Data data = From.GetData(ctx);
            return data.Arrived && To.TryGetAttachPosition(ctx, data.Destination, out _);
        }

        public override void OnTrigger(MoverContext ctx) => To.Attach(ctx, From.GetData(ctx).Destination);
    }
}
