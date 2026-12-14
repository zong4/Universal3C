using Universal3C.Algorithms;
using UnityEngine;

namespace Universal3C.Cameras
{
    /// <summary>
    /// 限制左右能看的范围：镜头离模式要求的朝向（比如滑索是线的方向）左右最多 maxAngle 度。没要求朝向时不限。
    /// 一开始就在范围外（背对着挂上去）不会跳进来：只拦住转得更远，往回转不拦，自动回正能把它慢慢转进来
    /// </summary>
    [AddComponentMenu("Universal3C/Cameras/2 OrbitStage/YawLimit")]
    public class YawLimit : OptionalCameraModule
    {
        [Tooltip("左右各能转多少（度）")]
        [SerializeField, Range(0f, 180f)] private float maxAngle = 60f;

        public override CameraStage Stage => CameraStage.Orbit;

        public override void Process(CameraDirector director, ref CameraPose pose)
        {
            if (director.Mover == null)
                return;
            Vector3 direction = director.Mover.State.FaceDirection;
            if (VectorMath.IsNearlyZero(direction))
                return;
            float center = VectorMath.Yaw(direction);
            float before = Mathf.DeltaAngle(center, director.Yaw);
            float now = Mathf.DeltaAngle(center, pose.Yaw);
            float limit = Mathf.Max(maxAngle, Mathf.Abs(before));   // 在范围外时，最远就是上一帧的位置
            pose.Yaw += Mathf.Clamp(now, -limit, limit) - now;
        }
    }
}
