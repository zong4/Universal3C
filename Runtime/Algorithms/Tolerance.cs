namespace Universal3C.Algorithms
{
    /// <summary>
    /// 浮点比较用的通用阈值。只放"没有物理意义、只是防浮点误差"的：
    /// - 长度当成 0（没有方向、不能 normalize）
    /// - 两个方向当成平行（两个单位向量叉乘的长度 ≈ 夹角的 sin）
    /// - 缩放当成没有变化
    /// 有具体含义的容差（比如"升高多少才算被推高""留给竖直墙的余量"）不放这里，在用的地方写成具名常量、注释单位和意思
    /// </summary>
    public static class Tolerance
    {
        /// <summary>长度（米）小于它就当成 0：0.1 毫米</summary>
        public const float Length = 1e-4f;

        /// <summary>Length 的平方，和 sqrMagnitude 比</summary>
        public const float LengthSqr = Length * Length;

        /// <summary>两个单位向量叉乘的长度（≈ 夹角的 sin）小于它就当成平行：约 0.06°</summary>
        public const float Parallel = 1e-3f;

        /// <summary>Parallel 的平方，和叉乘的 sqrMagnitude 比</summary>
        public const float ParallelSqr = Parallel * Parallel;

        /// <summary>两个缩放的差（向量长度）小于它就当成一样，比如判断有没有缩放：0.1%</summary>
        public const float Scale = 1e-3f;

        /// <summary>Scale 的平方，和缩放差的 sqrMagnitude 比</summary>
        public const float ScaleSqr = Scale * Scale;
    }
}
