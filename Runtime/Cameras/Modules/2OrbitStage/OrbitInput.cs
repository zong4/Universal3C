using Universal3C.Inputs;
using UnityEngine;

namespace Universal3C.Cameras
{
    /// <summary>
    /// 环绕：鼠标或手柄右摇杆控制 yaw / pitch，pitch 限制在 minPitch～maxPitch。
    /// - 鼠标是"这一帧移动了多少"，不乘 dt；摇杆是"推了多少"，乘 dt 变成角速度
    /// - 输入从调度者拿（和移动同一个输入源）。调试菜单打开时是空输入，镜头不转；鼠标锁定由输入源管
    /// - 维护"多久没转视角"：有输入清零，没有就加 dt
    /// </summary>
    [AddComponentMenu("Universal3C/Cameras/2 OrbitStage/OrbitInput")]
    public class OrbitInput : CameraModule
    {
        // ---------------- 参数 ----------------

        [Tooltip("俯仰角范围（度），正数是从上往下看")]
        [SerializeField] private float minPitch = -30f;
        [SerializeField] private float maxPitch = 70f;

        [Tooltip("鼠标灵敏度（度 / Mouse X 轴的单位）")]
        [SerializeField] private float mouseSensitivity = 2f;

        [Tooltip("右摇杆推满时的转速（度/秒）")]
        [SerializeField] private float stickSpeed = 180f;

        [Tooltip("上下反转")]
        [SerializeField] private bool invertY;

        // ---------------- 对外（属性、事件） ----------------

        public override CameraStage Stage => CameraStage.Orbit;

        /// <summary>俯仰角下限（度，最往上看）</summary>
        public float MinPitch => minPitch;

        /// <summary>俯仰角上限（度，最往下看）</summary>
        public float MaxPitch => maxPitch;

        // ---------------- 对外的方法 ----------------

        // 改了俯仰范围：让同一个 Rig 上按俯仰调距离的模块检查它的点还在不在范围里
        protected override void OnValidate()
        {
            base.OnValidate();
            if (TryGetComponent(out PitchDistance pitchDistance))
                pitchDistance.ValidatePoints();
        }

        public override void Process(CameraDirector director, ref CameraPose pose)
        {
            // 编辑器预览（不运行时）：不读输入，用调度者给的朝向
            if (!Application.isPlaying)
            {
                pose.Pitch = Mathf.Clamp(pose.Pitch, minPitch, maxPitch);
                return;
            }

            InputFrame input = director.ReadInput();
            float dt = director.DeltaTime;
            float lookX = input.Look.x * stickSpeed * dt + input.LookDelta.x * mouseSensitivity;
            float lookY = input.Look.y * stickSpeed * dt + input.LookDelta.y * mouseSensitivity;
            if (invertY)
                lookY = -lookY;

            pose.LookIdleTime = lookX != 0f || lookY != 0f ? 0f : pose.LookIdleTime + dt;
            pose.Yaw += lookX;
            pose.Pitch = Mathf.Clamp(pose.Pitch - lookY, minPitch, maxPitch);
        }
    }
}
