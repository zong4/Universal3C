using UnityEngine;

namespace Universal3C.Cameras
{
    /// <summary>跟随点：目标脚底往上 height 米。镜头围着这个点转、看着它</summary>
    [AddComponentMenu("Universal3C/Cameras/1 PivotStage/TargetPivot")]
    public class TargetPivot : CameraModule
    {
        [Tooltip("跟随点：目标脚底往上多高（米）")]
        [SerializeField] private float height = 1.2f;

        public override CameraStage Stage => CameraStage.Pivot;

        public override void Process(CameraDirector director, ref CameraPose pose)
        {
            pose.Pivot = director.Target.position + Vector3.up * height;
        }
    }
}
