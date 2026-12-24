using Universal3C.Algorithms;
using UnityEngine;

namespace Universal3C.Controller
{
    /// <summary>
    /// 碰撞工具的扫描 + 滑动：两组规则（地面、空中）、交线滑动、防推高，每次碰到东西顺便记下支撑
    /// </summary>
    public partial class MoverCollision
    {
        // ---------------- 类型和常量 ----------------

        // 在空中沿交线滑时，升高不到这么多（米）不算被推高：浮点误差级别的坡度（1e-8）不该挡住水平的交线，
        // 真的往上倾斜的交线（哪怕 1°）一帧也会升 1 毫米左右，照样会被挡住
        private const float CreaseRiseTolerance = 1e-4f;

        // 一次扫描 + 滑动用哪些规则。两组预设：地面（Grounded）、空中（Airborne），
        // 以后别的移动方式要不同的组合，配一组新的就行，不用往 MoveAndSlide 里加参数
        private struct SlideRules
        {
            // 判断能不能站的坡度（FlattenUnwalkable、迈台阶时用）
            public float SlopeLimit;

            // 站不上去的面（法线和竖直的夹角 > SlopeLimit）压平成垂直于 FlattenUp 的墙
            public bool FlattenUnwalkable;

            // 压平时以哪个方向为"上"：地面法线（支撑法线），压成垂直于地面的墙
            public Vector3 FlattenUp;

            // 滑完不能比原来升得更高（防推高）
            public bool PreventBoost;

            // 碰到站不上去的面时，先试着迈上去，能迈的最大高度（米）。0 是不迈
            public float StepHeight;

            // 地面上：站不上去的面先试着迈上去，迈不上去压平成垂直于地面的墙，不防推高
            public static SlideRules Grounded(float slopeLimit, Vector3 groundNormal, float stepHeight) =>
                new SlideRules { SlopeLimit = slopeLimit, FlattenUnwalkable = true, FlattenUp = groundNormal, StepHeight = stepHeight };

            // 空中：不压平，防推高
            public static SlideRules Airborne => new SlideRules { PreventBoost = true };
        }

        // ---------------- 对外的方法 ----------------

        /// <summary>
        /// 在地面上的扫描 + 滑动（参考 UE 的 SlideAlongSurface）：碰到站不上去的面先试着迈上去（stepHeight > 0 时），
        /// 迈不上去的面（法线和竖直的夹角 > slopeLimit），
        /// 不管朝上还是朝下都压平成垂直于地面的墙（去掉沿 groundNormal 的分量），滑动后的位移还在地面所在的平面里：
        /// 朝上的（陡坡、棱角）不会把角色推离地面；朝下的（斜天花板、前倾的墙）不会把角色往地里推。返回有没有碰到东西。
        /// - 平地上 groundNormal 竖直朝上，就是压成竖直的墙（和 UE 一样）
        /// - 斜坡上压成垂直于坡面的墙：按竖直方向压的话，贴着坡面的位移投影到竖直的墙上会保留全部竖直分量，沿墙往上蹭
        /// - 被夹在倾斜的沟里时 groundNormal 是交线算的，压平后的两面墙和沟平行；按竖直方向压的话
        ///   两面墙不和沟平行（像漏斗），斜着推会卡住（实测：只有正对着沟走才走得动）
        /// </summary>
        public bool MoveAndSlideGrounded(ref Vector3 position, Vector3 delta, float slopeLimit, Vector3 groundNormal, float stepHeight, Vector3 facing = default) =>
            MoveAndSlide(ref position, RotationFor(facing), delta, SlideRules.Grounded(slopeLimit, groundNormal, stepHeight), out _);

        /// <summary>
        /// 在空中的扫描 + 滑动（UE 的 HandleSlopeBoosting）：沿碰到的面滑，但升高不能超过原来位移给的高度，
        /// 不管这个面能不能站。返回有没有碰到东西。
        /// support 是这次滑动里被什么托住（支撑法线，没碰到东西是 0）：能不能落地由落地判断按自己的 slopeLimit 决定
        /// </summary>
        public bool MoveAndSlideAirborne(ref Vector3 position, Vector3 delta, out Vector3 support, Vector3 facing = default) =>
            MoveAndSlide(ref position, RotationFor(facing), delta, SlideRules.Airborne, out support);

        // ---------------- 内部 ----------------

        // 扫描 + 滑动：沿位移扫胶囊，碰到就停在离表面 skinWidth 的地方，
        // 剩下的位移投影到碰到的表面上继续扫，最多 maxSlides 次。
        // 被两个面夹住时沿它们的交线滑（UE 的 TwoWallAdjust）。
        // support：这次滑动里被什么托住（每次碰到东西都记，留最朝上的），没碰到东西是 0
        private bool MoveAndSlide(ref Vector3 position, Quaternion rotation, Vector3 delta, SlideRules rules, out Vector3 support)
        {
            support = Vector3.zero;
            bool hitAnything = false;
            Vector3 remaining = delta;
            Vector3 prevNormal = Vector3.zero;   // 上一次碰到的面（处理过的法线，交线滑动用），还没碰到过是 0
            Vector3 prevRaw = Vector3.zero;      // 上一次碰到的面（原来的法线，判断两个面夹住用）

            for (int i = 0; i < maxSlides; i++)
            {
                float distance = remaining.magnitude;
                // 太短（不到 0.1 毫米）：方向算不准，不扫描，但照样走完，不丢掉。
                // 丢掉的话，从实际位移反推速度的模式（有惯性的）帧率高时起不了步：静止时第一帧位移是 a·dt²，
                // 帧率一高就不到 0.1 毫米，被丢掉以后测出来的速度还是 0，下一帧又从 0 开始。
                // 不扫描最多走进 skinWidth 的间隙里 0.1 毫米，下一次扫描往回退 skinWidth 再扫，照样看得到这个面
                if (distance < Tolerance.Length)
                {
                    position += remaining;
                    break;
                }
                Vector3 dir = remaining / distance;

                if (!SweepAndAdvance(ref position, rotation, dir, distance, out float travel, out RaycastHit hit))
                    break;

                hitAnything = true;
                remaining = dir * (distance - travel);

                // 支撑：这个面，或者和上一个面夹住时用交线算的法线（用原来的法线，不用压平的）
                Vector3 raw = hit.normal;
                UpdateSupport(ref support, raw, prevRaw);
                prevRaw = raw;
                // 地面上碰到站不上去的面：先试着迈上去，迈上去了这一帧就走完了（剩下的位移在迈的时候已经走掉）
                if (rules.StepHeight > 0f && !IsWalkable(raw, rules.SlopeLimit) && TryStepUp(ref position, rotation, remaining, hit, rules))
                    break;

                Vector3 normal = raw;
                // 在地面上：站不上去的面压平成垂直于地面的墙
                if (rules.FlattenUnwalkable && !IsWalkable(normal, rules.SlopeLimit))
                    normal = Flatten(normal, rules.FlattenUp);

                Vector3 slide = Vector3.ProjectOnPlane(remaining, normal);

                // 交线滑动（UE 的 TwoWallAdjust）：被两个面夹住时，把剩下的位移投影到交线上
                bool crease = TryCrease(prevNormal, normal, slide, out Vector3 line);
                if (crease)
                    slide = Vector3.Project(remaining, line);

                // 防推高（空中）：滑完比原来升得更高，就是被这个面推高了
                if (rules.PreventBoost && slide.y > Mathf.Max(remaining.y, 0f))
                {
                    if (crease)
                    {
                        // 沿着往上倾斜的交线滑：只能走交线，按比例缩短到"升高不超过原来往上的部分"。
                        // 升高小于容差的不算：水平的交线（V 形沟）因为浮点误差也会带一点点坡度（~1e-8），
                        // 往"升高"的那个方向走，不加容差的话整段会被缩成 0，变成只能往一边滑。
                        // 往下时：推的部分沿交线只会往上爬，丢掉；下落的部分投影到交线上，沿沟往下滑（不然会挂在倾斜的沟里）
                        float allowed = Mathf.Max(remaining.y, 0f);
                        if (slide.y > allowed + CreaseRiseTolerance)
                        {
                            if (remaining.y > 0f)
                                slide *= allowed / slide.y;                                  // 往上：按比例缩短，升高不超过原来往上的部分
                            else
                                slide = Vector3.Project(Vector3.up * remaining.y, line);     // 往下：推的部分只会往上爬，丢掉；下落的部分沿交线往下滑
                        }
                    }
                    else
                    {
                        // 竖直方向不能比原来更往上：原来往上就保留往上的部分，原来往下就照样往下（进入下一次滑动，碰到坡面再沿坡往下）；
                        // 水平方向贴着压平的墙滑。往下的量要保留：锁成 0 的话，空中往陡坡里推会挂在坡上
                        Vector3 flat = VectorMath.Horizontal(remaining);
                        slide = Vector3.ProjectOnPlane(flat, Flatten(normal)) + Vector3.up * remaining.y;
                    }
                }

                remaining = slide;
                prevNormal = normal;
            }

            return hitAnything;
        }

        // 扫描 + 滑动的一步（滑动和找支撑共用）：沿 dir 扫 length 米（多扫 skinWidth，悬着的间隙），
        // 碰到就停在离表面 skinWidth 的地方，返回 true，travel 是实际走了多远；没碰到就走完 length，返回 false
        private bool SweepAndAdvance(ref Vector3 position, Quaternion rotation, Vector3 dir, float length, out float travel, out RaycastHit hit)
        {
            if (!CastCapsule(position, rotation, dir, length + SkinWidth, out hit))
            {
                position += dir * length;
                travel = length;
                return false;
            }
            travel = Mathf.Max(0f, hit.distance - SkinWidth);
            position += dir * travel;
            return true;
        }

        // 被两个面夹住了没有（滑动和找支撑共用）：沿这个面（normal）滑的方向 slide 又钻进上一个面（prevNormal），
        // 就是被夹住了（V 形沟、锐角墙角），唯一能走的是两个面的交线 cross(n₁, n₂)，line 是交线（没归一化，方向由调用的人定）。
        // 不沿交线的话会在两个面之间来回投影，每次"往另一个面里钻"的分量只缩小一点，maxSlides 用完还有残留，
        // 一扫就碰到、走 0 米，沿交线的那部分也跟着走不了（实测：45° 的 V 形沟能沿沟滑，两个法线正好垂直、两次投影抵消干净；50° 就卡住）。
        // 还没碰到过上一个面、没钻进去、两个面平行（比如两面相对的墙，没有交线）时返回 false，照常沿这个面滑
        private static bool TryCrease(Vector3 prevNormal, Vector3 normal, Vector3 slide, out Vector3 line)
        {
            line = Vector3.zero;
            if (prevNormal == Vector3.zero || Vector3.Dot(slide, prevNormal) >= 0f)
                return false;
            line = Vector3.Cross(prevNormal, normal);
            return line.sqrMagnitude > Tolerance.ParallelSqr;
        }
    }
}
