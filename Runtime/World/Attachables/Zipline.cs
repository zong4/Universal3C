using UnityEngine;

namespace Universal3C.World
{
    /// <summary>
    /// 一条滑索：单向，从起点滑向终点，滑过终点就离开。线两边要留出空间，滑的时候不做碰撞
    /// </summary>
    [AddComponentMenu("Universal3C/World/Attachables/Zipline")]
    public class Zipline : AttachLine
    {
        protected override void OnDrawGizmos()
        {
            base.OnDrawGizmos();
            if (IsValid)
                Gizmos.DrawSphere(EndPoint, 0.1f);   // 实心的是终点
        }
    }
}
