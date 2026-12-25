using Universal3C.Algorithms;
using UnityEngine;

namespace Universal3C.Controller
{
    /// <summary>
    /// 碰撞工具的支撑：角色被什么托住。
    ///
    /// 支撑只有一种：一个法线。
    /// - 碰到一个面：就是这个面的法线
    /// - 被两个面夹住（ditch：V 形沟、陡坡靠墙，参考 UE PhysFalling 的 bDitch）：两个面交线算出来的 DitchNormal
    /// 能不能站也只有一个判断：IsWalkable(支撑法线, slopeLimit)。DitchNormal 和竖直方向的夹角正好等于交线和水平面的夹角，
    /// 所以"交线够不够平"和"面够不够平"是同一个判断。
    ///
    /// 找支撑都是扫描 + 滑动，每次碰到东西都记一下支撑（UpdateSupport）：
    /// - 在空中：本来每帧就在往下滑，滑完报告被什么托住，落地判断用它
    /// - 在地面上：水平走完以后往下"找支撑"：往下滑，最多往下 distance（竖直深度），碰到能站的支撑就停在那里
    /// 找地面、贴地、V 形沟都是这一套，没有别的特殊处理
    /// </summary>
    public partial class MoverCollision
    {
        // ---------------- 类型和常量 ----------------

        // 找支撑时比 distance 多扫的距离（米）：扫描本身已经多扫一个 skinWidth（悬着的间隙），这里只容忍浮点误差，1 毫米
        private const float SupportReachMargin = 0.001f;

        // 判断两个面能不能把角色夹住时，法线的 y 在 ±它以内都当成竖直的墙（浮点误差可能让竖直的墙算出 -0.0001）
        private const float VerticalWallTolerance = 0.01f;

        /// <summary>同一次贴地检查的起点和三组向下扫描结果。距离从原始球心算起，未命中时 collider 为空</summary>
        public struct SupportSweeps
        {
            /// <summary>贴地前的前后球心</summary>
            public Vector3 Front, Rear;
            /// <summary>整胶囊和两端球各自的扫描距离，包含碰撞间隙</summary>
            public float Reach, EndReach;
            /// <summary>整胶囊第一次竖直扫描和两端球的命中，沿陡面滑动或调整姿态后不覆盖</summary>
            public RaycastHit WholeHit, FrontHit, RearHit;
            /// <summary>两端给出的俯仰是否可用。为假时保持上一次姿态</summary>
            public bool PitchApplied;
            /// <summary>贴住地面要往下降多少，和最多允许降多少（不限时是正无穷）。超过就离地</summary>
            public float Drop, MaxDrop;

            /// <summary>前球命中时的球心</summary>
            public readonly Vector3 FrontCenter => Front + Vector3.down * FrontHit.distance;

            /// <summary>后球命中时的球心</summary>
            public readonly Vector3 RearCenter => Rear + Vector3.down * RearHit.distance;
        }

        // ---------------- 对外的方法 ----------------

        // 先按原姿态贴地，再按前后球对齐俯仰。贴住要降得比 maxDrop 还多就不贴，位置和俯仰都留在贴地之前，当成离地
        internal bool FindVehicleSupport(ref Vector3 position, Vector3 facing, ref float slope, float distance,
            float slopeLimit, float maxDrop, bool reversing, out Vector3 supportNormal, out SupportSweeps sweeps)
        {
            bool canPitch = _capsule.direction == 2 && _capsule.height > 2f * _capsule.radius;
            if (!canPitch)
                slope = 0f;
            Vector3 startPosition = position;
            float startSlope = slope;

            sweeps = new SupportSweeps { MaxDrop = maxDrop };
            Quaternion rotation = RotationFor(facing + Vector3.up * slope);
            GetCapsulePoints(position, rotation, out sweeps.Rear, out sweeps.Front);
            bool grounded = FindSupport(ref position, rotation, distance, slopeLimit, out supportNormal, out sweeps.WholeHit);
            sweeps.Drop = startPosition.y - position.y;
            if (canPitch)
                AlignPitch(ref position, facing, ref slope, rotation, distance, slopeLimit, grounded, ref supportNormal, ref sweeps);
            if (!grounded)
                return false;

            // 过坡顶时胶囊按旧姿态几乎一直碰得到坡面，车是被俯仰拉下去的，所以俯仰带来的下降也要算。
            // 只算把行进方向的前端往下压的：上坡脚车头抬起时中心也会降，算进去会误离地
            if (reversing ? slope > startSlope : slope < startSlope)
                sweeps.Drop = Mathf.Max(sweeps.Drop, startPosition.y - position.y);
            if (sweeps.Drop <= maxDrop)
                return true;

            position = startPosition;
            slope = startSlope;
            supportNormal = Vector3.up;
            sweeps.PitchApplied = false;
            return false;
        }

        /// <summary>法线和竖直方向的夹角不超过 slopeLimit，就是能站的支撑。法线是 0（没有支撑）时不能站</summary>
        public static bool IsWalkable(Vector3 normal, float slopeLimit) =>
            normal != Vector3.zero && Vector3.Angle(normal, Vector3.up) <= slopeLimit;

        /// <summary>
        /// 棱角上能站住的高度：r(1 − cos slopeLimit)。胶囊底部碰到棱角时，接触法线从棱角指向胶囊轴上最近的点，
        /// 棱角比脚底高 h 时法线和竖直的夹角 φ 满足 h = r(1 − cos φ)。h 不超过这个值，法线就算能站：
        /// 这么高的坎不用迈台阶也能走上去；跳跃时差这么多也能站上平台；站在平台边缘时最多比平台面低这么多
        /// </summary>
        public static float MaxWalkableEdgeHeight(float radius, float slopeLimit) =>
            radius * (1f - Mathf.Cos(slopeLimit * Mathf.Deg2Rad));

        /// <summary>
        /// 往下找支撑：从 position 往下滑，最多往下 distance 米（竖直深度，不算 skinWidth 的间隙），碰到能站的支撑（一个能站的面，
        /// 或者被两个面夹住、交线够平）就停在那里，把位置换过去，返回 true；滑完都没被托住，位置不动，返回 false。
        /// supportNormal 是支撑的法线（地面模式当地面法线用），没找到时朝上。
        /// - 平地、斜坡：往下第一下就碰到能站的面，停住（就是贴地）
        /// - 坡脚：先碰到陡坡，沿陡坡滑一点碰到平地，停住
        /// - V 形沟（包括窄沟、倾斜的沟）：滑进去被两个面夹住就停住。一被夹住就停，不会顺着倾斜的沟往下溜
        /// - 走出台阶边：先碰到棱角，绕着棱角往外、往下滑，落到下面一级上（不比 distance 深才算）
        /// 走的是扫描过的路，不会穿模。只往下找，不会往上抬（离地面比 skinWidth 近时就留在原地）
        /// </summary>
        public bool FindSupport(ref Vector3 position, float distance, float slopeLimit, out Vector3 supportNormal, Vector3 facing = default) =>
            FindSupport(ref position, RotationFor(facing), distance, slopeLimit, out supportNormal, out _);

        private bool FindSupport(ref Vector3 position, Quaternion rotation, float distance, float slopeLimit,
            out Vector3 supportNormal, out RaycastHit firstHit)
        {
            // 多扫一点浮点余量。
            // 斜坡上的竖直间隙是 skinWidth / cos(坡度)（45° 时约 1.4 倍），比 distance + skinWidth 小，不用另外补
            Vector3 probe = position;
            supportNormal = SlideDown(ref probe, rotation, distance + SupportReachMargin, slopeLimit, out firstHit);
            if (!IsWalkable(supportNormal, slopeLimit))
            {
                supportNormal = Vector3.up;
                return false;
            }
            position = probe;
            return true;
        }

        /// <summary>
        /// 被夹在交线上时当成支撑的法线：在竖直平面里和交线垂直、朝上。
        /// 相当于一个包含交线、左右方向水平的斜面，倾斜的角度就是交线的倾斜；交线水平时就是 (0, 1, 0)
        /// </summary>
        public static Vector3 DitchNormal(Vector3 crease)
        {
            Vector3 side = Vector3.Cross(Vector3.up, crease);   // 水平的、垂直于交线的方向
            if (side.sqrMagnitude < Tolerance.ParallelSqr)
                return Vector3.zero;   // 交线是竖直的：两个面没有把角色托住（比如两面竖直的墙），不算支撑
            Vector3 n = Vector3.Cross(crease, side).normalized;
            return n.y < 0f ? -n : n;
        }

        // ---------------- 内部 ----------------

        // 按两球命中时的球心高差定俯仰，再用完整胶囊定高度。缺少任一端支撑、太陡或会撞到东西时，保留贴地的结果和原来的俯仰
        private void AlignPitch(ref Vector3 position, Vector3 facing, ref float slope, Quaternion rotation, float distance,
            float slopeLimit, bool grounded, ref Vector3 supportNormal, ref SupportSweeps sweeps)
        {
            // 一端刚够到坡时，另一端还差原来的高度差和坡面落差。只延长测角用的球扫，不延长贴地距离
            Vector3 span = sweeps.Front - sweeps.Rear;
            float run = VectorMath.Horizontal(span).magnitude;
            float limit = slopeLimit * Mathf.Deg2Rad;
            float maxRise = run * Mathf.Tan(limit);
            sweeps.Reach = distance + SupportReachMargin + SkinWidth;
            sweeps.EndReach = grounded ? Mathf.Max(sweeps.Reach,
                sweeps.WholeHit.distance + Mathf.Abs(span.y) + maxRise + SupportReachMargin) : sweeps.Reach;
            sweeps.FrontHit = SweepEndDown(sweeps.Front, sweeps.EndReach);
            sweeps.RearHit = SweepEndDown(sweeps.Rear, sweeps.EndReach);
            if (!grounded || !IsWalkable(sweeps.WholeHit.normal, slopeLimit) || run < Tolerance.Length ||
                !IsWalkable(sweeps.FrontHit.normal, slopeLimit) || !IsWalkable(sweeps.RearHit.normal, slopeLimit))
                return;

            // 用命中后的绝对球心高差，起点已经有俯仰。两级平台相差太远时不把它们连成陡坡
            float rise = span.y + (sweeps.RearHit.distance - sweeps.FrontHit.distance);
            if (Mathf.Abs(rise) > maxRise + SupportReachMargin)
                return;

            // 平地或匀坡上，第一次扫描已经是最终姿态。间隙偏小时仍需修正高度
            if (Mathf.Abs(rise - span.y) < Tolerance.Length && sweeps.WholeHit.distance >= SkinWidth - Tolerance.Length)
            {
                sweeps.PitchApplied = true;
                return;
            }
            float targetSlope = Mathf.Clamp(rise, -maxRise, maxRise) / run;
            Quaternion target = RotationFor(facing + Vector3.up * targetSlope);
            Vector3 newSpan = target * Vector3.forward * (_capsule.height - 2f * _capsule.radius);
            float lift = (newSpan - span).magnitude * 0.5f / Mathf.Cos(limit);
            sweeps.PitchApplied = TryAlignToGround(ref position, rotation, target, lift, slopeLimit, ref supportNormal);
            if (sweeps.PitchApplied)
                slope = targetSlope;
        }

        // 坡顶可能托住胶囊中段。按端点位移能引起的最大高度变化上下复查，避免起点陷地，
        // 也不再向下找一整段贴地距离。通过碰撞检查后才一起更新位置和支撑
        private bool TryAlignToGround(ref Vector3 position, Quaternion rotation, Quaternion target, float lift,
            float slopeLimit, ref Vector3 supportNormal)
        {
            if (!CastCapsule(position + Vector3.up * lift, target, Vector3.down,
                    2f * lift + SkinWidth + SupportReachMargin, out RaycastHit hit) || !IsWalkable(hit.normal, slopeLimit))
                return false;
            Vector3 corrected = position + Vector3.up * (lift + SkinWidth - hit.distance);
            if (!CanChangePose(position, rotation, corrected, target))
                return false;

            position = corrected;
            supportNormal = hit.normal;
            return true;
        }

        // 与胶囊扫描一样先回退，再把命中距离换回原起点
        private RaycastHit SweepEndDown(Vector3 center, float reach)
        {
            float back = SkinWidth;
            if (!Trace.Sphere(center + Vector3.up * back, _capsule.radius, Vector3.down, reach + back,
                    collisionMask, SelfFilter, out RaycastHit hit))
                return default;
            hit.distance -= back;
            return hit;
        }

        // 找支撑专用的往下滑（不用通用的扫描 + 滑动）：预算是竖直深度 depth，不是路程。
        // 通用的那个预算是路程，碰到站不上去的面（比如走出台阶边时下半球碰到棱角）把剩下的位移投影到面上，
        // 竖直只剩 sin²φ，路程用完还没碰到下面一级（贴地距离比台阶高一点也走不下去）。这里：
        // - 每次沿当前方向扫"把剩下的深度正好用完"那么长（深度 / 方向往下的比例），所以往下永远不会超过 depth
        // - 碰到能站的支撑（一个能站的面，或者和上一个面夹住、交线够平）就停
        // - 站不住的面：沿它往下最陡的方向接着滑（ProjectOnPlane(down, n)，只往下、不会往上，不用防推高）；
        //   这个方向又钻进上一个面（被两个面夹住、交线站不住）就沿交线往下
        // 返回支撑法线（没碰到能站的就是最朝上的那个，或者 0），position 停在最后的位置（找不到时调用的人不用它）
        private Vector3 SlideDown(ref Vector3 position, Quaternion rotation, float depth, float slopeLimit, out RaycastHit firstHit)
        {
            firstHit = default;
            Vector3 support = Vector3.zero;
            Vector3 prevRaw = Vector3.zero;
            Vector3 dir = Vector3.down;
            float depthLeft = depth;

            for (int i = 0; i < maxSlides; i++)
            {
                float downRate = -dir.y;   // 沿 dir 走 1 米往下多少
                if (depthLeft < Tolerance.Length || downRate < Tolerance.Parallel)
                    break;
                if (!SweepAndAdvance(ref position, rotation, dir, depthLeft / downRate, out float travel, out RaycastHit hit))
                    break;   // 深度用完都没碰到东西
                if (i == 0)
                    firstHit = hit;
                depthLeft -= travel * downRate;

                Vector3 raw = hit.normal;
                UpdateSupport(ref support, raw, prevRaw);
                if (IsWalkable(support, slopeLimit))
                    break;

                // 站不住：沿这个面往下最陡的方向；又钻进上一个面就沿两个面的交线往下
                Vector3 next = Vector3.ProjectOnPlane(Vector3.down, raw);
                if (TryCrease(prevRaw, raw, next, out Vector3 line))
                    next = line.y > 0f ? -line : line;
                prevRaw = raw;
                if (VectorMath.IsNearlyZero(next))
                    break;
                dir = next.normalized;
            }
            return support;
        }

        // 这次碰到的面（raw，没压平的法线）和上一次碰到的面（prevRaw），算出支撑，和已经记下的比，留更朝上的那个。
        // 两个面夹住时多一个候选：交线算的法线。最朝上的就是最能托住角色的
        private static void UpdateSupport(ref Vector3 support, Vector3 raw, Vector3 prevRaw)
        {
            Consider(ref support, raw);
            if (prevRaw != Vector3.zero && IsDitchPair(prevRaw, raw))
            {
                Vector3 crease = Vector3.Cross(prevRaw, raw);
                if (crease.sqrMagnitude > Tolerance.ParallelSqr)
                    Consider(ref support, DitchNormal(crease.normalized));
            }
        }

        private static void Consider(ref Vector3 support, Vector3 candidate)
        {
            if (candidate != Vector3.zero && (support == Vector3.zero || candidate.y > support.y))
                support = candidate;
        }

        // ditch 的两个面：都不朝下（允许竖直的墙）、至少一个朝上、水平分量方向相反（第二个面把角色往回推）。
        // UE 用两个法线完整的点积 < 0、要求两个面都朝上；这里张得很开但站不住的 V 形（43°）、陡坡靠墙也算
        private static bool IsDitchPair(Vector3 a, Vector3 b)
        {
            const float tol = VerticalWallTolerance;
            if (a.y < -tol || b.y < -tol || Mathf.Max(a.y, b.y) <= tol)
                return false;
            return a.x * b.x + a.z * b.z < 0f;
        }
    }
}
