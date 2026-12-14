using System;
using UnityEngine;

namespace Universal3C.Controller
{
    /// <summary>
    /// 进入判定的碰撞检测版：在空中，胶囊碰到能挂的东西的检测范围，就直线移到挂点。
    /// 角色身上所有能挂的模式（AttachMode）共用这一条，不认识具体是滑索还是单杠；移到以后去哪个模式由从过场出发的线决定
    /// </summary>
    [Serializable]
    public class HitTransition : MovementTransition<FallingMode, LerpMode>
    {
        [Tooltip("用多久移到挂点（秒）。不管离多远都用这么久")]
        [SerializeField, Min(0f)] private float lerpTime = 0.15f;

        public override bool Evaluate(MoverContext ctx) => AttachMode.FindTarget(From, ctx, out _) != null;

        public override void OnTrigger(MoverContext ctx)
        {
            AttachMode mode = AttachMode.FindTarget(From, ctx, out Component target);
            if (mode.TryGetAttachPosition(ctx, target, out Vector3 position))
                To.Begin(ctx, position, lerpTime, target, mode);
        }
    }
}
