using UnityEngine;

namespace Universal3C.World
{
    /// <summary>
    /// 用手抓的一根线（滑索、单杠）的基类：从 start 到 end 的直线段。只提供线的几何，挂上去怎么动由模式决定。
    /// 进入的检测范围是这个物体或者子物体上的 Trigger，自己摆，不跟着端点变。
    /// 线上的位置用"离起点多远"（米）表示。端点是两个 Transform，在场景里摆
    /// </summary>
    public abstract class AttachLine : MonoBehaviour
    {
        // ---------------- 参数 ----------------

        [Tooltip("线的起点")]
        [SerializeField] private Transform start;

        [Tooltip("线的终点")]
        [SerializeField] private Transform end;

        // ---------------- 对外（属性、事件） ----------------

        public Vector3 StartPoint => start.position;
        public Vector3 EndPoint => end.position;
        public float Length => Vector3.Distance(StartPoint, EndPoint);

        /// <summary>从起点指向终点的单位向量</summary>
        public Vector3 Direction => (EndPoint - StartPoint).normalized;

        /// <summary>两个端点都设好了、不重合</summary>
        public bool IsValid => start != null && end != null && Length > 1e-3f;

        // ---------------- Unity 生命周期 ----------------

        protected virtual void OnDrawGizmos()
        {
            if (!IsValid)
                return;
            Gizmos.color = Color.yellow;
            Gizmos.DrawLine(StartPoint, EndPoint);
            Gizmos.DrawWireSphere(StartPoint, 0.1f);
            Gizmos.DrawWireSphere(EndPoint, 0.1f);
        }

        // ---------------- 对外的方法 ----------------

        /// <summary>离起点 distance 米的点。不夹在线段里：超过终点就沿线的方向往外延</summary>
        public Vector3 PointAt(float distance) => StartPoint + Direction * distance;

        /// <summary>线段上离 point 最近的点离起点多远（米，夹在 0～Length）</summary>
        public float ClosestDistance(Vector3 point) =>
            Mathf.Clamp(Vector3.Dot(point - StartPoint, Direction), 0f, Length);
    }
}
