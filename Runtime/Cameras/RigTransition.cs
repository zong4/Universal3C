using System;
using UnityEngine;

namespace Universal3C.Cameras
{
    /// <summary>
    /// 相机状态机里的一条线：从一个 Rig 切到另一个 Rig 时的过渡时长和效果（震动）。from / to 为空表示「任何 Rig」。
    /// 存在调度者的列表里，只在面板里连线创建、选中编辑。用哪条由状态机决定。
    /// 字段名就是场景里存的名字，改名会丢数据
    /// </summary>
    [Serializable]
    public struct RigTransition
    {
        [Tooltip("从哪个 Rig（空 = 任何）")]
        public CameraRig from;

        [Tooltip("到哪个 Rig（空 = 任何）")]
        public CameraRig to;

        [Tooltip("过渡时长（秒）")]
        public float blendTime;

        [Tooltip("切换时震动的最大角度（度），0 = 不震")]
        public float shakeAmplitude;

        [Tooltip("震动持续多久（秒）")]
        public float shakeDuration;

        // 在面板里这条线的形状（只给编辑器用，(0, 0) = 自动摆放）
        [HideInInspector] public Vector2 graphBend;
    }
}
