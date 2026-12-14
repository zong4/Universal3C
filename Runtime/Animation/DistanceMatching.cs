using UnityEngine;

namespace Universal3C.Animation
{
    /// <summary>
    /// 距离匹配：动画播到哪由移动走了多远决定，不按时间往前放，脚就不会在地上滑。
    /// 位置照样由移动决定，动画只是挑和它对得上的那一帧。
    ///
    /// 曲线是距离曲线（时间 → 累计走过的距离，只增不减）。按距离反查时间：
    /// 二分找到距离跨过它的两个关键帧，中间线性插值。曲线有平的一段（这段不走）时取最早到达的时间
    /// </summary>
    public static class DistanceMatching
    {
        /// <summary>整段走过的距离（最后一个关键帧的值）</summary>
        public static float TotalDistance(AnimationCurve curve) =>
            curve.length > 0 ? curve[curve.length - 1].value : 0f;

        /// <summary>累计走到 distance 的时间。比 0 小取开头，超过整段取最早走满的时间</summary>
        public static float TimeAtDistance(AnimationCurve curve, float distance)
        {
            int count = curve.length;
            if (count == 0)
                return 0f;
            if (distance <= curve[0].value)
                return curve[0].time;
            if (distance >= curve[count - 1].value)
                distance = curve[count - 1].value;

            // 第一个值不小于 distance 的关键帧
            int lo = 1, hi = count - 1;
            while (lo < hi)
            {
                int mid = (lo + hi) / 2;
                if (curve[mid].value < distance)
                    lo = mid + 1;
                else
                    hi = mid;
            }
            Keyframe a = curve[lo - 1], b = curve[lo];
            float span = b.value - a.value;
            float t = span > 0f ? (distance - a.value) / span : 1f;
            return Mathf.Lerp(a.time, b.time, t);
        }

        /// <summary>
        /// 停下来用：离停下的位置还剩 remaining，对应的时间。停下的位置是整段走完的地方。
        /// 剩的比整段还多取开头；剩 0 取最早走满的时间（之后是原地收势，按正常速度播）
        /// </summary>
        public static float TimeAtRemainingDistance(AnimationCurve curve, float remaining) =>
            TimeAtDistance(curve, TotalDistance(curve) - remaining);

        /// <summary>从 time（秒）到结尾还要走多远（归一化）</summary>
        public static float RemainingDistanceAt(AnimationCurve curve, float time) =>
            TotalDistance(curve) - curve.Evaluate(time);
    }
}
