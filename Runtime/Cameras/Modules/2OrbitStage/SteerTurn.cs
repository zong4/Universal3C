using Universal3C.Algorithms;
using UnityEngine;

namespace Universal3C.Cameras
{
    /// <summary>
    /// 按住左右（A / D、左摇杆横向；读的是移动收到的同一份输入）时，镜头往那边转（改 yaw）。
    /// 比如载具按左右原地转车身时镜头也跟着往那边转，不用再拿鼠标追。和车身转了多少无关，只看按键。
    /// 转速跟移动速度反着来：停着时 speed，水平速度到 fullSpeed 时 movingSpeed，中间线性插值（开起来时镜头不用转那么快）。
    /// 在同阶段处理视角输入的基础模块之后执行，和鼠标、右摇杆叠加。输入源给空输入时不转
    /// </summary>
    [AddComponentMenu("Universal3C/Cameras/2 OrbitStage/SteerTurn")]
    public class SteerTurn : OptionalCameraModule
    {
        [Tooltip("停着时按满左右，镜头的转速（度/秒），往按的方向转")]
        [SerializeField] private float speed = 30f;

        [Tooltip("水平速度到 fullSpeed 时的转速（度/秒）。比 speed 小：开起来时镜头转得慢一些；0 是开起来时不转")]
        [SerializeField] private float movingSpeed = 10f;

        [Tooltip("水平速度到这个值（米/秒）就用 movingSpeed，再快也一样")]
        [SerializeField, Min(0.01f)] private float fullSpeed = 4f;

        public override CameraStage Stage => CameraStage.Orbit;

        public override void Process(CameraDirector director, ref CameraPose pose)
        {
            Vector2 move = director.ReadInput().Move;
            if (move.x == 0f)
                return;
            float moving = director.Mover != null ? VectorMath.Horizontal(director.Mover.State.Velocity).magnitude : 0f;
            float turnSpeed = Mathf.Lerp(speed, movingSpeed, moving / fullSpeed);   // Lerp 会把比例限制在 0～1
            pose.Yaw += move.x * turnSpeed * director.DeltaTime;
        }
    }
}
