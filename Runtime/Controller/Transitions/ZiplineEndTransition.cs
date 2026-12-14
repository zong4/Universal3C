using System;

namespace Universal3C.Controller
{
    /// <summary>
    /// 滑到头：滑过滑索的终点（或者滑索没了），切到下落。速度由滑索模式每帧写好，下落接着用
    /// </summary>
    [Serializable]
    public class ZiplineEndTransition : MovementTransition<ZiplineMode, FallingMode>
    {
        public override bool Evaluate(MoverContext ctx)
        {
            ZiplineMode.Data data = From.GetData(ctx);
            return !From.IsAttached(ctx) || data.Distance >= data.Line.Length;
        }
    }
}
