using Universal3C.Algorithms;
using UnityEngine;

namespace Universal3C.Cameras
{
    /// <summary>
    /// 跟随延迟：跟随点不死盯目标，平滑地追上去。水平和竖直分开：竖直慢一些，跳跃、上下台阶时画面不跟着颠。
    /// 在基础跟随点之后执行。和帧率无关的指数逼近：平滑时间 t 秒后，差距剩 1/e（约 37%）。
    /// 离得太远（比如传送）直接到位
    /// </summary>
    [AddComponentMenu("Universal3C/Cameras/1 PivotStage/PivotLag")]
    public class PivotLag : OptionalCameraModule
    {
        [Tooltip("水平方向的平滑时间（秒）。0 是不延迟")]
        [SerializeField] private float horizontalTime = 0.05f;

        [Tooltip("竖直方向的平滑时间（秒）。比水平长，跳跃时镜头不跟着上下颠")]
        [SerializeField] private float verticalTime = 0.25f;

        [Tooltip("和目标差这么远（米）就直接到位，不平滑（比如传送）")]
        [SerializeField] private float snapDistance = 5f;

        public override CameraStage Stage => CameraStage.Pivot;

        private Vector3 _current;
        private bool _hasCurrent;

        public override void Process(CameraDirector director, ref CameraPose pose)
        {
            Vector3 wanted = pose.Pivot;
            if (!_hasCurrent || Vector3.Distance(_current, wanted) > snapDistance)
            {
                _current = wanted;
                _hasCurrent = true;
            }
            float dt = director.DeltaTime;
            float h = Smoothing.ExpFactor(horizontalTime, dt);
            float v = Smoothing.ExpFactor(verticalTime, dt);
            _current = new Vector3(
                Mathf.Lerp(_current.x, wanted.x, h),
                Mathf.Lerp(_current.y, wanted.y, v),
                Mathf.Lerp(_current.z, wanted.z, h));
            pose.Pivot = _current;
        }

        public override void ResetState() => _hasCurrent = false;
    }
}
