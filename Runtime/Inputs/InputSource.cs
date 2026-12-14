using UnityEngine;

namespace Universal3C.Inputs
{
    /// <summary>
    /// 一帧的输入（已经从设备读好、整理好的"意图"）。移动和镜头只读它，不直接读键盘、手柄
    /// </summary>
    public struct InputFrame
    {
        /// <summary>移动（x 右、y 前，长度 0～1，没转成世界方向）：WASD、左摇杆</summary>
        public Vector2 Move;

        /// <summary>这一帧按下了跳跃</summary>
        public bool JumpPressed;

        /// <summary>按住冲刺（键盘 Left Shift、手柄按下左摇杆）</summary>
        public bool SprintHeld;

        /// <summary>转视角的摇杆（右摇杆，-1～1，是"推了多少"，用的时候乘转速和 dt）</summary>
        public Vector2 Look;

        /// <summary>转视角的鼠标：这一帧移动了多少（不乘 dt）。鼠标没锁住时是 0</summary>
        public Vector2 LookDelta;

        /// <summary>缩放：这一帧滚轮滚了几格（往前滚是正）</summary>
        public float Zoom;
    }

    /// <summary>
    /// 输入源：给出这一帧的输入，移动和镜头都从它拿。
    /// 谁在控制就换哪个实现，用的地方不改（和 UE 里 PlayerController、AIController 往 Pawn 喂同一种输入是一个思路）：
    /// 玩家用读设备的子类；AI、回放以后写自己的子类。
    /// 读设备的子类要保证：输入总开关关着（调试菜单开着）、没在运行时返回空输入
    /// </summary>
    public abstract class InputSource : MonoBehaviour
    {
        /// <summary>这一帧的输入。同一帧里调几次都一样（按下这类"这一帧"的事件也是）</summary>
        public abstract InputFrame Read();
    }
}
