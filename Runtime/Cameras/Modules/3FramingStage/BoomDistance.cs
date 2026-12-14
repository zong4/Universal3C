using UnityEngine;

namespace Universal3C.Cameras
{
    /// <summary>吊臂长度：镜头离看的那个点多远（米）。后面的模块在它上面乘系数</summary>
    [AddComponentMenu("Universal3C/Cameras/3 FramingStage/BoomDistance")]
    public class BoomDistance : CameraModule
    {
        [Tooltip("镜头到看的那个点的距离（米）")]
        [SerializeField] private float distance = 3f;

        public override CameraStage Stage => CameraStage.Framing;

        public override void Process(CameraDirector director, ref CameraPose pose)
        {
            pose.Distance = distance;
        }
    }
}
