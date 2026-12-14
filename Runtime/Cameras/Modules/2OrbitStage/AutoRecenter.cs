using Universal3C.Algorithms;
using Universal3C.Controller;
using UnityEngine;

namespace Universal3C.Cameras
{
    /// <summary>
    /// 自动回正：玩家一段时间没转视角、角色在移动时（或者模式要求了朝向），镜头慢慢转到角色身后。在同阶段处理输入的基础模块之后执行。
    /// "身后"按哪个方向算由 target 选：移动方向，朝向（比如载具倒车时还是转到车身后面），
    /// 或者模式要求的朝向（比如滑索是线的方向，去挂的途中就有了；没要求时不回正）。
    /// 目标方向和镜头朝向的夹角超过 maxAngle 时不回正（角色朝着镜头跑），不然镜头会绕着角色转一大圈。
    /// 移动方向、朝向这两种要在移动才回正，模式要求的朝向不看速度。
    /// 还可以要求没有移动输入时才回正（inputCondition），读的是移动收到的同一份输入
    /// </summary>
    [AddComponentMenu("Universal3C/Cameras/2 OrbitStage/AutoRecenter")]
    public class AutoRecenter : OptionalCameraModule
    {
        // ---------------- 类型和常量 ----------------

        public enum Target
        {
            Velocity,        // 移动方向
            Facing,          // 朝向
            FaceDirection,   // 模式要求的朝向
        }

        public enum InputCondition
        {
            Any,                 // 不看移动输入
            NoHorizontalInput,   // 没按左右（A / D、左摇杆横向）
            NoVerticalInput,     // 没按前后（W / S、左摇杆纵向）
            NoMoveInput,         // 左右、前后都没按
        }

        // ---------------- 参数 ----------------

        [Tooltip("转到哪个方向的身后：Velocity 是移动方向，Facing 是朝向（坦克倒车时还是转到车身后面），FaceDirection 是模式要求的朝向（滑索沿线、单杠垂直于杠）")]
        [SerializeField] private Target target = Target.Velocity;

        [Tooltip("移动输入满足这个条件时才回正：Any 不看输入；NoHorizontalInput 没按左右；NoVerticalInput 没按前后；NoMoveInput 都没按")]
        [SerializeField] private InputCondition inputCondition = InputCondition.Any;

        [Tooltip("多久没转视角（秒）以后开始回正")]
        [SerializeField] private float delay = 1.5f;

        [Tooltip("回正的平滑时间（秒）")]
        [SerializeField] private float time = 1f;

        [Tooltip("水平速度超过这个值（米/秒）才回正。target 是 FaceDirection 时不看")]
        [SerializeField] private float minSpeed = 0.5f;

        [Tooltip("目标方向和镜头朝向的夹角超过这个值（度）就不回正（角色朝着镜头跑）")]
        [SerializeField] private float maxAngle = 120f;

        // ---------------- 对外（属性、事件） ----------------

        public override CameraStage Stage => CameraStage.Orbit;

        // ---------------- 对外的方法 ----------------

        public override void Process(CameraDirector director, ref CameraPose pose)
        {
            // 多久没转视角由处理输入的模块算、调度者跨帧存着，切换 Rig 不会清零或过期
            if (pose.LookIdleTime < delay || director.Mover == null)
                return;

            if (!InputAllows(director.ReadInput().Move))
                return;

            Vector3 direction = TargetDirection(director.Mover.State);
            if (VectorMath.IsNearlyZero(direction))
                return;
            float targetYaw = VectorMath.Yaw(direction);
            float delta = Mathf.DeltaAngle(pose.Yaw, targetYaw);
            if (Mathf.Abs(delta) > maxAngle)
                return;
            pose.Yaw += delta * Smoothing.ExpFactor(time, director.DeltaTime);
        }

        // ---------------- 内部 ----------------

        // 要转到哪个方向的身后（水平），现在不用回正是 0
        private Vector3 TargetDirection(IMoverStateView state)
        {
            if (target == Target.FaceDirection)
                return state.FaceDirection;
            Vector3 horizontal = VectorMath.Horizontal(state.Velocity);
            if (horizontal.magnitude < minSpeed)
                return Vector3.zero;
            return target == Target.Facing ? VectorMath.Horizontal(state.Facing) : horizontal;
        }

        // 移动输入满不满足 inputCondition（不运行、调试菜单开着时输入源给空输入，当成没按）
        private bool InputAllows(Vector2 move)
        {
            if (inputCondition == InputCondition.Any)
                return true;
            bool horizontal = move.x != 0f;
            bool vertical = move.y != 0f;
            switch (inputCondition)
            {
                case InputCondition.NoHorizontalInput: return !horizontal;
                case InputCondition.NoVerticalInput: return !vertical;
                default: return !horizontal && !vertical;
            }
        }
    }
}
