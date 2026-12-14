using UnityEngine;

namespace Universal3C.Cameras
{
    /// <summary>
    /// 这个 Rig 的碰撞参数：挂在 Rig 上，覆盖全局碰撞模块的默认参数。
    /// 只写参数，真正的碰撞还是在调度者上、混合之后做；切换 Rig 时参数跟着混合。
    /// 不挂（或者关掉）就用默认参数
    /// </summary>
    [AddComponentMenu("Universal3C/Cameras/4 CollisionStage/CollisionSettings")]
    public class CollisionSettings : OptionalCameraModule
    {
        [Tooltip("这个 Rig 的碰撞参数，覆盖 Director 上 CameraCollision 的默认参数")]
        [SerializeField] private CollisionParams parameters = CollisionParams.Default;

        public override CameraStage Stage => CameraStage.Framing;

        public override void Process(CameraDirector director, ref CameraPose pose)
        {
            pose.Collision = parameters;
        }
    }
}
