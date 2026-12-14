using UnityEngine;

namespace Universal3C.Cameras
{
    /// <summary>
    /// 滚轮缩放：滚一格距离乘 (1 ± step)，限制在 min～max 倍。输入从调度者拿。
    /// 倍数在姿态里跨帧保留、所有 Rig 共用，这里不存：切换 Rig 时倍数不变；
    /// 过渡中好几个 Rig 都会执行，各自从同一个倍数算起，只有当前 Rig 的结果留下，滚一格不会算两次。
    /// 不滚的时候只按自己的范围用、不改共用的倍数：范围不同的 Rig 之间切换，旧 Rig 的距离不会突变，切回去还是原来的倍数
    /// </summary>
    [AddComponentMenu("Universal3C/Cameras/3 FramingStage/ScrollZoom")]
    public class ScrollZoom : OptionalCameraModule
    {
        [Tooltip("滚一格距离变化多少（比例）")]
        [SerializeField] private float step = 0.1f;

        [Tooltip("最小 / 最大倍数")]
        [SerializeField] private float min = 0.4f;
        [SerializeField] private float max = 2.5f;

        public override CameraStage Stage => CameraStage.Framing;

        public override void Process(CameraDirector director, ref CameraPose pose)
        {
            float zoom = Mathf.Clamp(pose.Zoom, min, max);
            float scroll = director.ReadInput().Zoom;
            if (scroll != 0f)
            {
                zoom = Mathf.Clamp(zoom * Mathf.Pow(1f - step, scroll), min, max);
                pose.Zoom = zoom;
            }
            pose.Distance *= zoom;
        }
    }
}
