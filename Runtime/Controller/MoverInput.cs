using UnityEngine;

namespace Universal3C.Controller
{
    /// <summary>这一帧的输入，已经转成世界方向。由驱动的人组装，交给 Transition 和移动模式</summary>
    public struct MoverInput
    {
        /// <summary>
        /// 没转成世界方向的摇杆 / WASD（x 右、y 前，每个轴各自 -1～1，斜向不限制长度：W+D 是 (1, 1)）。
        /// 不按镜头走的操控（比如"转向 + 油门"）读它
        /// </summary>
        public Vector2 RawMove;

        /// <summary>想移动的方向（水平，长度 0～1）</summary>
        public Vector3 Move;

        public bool JumpPressed;

        /// <summary>按住冲刺</summary>
        public bool SprintHeld;
    }
}
