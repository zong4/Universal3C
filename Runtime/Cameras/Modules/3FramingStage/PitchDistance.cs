using System;
using UnityEngine;

namespace Universal3C.Cameras
{
    /// <summary>
    /// 按俯仰角调距离：往上看（pitch 为负）时拉近，往下看时拉远。在基础距离之后，乘一个倍数。
    /// 不拉近的话，往上看时镜头会钻到地面下面，碰撞又会把它挤到角色脸上。
    /// 倍数由几个点（俯仰角, 倍数）决定，点和点之间线性插值，超出最外面的点取端点的值。
    /// 俯仰角是度数（负数往上看，0 水平，正数往下看）。点超出同一个 Rig 的俯仰范围时报警告
    /// （只提醒，不改值：自动改会悄悄丢数据）
    /// </summary>
    [AddComponentMenu("Universal3C/Cameras/3 FramingStage/PitchDistance")]
    public class PitchDistance : OptionalCameraModule
    {
        // ---------------- 类型和常量 ----------------

        [Serializable]
        private struct Point
        {
            [Tooltip("俯仰角（度）：负数往上看，0 水平，正数往下看；要在 OrbitInput 的 minPitch～maxPitch 里")]
            public float pitch;

            [Tooltip("距离乘多少")]
            public float scale;

            public Point(float pitch, float scale)
            {
                this.pitch = pitch;
                this.scale = scale;
            }
        }

        // ---------------- 参数 ----------------

        [Tooltip("俯仰 → 距离倍数，点之间线性插值；顺序随意")]
        [SerializeField] private Point[] points =
        {
            new Point(-30f, 0.45f), new Point(0f, 0.85f), new Point(15f, 1f), new Point(70f, 1.25f),
        };

        // ---------------- 对外（属性、事件） ----------------

        public override CameraStage Stage => CameraStage.Framing;

        // ---------------- Unity 生命周期 ----------------

        protected override void OnValidate()
        {
            base.OnValidate();
            ValidatePoints();
        }

        // ---------------- 对外的方法 ----------------

        public override void Process(CameraDirector director, ref CameraPose pose)
        {
            pose.Distance *= Scale(pose.Pitch);
        }

        /// <summary>检查点在不在俯仰范围里，超出的报警告。改自己的参数时查一次，改俯仰范围时也会调</summary>
        public void ValidatePoints()
        {
            var orbit = GetComponent<OrbitInput>();
            if (orbit == null || points == null)
                return;
            foreach (Point p in points)
            {
                if (p.pitch < orbit.MinPitch || p.pitch > orbit.MaxPitch)
                    Debug.LogWarning($"{name} 的 PitchDistance：点 {p.pitch}° 超出 OrbitInput 的俯仰范围（{orbit.MinPitch}°～{orbit.MaxPitch}°），用不到", this);
            }
        }

        // ---------------- 内部 ----------------

        // 找 x 两边最近的点，线性插值；只有一边有点时取那个点的值。没有点时不改距离
        private float Scale(float x)
        {
            bool hasLow = false, hasHigh = false;
            Point low = default, high = default;
            foreach (Point p in points)
            {
                if (p.pitch <= x && (!hasLow || p.pitch > low.pitch))
                {
                    low = p;
                    hasLow = true;
                }
                if (p.pitch >= x && (!hasHigh || p.pitch < high.pitch))
                {
                    high = p;
                    hasHigh = true;
                }
            }
            if (!hasLow && !hasHigh)
                return 1f;
            if (!hasLow)
                return high.scale;
            if (!hasHigh || high.pitch <= low.pitch)
                return low.scale;
            return Mathf.Lerp(low.scale, high.scale, (x - low.pitch) / (high.pitch - low.pitch));
        }
    }
}
