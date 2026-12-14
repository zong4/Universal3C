using UnityEngine;

namespace Universal3C.Animation
{
    /// <summary>
    /// 步幅缩放（Stride Warping）：动画按原样播，沿移动方向把脚相对身体的前后距离乘一个比例，步子就跟着变长、变短。
    /// 用在动画走的距离和实际走的距离对不上、又不想改播放速度的时候。
    ///
    /// 为什么踩着的脚不会滑：不用根运动时，脚的位置 = 角色的位置 + 动画里脚相对根的偏移。
    /// 动画里踩着的脚在世界里不动，说明根走多少，偏移就往回退多少。实际的角色只走了动画的 scale 倍，
    /// 偏移也乘 scale，两边就又抵消了，脚照样踩住。所以 scale 要等于"实际走的距离 ÷ 动画走的距离"，
    /// 缩放中心是角色的位置（动画根对应的那一点）。
    ///
    /// 只缩放沿移动方向的水平分量：左右的间距、抬脚的高度不变。目标位置交给脚的 IK，腿怎么弯由 IK 解。
    /// 比例越偏离 1 腿的动作越不自然（缩得太短像碎步，拉得太长腿会伸直），由调用的一方决定能接受的范围
    /// </summary>
    public static class StrideWarping
    {
        /// <summary>
        /// 脚缩放后的位置：foot 相对 pivot 在 direction（水平、会被归一化）上的分量乘 scale，其余分量不变。
        /// direction 为零向量时原样返回
        /// </summary>
        public static Vector3 WarpFoot(Vector3 foot, Vector3 pivot, Vector3 direction, float scale)
        {
            direction.y = 0f;
            float length = direction.magnitude;
            if (length < 1e-6f)
                return foot;
            direction /= length;
            float along = Vector3.Dot(foot - pivot, direction);
            return foot + direction * (along * (scale - 1f));
        }
    }
}
