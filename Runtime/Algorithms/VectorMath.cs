using UnityEngine;

namespace Universal3C.Algorithms
{
    /// <summary>
    /// 向量的小工具：水平分量、水平角、和水平面的夹角、沿斜面的位移。上方向都是世界的 +y（重力朝下）
    /// </summary>
    public static class VectorMath
    {
        /// <summary>长度当成 0（没有方向、不能 normalize）</summary>
        public static bool IsNearlyZero(Vector3 v) => v.sqrMagnitude < Tolerance.LengthSqr;

        /// <summary>水平分量：去掉 y</summary>
        public static Vector3 Horizontal(Vector3 v) => new Vector3(v.x, 0f, v.z);

        /// <summary>水平方向：去掉 y 再归一化。v 是竖直的（没有水平分量）时返回 0</summary>
        public static Vector3 HorizontalDirection(Vector3 v) => Horizontal(v).normalized;

        /// <summary>v 的水平朝向（度，+z 是 0，往 +x 是正）。没有水平分量时返回 0</summary>
        public static float Yaw(Vector3 v) => Mathf.Atan2(v.x, v.z) * Mathf.Rad2Deg;

        /// <summary>v 和水平面的夹角（度，0～90，不分朝上朝下）。v 是 0 时返回 0</summary>
        public static float AngleFromHorizontal(Vector3 v) =>
            Mathf.Asin(Mathf.Clamp01(Mathf.Abs(v.normalized.y))) * Mathf.Rad2Deg;

        /// <summary>
        /// 沿着法线为 normal 的斜面走：水平位移 horizontal 不变，补上让位移落在斜面里的竖直分量（上坡往上、下坡往下）。
        /// 由 n·d = 0 解出 dy = −(n.x·dx + n.z·dz) / n.y。不用 ProjectOnPlane：那样越陡的坡水平速度越慢。
        /// normal.y 不能是 0（竖直的面不能沿着走），由调用的人保证
        /// </summary>
        public static Vector3 AlongSurface(Vector3 horizontal, Vector3 normal)
        {
            Debug.Assert(Mathf.Abs(normal.y) > Tolerance.Parallel, $"AlongSurface 的法线是水平的（{normal}），会除以 0");
            return horizontal + Vector3.up * (-(normal.x * horizontal.x + normal.z * horizontal.z) / normal.y);
        }
    }
}
