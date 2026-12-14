using UnityEngine;

namespace Universal3C.Controller
{
    /// <summary>
    /// 载具的直接操控（坦克式）：W / S 是油门，A / D 转车身，不按 W / S 时原地转（读 Input.RawMove，不看镜头）。
    /// 倒车（按着 S）时转向反不反过来由 invertTurnWhenReversing 决定：打开时像倒车那样，按 D 车尾往右甩（车头往左转）；关掉时按 D 车头总是往右转。
    /// 判断用的是按键（S），不是车实际往哪走。
    /// 惯性、贴地在基类里
    /// </summary>
    [ModeId("u3c:VehicleMode")]
    [DisallowMultipleComponent]
    [AddComponentMenu("Universal3C/Controller/VehicleMode")]
    public class VehicleMode : VehicleModeBase
    {
        [Tooltip("倒车（按着 S）时转向反过来：打开时按 D 车尾往右甩，像开车倒车；关掉时按 D 车头总是往右转")]
        [SerializeField] private bool invertTurnWhenReversing = true;

        protected override void Controls(MoverContext ctx, Vector3 facing, float dt, out float throttle, out float turn)
        {
            Vector2 raw = ctx.Input.RawMove;
            throttle = raw.y;
            float direction = invertTurnWhenReversing && raw.y < 0f ? -1f : 1f;
            turn = raw.x * direction * TurnSpeed * dt;
        }
    }
}
