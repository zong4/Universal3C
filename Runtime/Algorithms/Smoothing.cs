using UnityEngine;

namespace Universal3C.Algorithms
{
    /// <summary>
    /// 平滑：和帧率无关的指数逼近。平滑时间 time 秒后，差距剩 1/e（约 37%）。曲线是一开始最快、越来越慢。
    /// 每帧 Lerp(current, target, k) 时，k 用 ExpFactor 算，不同帧率下的效果一样（直接用固定的 k 的话，帧率越高追得越快）
    /// </summary>
    public static class Smoothing
    {
        /// <summary>这一帧往目标走多少比例：1 − exp(−dt / time)。time ≤ 0 时是 1（不平滑，直接到位）</summary>
        public static float ExpFactor(float time, float dt) => time > 0f ? 1f - Mathf.Exp(-dt / time) : 1f;

        /// <summary>current 往 target 指数逼近一帧。time ≤ 0 时直接返回 target</summary>
        public static float Exp(float current, float target, float time, float dt) =>
            Mathf.Lerp(current, target, ExpFactor(time, dt));
    }
}
