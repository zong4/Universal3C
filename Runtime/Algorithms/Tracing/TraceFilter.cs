using UnityEngine;

namespace Universal3C.Algorithms
{
    /// <summary>
    /// 物理查询的过滤条件（相当于 UE Trace 的 ActorsToIgnore 加上几个开关）。结构体，不分配内存。
    /// 默认值（new TraceFilter()）什么都不过滤
    /// </summary>
    public struct TraceFilter
    {
        /// <summary>忽略这个碰撞体（比如角色自己的胶囊）</summary>
        public Collider IgnoreCollider;

        /// <summary>忽略这个物体和它所有的子物体上的碰撞体（比如镜头跟随的玩家）</summary>
        public Transform IgnoreRoot;

        /// <summary>
        /// 跳过一开始就重叠的命中（distance ≤ 0）。PhysX 的扫描起点就碰着东西时，返回的距离是 0、法线没用；
        /// 要不要跳过由调用的人决定（移动、镜头都跳过：陷进去的交给别的逻辑处理）。射线从碰撞体里面出发本来就不会碰到它，用不到这个
        /// </summary>
        public bool SkipInitialOverlap;

        /// <summary>这个碰撞体要不要（不看距离，给重叠查询用）</summary>
        public bool Accepts(Collider collider)
        {
            if (collider == null)
                return false;
            if (IgnoreCollider != null && collider == IgnoreCollider)
                return false;
            if (IgnoreRoot != null && collider.transform.IsChildOf(IgnoreRoot))
                return false;
            return true;
        }

        /// <summary>这次命中要不要（扫描、射线用）</summary>
        public bool Accepts(in RaycastHit hit) =>
            !(SkipInitialOverlap && hit.distance <= 0f) && Accepts(hit.collider);
    }
}
