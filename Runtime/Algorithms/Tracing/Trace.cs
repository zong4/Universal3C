using UnityEngine;

namespace Universal3C.Algorithms
{
    /// <summary>
    /// 物理查询（参考 UE 的 LineTraceSingle / SphereTraceSingle / CapsuleTraceSingle / CapsuleOverlapComponents）：
    /// 调 PhysX，过滤，返回最近的一个命中。移动和镜头共用，各自只在外面写自己的规则（比如移动的回退扫描）。
    /// - 都不和 Trigger 碰撞，只有 OverlapCapsuleTriggers 专门找 Trigger
    /// - 命中结果放在一份共用的静态数组里：Unity 的物理查询只在主线程跑，调完马上取出最近的那个，不会互相覆盖
    /// - 命名空间不能叫 Physics，会和 UnityEngine.Physics 冲突
    /// </summary>
    public static class Trace
    {
        private static readonly RaycastHit[] Hits = new RaycastHit[16];
        private static bool _warnedFull;   // 缓冲区满的警告只提示一次（每帧都可能发生，不刷屏）

        /// <summary>射线：从 origin 沿 dir 打 distance 米，返回最近的、过滤后剩下的命中</summary>
        public static bool Line(Vector3 origin, Vector3 dir, float distance, LayerMask mask, TraceFilter filter, out RaycastHit hit)
        {
            int count = Physics.RaycastNonAlloc(origin, dir, Hits, distance, mask, QueryTriggerInteraction.Ignore);
            WarnIfFull(count, Hits.Length, "Line");
            return Closest(count, filter, out hit);
        }

        /// <summary>球扫描：半径 radius 的球从 origin 沿 dir 扫 distance 米，返回最近的、过滤后剩下的命中</summary>
        public static bool Sphere(Vector3 origin, float radius, Vector3 dir, float distance, LayerMask mask, TraceFilter filter, out RaycastHit hit)
        {
            int count = Physics.SphereCastNonAlloc(origin, radius, dir, Hits, distance, mask, QueryTriggerInteraction.Ignore);
            WarnIfFull(count, Hits.Length, "Sphere");
            return Closest(count, filter, out hit);
        }

        /// <summary>胶囊扫描：两个球心 p0、p1，半径 radius，沿 dir 扫 distance 米，返回最近的、过滤后剩下的命中</summary>
        public static bool Capsule(Vector3 p0, Vector3 p1, float radius, Vector3 dir, float distance, LayerMask mask, TraceFilter filter, out RaycastHit hit)
        {
            int count = Physics.CapsuleCastNonAlloc(p0, p1, radius, dir, Hits, distance, mask, QueryTriggerInteraction.Ignore);
            WarnIfFull(count, Hits.Length, "Capsule");
            return Closest(count, filter, out hit);
        }

        /// <summary>
        /// 胶囊重叠：和胶囊（两个球心 p0、p1，半径 radius）重叠的碰撞体，过滤后放进 results，返回个数。
        /// results 由调用的人给：拿到以后通常还要逐个处理（比如推出重叠），不用共用的数组，免得处理时被别的查询覆盖
        /// </summary>
        public static int OverlapCapsule(Vector3 p0, Vector3 p1, float radius, LayerMask mask, TraceFilter filter, Collider[] results)
        {
            int count = Physics.OverlapCapsuleNonAlloc(p0, p1, radius, results, mask, QueryTriggerInteraction.Ignore);
            WarnIfFull(count, results.Length, "OverlapCapsule");
            int kept = 0;
            for (int i = 0; i < count; i++)
                if (filter.Accepts(results[i]))
                    results[kept++] = results[i];
            return kept;
        }

        /// <summary>胶囊碰到的 Trigger（检测范围这类），过滤后放进 results，返回个数。不是 Trigger 的不算</summary>
        public static int OverlapCapsuleTriggers(Vector3 p0, Vector3 p1, float radius, LayerMask mask, TraceFilter filter, Collider[] results)
        {
            int count = Physics.OverlapCapsuleNonAlloc(p0, p1, radius, results, mask, QueryTriggerInteraction.Collide);
            WarnIfFull(count, results.Length, "OverlapCapsuleTriggers");
            int kept = 0;
            for (int i = 0; i < count; i++)
                if (results[i].isTrigger && filter.Accepts(results[i]))
                    results[kept++] = results[i];
            return kept;
        }

        // PhysX 的 NonAlloc 结果超过数组长度时，多出来的直接丢掉，不保证留下的是最近的：可能漏掉最近的命中（比如镜头穿墙）
        private static void WarnIfFull(int count, int capacity, string query)
        {
            if (count < capacity || _warnedFull)
                return;
            _warnedFull = true;
            Debug.LogWarning($"Trace.{query} 的命中数量到了缓冲区上限（{capacity} 个），结果可能被截断、漏掉最近的命中。" +
                             "附近碰撞体太多，或者扫描距离太长；需要的话加大缓冲区。（只提示一次）");
        }

        // 在 Hits 的前 count 个里找过滤后剩下的、最近的一个
        private static bool Closest(int count, TraceFilter filter, out RaycastHit closest)
        {
            closest = default;
            bool found = false;
            for (int i = 0; i < count; i++)
            {
                if (!filter.Accepts(Hits[i]))
                    continue;
                if (!found || Hits[i].distance < closest.distance)
                {
                    closest = Hits[i];
                    found = true;
                }
            }
            return found;
        }
    }
}
