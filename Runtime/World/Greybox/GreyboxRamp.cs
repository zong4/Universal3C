using UnityEngine;

namespace Universal3C.World
{
    /// <summary>
    /// 灰盒斜坡：实心楔形，坡面上标着坡度。
    /// - 轴心在背面（竖直的那一面）底边的中点，方便和平台、墙对齐；坡往 +z 方向升高，坡底在 -z 那边；
    ///   坡长 = 高度 / tan(坡度)
    /// - Body 是单位楔形（宽 1、高 1、长 1），按参数缩放；用的是世界坐标网格材质，缩放不会把格子拉变形
    /// </summary>
    [AddComponentMenu("Universal3C/World/Greybox/GreyboxRamp")]
    public class GreyboxRamp : GreyboxShape
    {
        [Tooltip("坡度（度）")]
        [Range(1f, 89f)]
        [SerializeField] private float angle = 30f;

        [Tooltip("坡顶的高度（米）")]
        [Min(0.01f)]
        [SerializeField] private float height = 1f;

        [Tooltip("宽度（米）")]
        [Min(0.01f)]
        [SerializeField] private float width = 2f;

        [Tooltip("楔形网格（单位楔形：宽 1、高 1、长 1）")]
        [SerializeField] private Transform body;

        /// <summary>坡面的水平长度（米）</summary>
        public float Length => height / Mathf.Tan(angle * Mathf.Deg2Rad);

        protected override void Apply()
        {
            float length = Length;

            // 坡底在 z = -length，坡顶在 z = 0
            Place(body, new Vector3(0f, 0f, -length), Quaternion.identity, new Vector3(width, height, length));

            // 坡面从 (0, 0, -length) 升到 (0, height, 0)；文字贴在坡面上，站在坡底往上看是正的
            float rad = angle * Mathf.Deg2Rad;
            var up = new Vector3(0f, Mathf.Sin(rad), Mathf.Cos(rad));
            var normal = new Vector3(0f, Mathf.Cos(rad), -Mathf.Sin(rad));
            Vector3 center = new Vector3(0f, height * 0.5f, -length * 0.5f) + normal * 0.01f;
            float slopeLength = height / Mathf.Sin(rad);
            SetText(center, FaceRotation(normal, up), $"{angle:0.#}°", Mathf.Clamp(Mathf.Min(width, slopeLength) * 3f, 1f, 8f));
        }
    }
}
