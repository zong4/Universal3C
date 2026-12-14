using UnityEngine;

namespace Universal3C.World
{
    /// <summary>
    /// 灰盒台阶：实心的一级一级往上。第一级的立面上标着每级高度和级数。
    /// - 用总高度控制级数：级数 = 总高度 / 每级高度（四舍五入），每级实际高度 = 总高度 / 级数，
    ///   所以最高一级的顶面正好在总高度上（比如对齐一个 1 米高的平台）
    /// - 轴心在最高一级背面底边的中点（和斜坡一致，贴着平台对齐）；台阶往 +z 方向升高，第一级在 -z 那边
    /// - 级数会变：prefab 里预先放好 MaxSteps 级，用不到的隐藏（不在运行时新建东西）；
    ///   算出来超过上限时按上限的级数做（每级会比设的高），标注里会写出来
    /// </summary>
    [AddComponentMenu("Universal3C/World/Greybox/GreyboxStairs")]
    public class GreyboxStairs : GreyboxShape
    {
        public const int MaxSteps = 64;

        [Tooltip("总高度（米）：最高一级顶面的高度")]
        [Min(0.01f)]
        [SerializeField] private float height = 1f;

        [Tooltip("每级的大致高度（米）。实际每级高度 = 总高度 / 级数，会稍微调整到正好分完")]
        [Min(0.01f)]
        [SerializeField] private float stepHeight = 0.2f;

        [Tooltip("每级深度（米）")]
        [Min(0.01f)]
        [SerializeField] private float stepDepth = 0.4f;

        [Tooltip("宽度（米）")]
        [Min(0.01f)]
        [SerializeField] private float width = 2f;

        [Tooltip("预先放好的台阶（从第一级开始，内置 Cube）")]
        [SerializeField] private Transform[] steps = new Transform[MaxSteps];

        /// <summary>按总高度和每级高度算出来的级数（不管上限）</summary>
        public int WantedSteps => Mathf.Max(1, Mathf.RoundToInt(height / stepHeight));

        /// <summary>预先放好的台阶有多少级（上限）</summary>
        public int AvailableSteps => steps.Length;

        /// <summary>实际的级数</summary>
        public int ActualStepCount => Mathf.Min(WantedSteps, AvailableSteps);

        /// <summary>每级实际高度</summary>
        public float ActualStepHeight => height / ActualStepCount;

        protected override void Apply()
        {
            int n = ActualStepCount;
            if (n <= 0)
                return;
            float stepH = ActualStepHeight;
            for (int i = 0; i < steps.Length; i++)
            {
                if (steps[i] == null)
                    continue;
                bool used = i < n;
                SetActive(steps[i].gameObject, used);
                if (!used)
                    continue;
                // 第 i 级（从 0 数）：从地面一直到 (i + 1) 级的高度；最高一级的背面在 z = 0
                float h = (i + 1) * stepH;
                float zCenter = -(n - i - 0.5f) * stepDepth;
                Place(steps[i], new Vector3(0f, h * 0.5f, zCenter), Quaternion.identity, new Vector3(width, h, stepDepth));
            }

            // 文字贴在第一级的立面上（朝 -z）；级数超过上限时写出来
            string text = $"{stepH:0.##}m × {n}";
            if (WantedSteps > AvailableSteps)
                text += $" (max {AvailableSteps})";
            Vector3 front = new Vector3(0f, stepH * 0.5f, -n * stepDepth - 0.01f);
            SetText(front, FaceRotation(Vector3.back, Vector3.up), text,
                Mathf.Clamp(Mathf.Min(width * 0.5f, stepH) * 3f, 0.5f, 6f));
        }
    }
}
