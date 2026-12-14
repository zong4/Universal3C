using Universal3C.Algorithms;
using UnityEngine;

namespace Universal3C.Controller
{
    /// <summary>
    /// 角色在地面上走、跑、冲刺。贴斜面、滑墙、贴地都在基类里，这里只算"这一帧水平走多少"：
    /// - 一推方向从现在的速度（站着就是 0）按 acceleration 加速到 runSpeed，中间经过走路的速度（走一会自动变成跑）；
    ///   按住冲刺目标换成 sprintSpeed，松开按同一个速率降回 runSpeed。摇杆推一半，目标速度按比例减小。
    ///   推着方向时不低于 minMoveSpeed（起步直接从它开始）。
    ///   从站着起步至少走 minMoveDistance：没走够就松手，照最后推的方向按走路速度（minMoveSpeed）接着走（还在推时转向跟着新方向），走够了再刹
    /// - 方向直接跟输入（没有转向惯性）；松开方向沿原来的方向匀减速，滑一段停下。
    ///   滑多远由一条刹车曲线（几个"松手速度 → 滑多远"的点，点之间线性）定，减速度 = 速度² / (2 × 距离)，定下来以后刹到停都不变
    /// - 从上一帧实际的水平速度接着算，但不超过上一帧想走的速度：
    ///   撞墙、被挡住时实际速度变小，再走从那个速度重新加速；迈台阶那一帧多走的、推出重叠推的不会把速度抬上去。
    ///   斜坡上水平位移不变，不会越走越慢
    /// 跑、冲刺的速度要对上动画脚不打滑的速度
    /// </summary>
    [ModeId("u3c:LocomotionMode")]
    [DisallowMultipleComponent]
    [AddComponentMenu("Universal3C/Controller/LocomotionMode")]
    public class LocomotionMode : GroundedMode
    {
        // ---------------- 类型和常量 ----------------

        /// <summary>刹车曲线的一个点：以 speed（米/秒）松手，滑 distance（米）停下</summary>
        [System.Serializable]
        public struct StopPoint
        {
            [Min(0.01f)] public float speed;   // 不能是 0：两头外推要除以它
            [Min(0f)] public float distance;
            [Tooltip("这个点是一档停步动画（走、跑、冲刺）的中心，给 StopBand 用。只调刹车手感的点不勾")]
            public bool band;

            public StopPoint(float speed, float distance, bool band)
            {
                this.speed = speed;
                this.distance = distance;
                this.band = band;
            }
        }

        // 这个模式自己的状态。只有自己用，不公开。每次切进来都从初始值开始：落地、换模式进来时刹车重新定、不算从站着起步
        private class Data : ModeData
        {
            // 这次刹车的减速度（米/秒²）：松手那一刻按速度定下来，刹到停都不变。0 是还没开始刹（推着方向、刚进模式）
            public float BrakeDeceleration;

            // 起步以后至少还要走多远（米）：从站着起步时设成 minMoveDistance，每帧减去走的。
            // 没走够就松手，照 StepMove 接着走。0 是没有要走完的
            public float StepRemaining;

            // 最后推的方向（世界方向，长度是推了多少）：起步还没走够就松手时照它走
            public Vector3 StepMove;
        }

        // ---------------- 参数 ----------------

        [Tooltip("跑步速度（米/秒）：一直推着，从现在的速度加速到这个速度")]
        [SerializeField, Min(0f)] private float runSpeed = 3.98f;

        [Tooltip("冲刺速度（米/秒）：按住冲刺时的目标速度")]
        [SerializeField, Min(0f)] private float sprintSpeed = 6.8f;

        [Tooltip("加速度（米/秒²）：起步、走 → 跑、跑 ↔ 冲刺都按它变。越大越快变成跑")]
        [SerializeField, Min(0f)] private float acceleration = 2.5f;

        [Tooltip("最小移动速度（米/秒）：推着方向时不低于它，起步直接从它开始加速。0 是不限（从 0 加速）。" +
                 "设成走路那档的速度，点一下方向也是完整的一步，松手播的停步不会太碎")]
        [SerializeField, Min(0f)] private float minMoveSpeed;

        [Tooltip("最小走一步（米）：从站着起步至少走这么远，没走够就松手的话照最后推的方向接着走完再刹车。0 是不限。" +
                 "点一下方向时动画也能完整迈出第一步（不然脚还没抬就停，身体滑、脚不动）")]
        [SerializeField, Min(0f)] private float minMoveDistance;

        // 刹车曲线：几个点"以这个速度松手 → 滑多远"，中间的速度按下面的规则补出来（见 StoppingDistance）。
        // 按速度从小到大排，距离不能往回降（速度越快滑得越远或一样远）。
        // 每档的距离要装得下上层那一档的停步动画：太短是急刹，动画追不上、踩着的脚往前滑
        [Tooltip("刹车曲线：松手速度（米/秒）→ 滑多远（米），点之间线性。按速度从小到大排，距离不往回降。" +
                 "比第一个点慢、比最后一个快的按那个点的减速度刹。勾 band 的点是停步动画的档（走 0、跑 1、冲刺 2）")]
        [SerializeField] private StopPoint[] stopCurve =
        {
            new StopPoint(1.34f, 0.36f, true),
            new StopPoint(2.5f, 0.6f, false),
            new StopPoint(4f, 0.6f, true),
            new StopPoint(7f, 2f, true),
        };

        // ---------------- 对外的方法 ----------------

        /// <summary>
        /// 以水平速度 speed 松手落在哪一档：刹车曲线里勾了 band 的点按顺序是 0、1、2…（走、跑、冲刺），点之间按速度线性，两头夹住。
        /// 给表现选停步动画（分界由表现定，是档位不是速度），改点的距离、加只调手感的点都不用跟着改
        /// </summary>
        public float StopBand(float speed)
        {
            int index = -1;          // 第几个档点
            float previous = 0f;     // 上一个档点的速度
            foreach (StopPoint point in stopCurve)
            {
                if (!point.band)
                    continue;
                index++;
                if (speed <= point.speed)
                    return index == 0 ? 0f : index - 1 + Mathf.InverseLerp(previous, point.speed, speed);
                previous = point.speed;
            }
            return Mathf.Max(index, 0);
        }

        /// <summary>
        /// 以水平速度 speed 松手时这次刹车的减速度（米/秒²）= speed² / (2 × 要滑的距离)。
        /// 刹车途中减速度不变，还剩多远 = 现在的速度² / (2 × 它)。距离是 0 时返回无穷大（马上停）。
        /// 模式自己刹车、表现做停步的距离匹配都用它
        /// </summary>
        public float BrakeDeceleration(float speed)
        {
            float distance = StoppingDistance(speed);
            return distance > 1e-4f ? speed * speed / (2f * distance) : float.PositiveInfinity;
        }

        // ---------------- 内部 ----------------

        protected override Vector3 HorizontalMove(MoverContext ctx, Vector3 carried, float dt)
        {
            Data data = GetData(ctx);
            Vector3 move = ctx.Input.Move;
            float current = carried.magnitude;

            // 最小走一步：从站着起步记下至少要走多远；没走够就松手，照最后推的方向按走路速度走完（对外仍算在往前走）
            bool finishingStep = false;
            if (!VectorMath.IsNearlyZero(move))
            {
                if (VectorMath.IsNearlyZero(carried))
                    data.StepRemaining = minMoveDistance;
                data.StepMove = move;
            }
            else if (data.StepRemaining > 0f)
            {
                move = data.StepMove;
                ctx.State.HasMoveIntent = true;
                finishingStep = true;
            }
            float amount = move.magnitude;   // 推了多少（0～1）

            if (VectorMath.IsNearlyZero(move))
            {
                // 松手：沿原来的方向刹车。刚松手时按现在的速度定这次的减速度
                if (data.BrakeDeceleration <= 0f)
                    data.BrakeDeceleration = BrakeDeceleration(current);
                float braked = Mathf.MoveTowards(current, 0f, data.BrakeDeceleration * dt);
                ctx.Internal.MoveSpeed = braked;
                data.StepRemaining = 0f;
                return VectorMath.IsNearlyZero(carried) ? Vector3.zero : carried / current * (braked * dt);
            }
            data.BrakeDeceleration = 0f;   // 推着方向：下次松手重新定
            float target = (ctx.Input.SprintHeld ? sprintSpeed : runSpeed) * amount;
            // 替玩家走完最小一步时不再加速，往走路速度（minMoveSpeed，没设就保持现在的速度）靠：
            // 加速着走完的话松手时已经比走路快不少，走路的停步动画追不上
            if (finishingStep)
                target = minMoveSpeed > 0f ? minMoveSpeed : current;
            // 往目标速度加速（或者从冲刺减速）
            float speed = Mathf.Max(Mathf.MoveTowards(current, target, acceleration * dt), minMoveSpeed);
            ctx.Internal.MoveSpeed = speed;
            data.StepRemaining = Mathf.Max(0f, data.StepRemaining - speed * dt);

            return move / amount * (speed * dt);
        }

        // 以水平速度 speed（米/秒）松手，一共要滑多远（米）。由刹车曲线的点补出来：
        // - 比第一个点慢：按它的减速度匀减速，距离和速度² 成正比，越慢滑得越短、0 时是 0
        // - 两个点之间：距离按速度线性插值（不用 AnimationCurve：默认切线会冲高回落，要手调才单调）
        // - 比最后一个点快：按它的减速度
        // 在点上正好是配的距离，整条连续、不往回降（点按要求配时）。没有点就马上停。没被挡住时才准：撞墙会停得更早
        private float StoppingDistance(float speed)
        {
            int count = stopCurve.Length;
            if (speed <= 0f || count == 0)
                return 0f;
            if (speed <= stopCurve[0].speed)
                return SameDeceleration(stopCurve[0], speed);
            for (int i = 1; i < count; i++)
            {
                if (speed <= stopCurve[i].speed)
                    return Lerp(stopCurve[i - 1], stopCurve[i], speed);
            }
            return SameDeceleration(stopCurve[count - 1], speed);
        }

        private Data GetData(MoverContext ctx) => ctx.GetData<Data>(this);

        // 和这个点同样的减速度，从 speed 刹到停滑多远：距离 = v² / 2a，减速度相同时和速度² 成正比
        private static float SameDeceleration(StopPoint point, float speed)
        {
            float ratio = speed / point.speed;
            return point.distance * ratio * ratio;
        }

        // 两个点之间按速度线性插值距离
        private static float Lerp(StopPoint from, StopPoint to, float speed) =>
            Mathf.Lerp(from.distance, to.distance, Mathf.InverseLerp(from.speed, to.speed, speed));
    }
}
