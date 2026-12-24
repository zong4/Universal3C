using Universal3C.Algorithms;
using UnityEngine;

namespace Universal3C.Controller
{
    /// <summary>
    /// 碰撞工具的迈台阶（参考 UE 的 StepUp）：地面上滑动时碰到站不上去的面，先试着迈上去，迈不上去再照常沿着滑
    /// </summary>
    public partial class MoverCollision
    {
        // 迈上去以后胶囊轴离棱角的水平距离，比"接触法线刚好能站"的距离再近这么多（米）：留一点余量，落脚时法线稳稳算能站
        private const float StepEdgeMargin = 0.01f;

        // 走的方向和台阶边的垂直方向夹角超过它（度）就不迈：越斜要往前走越远（1 / cos 倍），75° 时约 4 倍，再斜就当成顺着边走
        private const float MaxStepApproachAngle = 75f;

        // 试着迈上碰到的台阶：往上抬 → 往前走 → 往下找支撑。成功就把 position 换成台阶上的位置，返回 true；
        // 任何一步不行就不动 position，返回 false（调用的人照常沿着这个面滑）：
        // 1. 碰撞点比脚底（胶囊底部）高出 stepHeight 以上：是墙，不试
        // 2. 往上扫 stepHeight（头顶碰到东西就只抬到那里），要抬过碰撞点
        // 3. 在抬高的位置往前扫，不滑：走不完就失败（前面还是墙）。
        //    走多远：这一帧剩下的水平位移，和"走到落脚时接触法线能站"的距离，取大的。
        //    胶囊站在棱角上时，接触法线从棱角指向胶囊轴上最近的点，水平距离超过 r·sin(slopeLimit) 法线就太斜，
        //    往下找支撑会从棱角上滑回去。这个距离垂直于台阶边量，斜着走按夹角折算成沿走的方向要走多远；
        //    夹角超过 MaxStepApproachAngle（几乎顺着边走）不迈。代价是迈上去的那一帧可能比这一帧的位移多走几厘米（斜着走更多）。
        //    假设台阶边就在碰撞点的水平位置：立面竖直、或者碰在棱角上时成立；立面是斜的（比 slopeLimit 陡但不竖直）、
        //    又比半径高时，真正的棱角更靠前，算出来偏少，可能迈不上去
        // 4. 往下找支撑（FindSupport），最多回落刚才抬高的量：要找到能站的支撑，而且比原来高、升高不超过 stepHeight
        //    （找不到能站的就失败：台阶顶是陡坡、下面是空的。UE 下面空着也让迈，然后掉下去，这里保守一点）
        private bool TryStepUp(ref Vector3 position, Quaternion rotation, Vector3 remaining, RaycastHit hit, SlideRules rules)
        {
            float stepHeight = rules.StepHeight;
            float hitHeight = hit.point.y - position.y;   // 碰撞点比胶囊底部高多少
            if (hitHeight > stepHeight)
                return false;

            Vector3 dir = VectorMath.HorizontalDirection(remaining);
            // 往台阶里的方向：碰撞法线的水平分量反过来，垂直于台阶边（立面的法线、或者碰在棱角上时棱角指向球心的方向，水平部分都垂直于边）
            Vector3 into = -VectorMath.HorizontalDirection(hit.normal);
            float approachCos = Vector3.Dot(dir, into);   // 走的方向和台阶边的垂直方向夹角的 cos：正对是 1，越斜越小
            if (dir == Vector3.zero || into == Vector3.zero || approachCos <= 0f)
                return false;   // 没有往这个面里走（比如只是贴着它往下）
            if (approachCos < Mathf.Cos(MaxStepApproachAngle * Mathf.Deg2Rad))
                return false;   // 几乎顺着台阶边走：要往前走很远才迈得上去，不迈，照常沿边滑

            // 往前要走多远：胶囊轴到台阶边的垂直距离要缩到 r·sin(slopeLimit) 以内（见上面第 3 条），
            // 沿 dir 走 s，垂直距离缩短 s·approachCos，所以斜着走要多走 1 / approachCos 倍
            // 横放时从靠台阶的那一端量，竖直时两端的水平距离相等
            GetCapsulePoints(position, rotation, out Vector3 p0, out Vector3 p1);
            float toEdge = Mathf.Min(Vector3.Dot(hit.point - p0, into), Vector3.Dot(hit.point - p1, into));
            float edgeReach = (toEdge - _capsule.radius * Mathf.Sin(rules.SlopeLimit * Mathf.Deg2Rad) + StepEdgeMargin) / approachCos;
            float forward = Mathf.Max(VectorMath.Horizontal(remaining).magnitude, edgeReach);

            // 往上
            Vector3 p = position;
            float up = stepHeight;
            if (CastCapsule(p, rotation, Vector3.up, up + SkinWidth, out RaycastHit ceiling))
                up = Mathf.Max(0f, ceiling.distance - SkinWidth);
            if (up <= hitHeight)
                return false;   // 头顶太低，抬不过碰撞点
            p += Vector3.up * up;

            // 往前（不滑）
            if (CastCapsule(p, rotation, dir, forward + SkinWidth, out RaycastHit front) && front.distance - SkinWidth < forward)
                return false;
            p += dir * forward;

            // 往下找支撑
            if (!FindSupport(ref p, rotation, up, rules.SlopeLimit, out _, out _))
                return false;
            float rise = p.y - position.y;
            if (rise <= Tolerance.Length || rise > stepHeight)
                return false;

            position = p;
            return true;
        }
    }
}
