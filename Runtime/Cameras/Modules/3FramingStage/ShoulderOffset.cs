using UnityEngine;

namespace Universal3C.Cameras
{
    /// <summary>肩部偏移：看的点在镜头空间里往右（x）、往上（y）偏，角色在画面里偏一侧，前方视野更开阔</summary>
    [AddComponentMenu("Universal3C/Cameras/3 FramingStage/ShoulderOffset")]
    public class ShoulderOffset : OptionalCameraModule
    {
        [Tooltip("偏移（米，镜头空间：x 右、y 上）")]
        [SerializeField] private Vector2 offset = new Vector2(0.5f, 0f);

        public override CameraStage Stage => CameraStage.Framing;

        public override void Process(CameraDirector director, ref CameraPose pose)
        {
            pose.Offset += new Vector3(offset.x, offset.y, 0f);
        }
    }
}
