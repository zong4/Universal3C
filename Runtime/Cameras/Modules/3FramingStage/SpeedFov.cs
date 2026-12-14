using Universal3C.Algorithms;
using UnityEngine;

namespace Universal3C.Cameras
{
    /// <summary>
    /// 视野角随速度变大：水平速度在一个区间里时加视野角，平滑过渡。有速度感。读的是实际速度。
    /// 刚切进来时直接取当前速度对应的值（不从 0 开始加）：带着速度切换 Rig，视野不会先缩一下再变大，和上一个 Rig 的差别由过渡接上
    /// </summary>
    [AddComponentMenu("Universal3C/Cameras/3 FramingStage/SpeedFov")]
    public class SpeedFov : OptionalCameraModule
    {
        [Tooltip("从这个水平速度（米/秒）开始加")]
        [SerializeField] private float startSpeed = 4f;

        [Tooltip("到这个速度（米/秒）加满")]
        [SerializeField] private float fullSpeed = 7f;

        [Tooltip("最多加多少度")]
        [SerializeField] private float extraFov = 8f;

        [Tooltip("平滑时间（秒）")]
        [SerializeField] private float time = 0.3f;

        public override CameraStage Stage => CameraStage.Framing;

        private float _extra;
        private bool _hasExtra;

        public override void Process(CameraDirector director, ref CameraPose pose)
        {
            float speed = 0f;
            if (director.Mover != null)
                speed = VectorMath.Horizontal(director.Mover.State.Velocity).magnitude;
            float wanted = extraFov * Mathf.Clamp01(Mathf.InverseLerp(startSpeed, fullSpeed, speed));
            _extra = _hasExtra ? Smoothing.Exp(_extra, wanted, time, director.DeltaTime) : wanted;
            _hasExtra = true;
            pose.FieldOfView += _extra;
        }

        public override void ResetState() => _hasExtra = false;
    }
}
