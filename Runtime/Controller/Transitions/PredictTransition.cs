using System;
using UnityEngine;

namespace Universal3C.Controller
{
    /// <summary>
    /// 进入判定的轨迹预测版：在空中每帧往后模拟一段，发现会碰到能挂的东西，就提前开始沿抛物线飞过去。
    /// 角色身上所有能挂的模式（AttachMode）共用这一条，不认识具体是滑索还是单杠；飞到以后去哪个模式由从过场出发的线决定。
    ///
    /// 怎么预测：拷贝一份状态，让下落模式自己往后走，假设玩家一直保持现在的输入。重力、空中控制、撞墙都和真的一样
    /// - 还没碰到检测范围就被托住（落地、落在陡坡上）：不进
    /// - 碰到检测范围以后接着走，找离挂上去的位置最近的时刻：那时的挂点是终点，离现在多久就是飞多久
    /// - 预测的时间用完了还在靠近：先不进，等再近一点
    /// </summary>
    [Serializable]
    public class PredictTransition : MovementTransition<FallingMode, LerpMode>
    {
        // ---------------- 类型和常量 ----------------

        // 往后模拟时一步多长（秒）
        private const float StepTime = 1f / 60f;

        // 托住角色的面的法线往上超过这么多，算被托住。竖直的墙不算，留一点浮点误差
        private const float SupportTolerance = 0.01f;

        private const float DrawTime = 5f;   // 触发时的预测轨迹画多久（秒）

        // 预测的结果
        private struct Prediction
        {
            public Component Target;   // 去挂什么
            public AttachMode Mode;    // 到了用哪个模式挂，还没碰到东西是空
            public Vector3 Position;   // 挂上去以后角色（脚底）在哪
            public float Time;         // 多久以后到（秒）
        }

        // ---------------- 参数 ----------------

        [Tooltip("往后预测多久（秒）：最多提前这么久开始飞过去")]
        [SerializeField, Min(0f)] private float maxTime = 0.6f;

        [Tooltip("至少飞多久（秒）：很近才发现的话（比如空中突然转向）不会一下子闪过去")]
        [SerializeField, Min(0.01f)] private float minTime = 0.15f;

        [Tooltip("调试：画预测的轨迹（Game 视图要打开 Gizmos）。黄色是没打中的，白色是触发那一刻的")]
        [SerializeField] private bool drawPath;

        // ---------------- 对外的方法 ----------------

        public override bool Evaluate(MoverContext ctx) => TryPredict(ctx, Color.yellow, 0f, out _);

        // 重新算一次，不把结果存下来：Transition 上不存运行时状态，状态一样算出来也一样
        public override void OnTrigger(MoverContext ctx)
        {
            if (TryPredict(ctx, Color.white, DrawTime, out Prediction result))
                To.BeginArc(ctx, result.Position, Mathf.Max(result.Time, minTime), result.Target, result.Mode);
        }

        // ---------------- 内部 ----------------

        private bool TryPredict(MoverContext ctx, Color color, float drawTime, out Prediction result)
        {
            result = default;
            MoverContext copy = ctx.Clone();
            float best = float.MaxValue;
            for (float time = StepTime; time <= maxTime; time += StepTime)
            {
                Vector3 before = copy.Internal.Position;
                From.Step(copy, StepTime);
                if (drawPath)
                    Debug.DrawLine(before, copy.Internal.Position, color, drawTime);

                // 先看碰到没有再看托住没有：检测范围贴着地时，落地那一刻碰到也算
                if (result.Mode == null)
                    result.Mode = AttachMode.FindTarget(From, copy, out result.Target);
                if (result.Mode != null)
                {
                    if (!result.Mode.TryGetAttachPosition(copy, result.Target, out Vector3 position))
                        return best < float.MaxValue;   // 过头了，用前面最近的
                    float distance = Vector3.Distance(copy.Internal.Position, position);
                    if (distance >= best)
                        return true;   // 开始远离了，上一步就是最近的
                    best = distance;
                    result.Position = position;
                    result.Time = time;
                }

                if (From.GetData(copy).AirSupport.y > SupportTolerance)
                    return result.Mode != null;
            }
            return false;
        }
    }
}
