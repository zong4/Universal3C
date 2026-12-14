using Universal3C.Algorithms;
using UnityEngine;

namespace Universal3C.Controller
{
    /// <summary>
    /// 载具的相对镜头操控：WASD 按镜头给目标方向（读 Input.Move），车身转过去再开。
    /// - 目标在身后（和车头的夹角超过 90°）就倒车：车尾对准目标，不掉头。
    ///   每帧只看这一条线，不记上一帧（没有迟滞）：分界线两边车身转动都把夹角推离 90°，不会自己来回翻
    /// - 油门 = 推的量 × cos(夹角)：没对准时先原地转，越准开得越快，转过去的途中不会横着冲出去。
    ///   要对准的方向和车头（或车尾）的夹角不超过 90°，cos 不会是负的
    /// 惯性、贴地在基类里
    /// </summary>
    [ModeId("u3c:VehicleAimMode")]
    [DisallowMultipleComponent]
    [AddComponentMenu("Universal3C/Controller/VehicleAimMode")]
    public class VehicleAimMode : VehicleModeBase
    {
        protected override void Controls(MoverContext ctx, Vector3 facing, float dt, out float throttle, out float turn)
        {
            throttle = 0f;
            turn = 0f;
            Vector3 move = ctx.Input.Move;
            if (VectorMath.IsNearlyZero(move))
                return;
            float amount = move.magnitude;

            Vector3 wanted = move / amount;
            bool reverse = Vector3.Dot(wanted, facing) < 0f;   // 目标在身后
            Vector3 aim = reverse ? -wanted : wanted;   // 车头要对准的方向
            float angle = Vector3.SignedAngle(facing, aim, Vector3.up);   // 正数往右转，最多 90°
            float maxTurn = TurnSpeed * dt;
            turn = Mathf.Clamp(angle, -maxTurn, maxTurn);
            throttle = amount * Mathf.Cos(angle * Mathf.Deg2Rad) * (reverse ? -1f : 1f);
        }
    }
}
