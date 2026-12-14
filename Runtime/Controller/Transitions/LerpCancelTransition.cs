using System;

namespace Universal3C.Controller
{
    /// <summary>
    /// 过场取消：到了但没挂上（传送打断了、目标没了、去那个模式的线没连或者停用了），切到下落。排在别的从过场出发的线后面，它们都不要才轮到它
    /// </summary>
    [Serializable]
    public class LerpCancelTransition : MovementTransition<LerpMode, FallingMode>
    {
        public override bool Evaluate(MoverContext ctx) => From.GetData(ctx).Arrived;

        // 人就在挂点上：不拦一下的话，切到下落马上又判定能挂、又回到过场，一直停在空中
        public override void OnTrigger(MoverContext ctx)
        {
            LerpMode.Data data = From.GetData(ctx);
            if (data.DestinationMode != null)
                data.DestinationMode.BlockReattach(ctx, data.Destination);
        }
    }
}
