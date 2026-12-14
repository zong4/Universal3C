using UnityEngine;

namespace Universal3C.World
{
    /// <summary>
    /// 灰盒前倾的墙：墙的上端往前（-z，朝着走过来的人）倾斜。正面标着倾斜角度。
    /// 用来测：在地面上碰到朝下的面（不能被往地里推）、贴着墙起跳（跳跃不能被打断）。
    /// - 轴心在墙脚背面的中点；角度 0 是竖直的墙，90 是平躺在地上（往 -z 伸出去）
    /// - 用墙的长度（沿倾斜方向）控制大小，墙顶的高度 = 长度 × cos(角度)。不用竖直高度做参数：90° 时会变成无限长
    /// </summary>
    [AddComponentMenu("Universal3C/World/Greybox/GreyboxLeaningWall")]
    public class GreyboxLeaningWall : GreyboxShape
    {
        [Tooltip("往前倾的角度（度），0 是竖直的墙，90 是平躺在地上")]
        [Range(0f, 90f)]
        [SerializeField] private float leanAngle = 15f;

        [Tooltip("墙的长度（米，沿倾斜方向）。墙顶的高度 = 长度 × cos(角度)")]
        [Min(0.01f)]
        [UnityEngine.Serialization.FormerlySerializedAs("height")]
        [SerializeField] private float length = 3f;

        [Tooltip("宽度（米）")]
        [Min(0.01f)]
        [SerializeField] private float width = 4f;

        [Tooltip("厚度（米）")]
        [Min(0.01f)]
        [SerializeField] private float thickness = 0.3f;

        [Tooltip("墙（内置 Cube）")]
        [SerializeField] private Transform body;

        protected override void Apply()
        {
            // 墙板绕 x 轴转：上端往 -z 倒
            Quaternion rot = Quaternion.Euler(-leanAngle, 0f, 0f);
            float slant = length;   // 墙板沿倾斜方向的长度
            // 墙板本地坐标：底边在 y = 0，背面在 z = 0，正面在 z = -thickness
            Place(body, rot * new Vector3(0f, slant * 0.5f, -thickness * 0.5f), rot, new Vector3(width, slant, thickness));

            Vector3 normal = rot * Vector3.back;                       // 正面朝外（朝前、偏下）
            Vector3 center = rot * new Vector3(0f, slant * 0.5f, -thickness - 0.01f);
            SetText(center, FaceRotation(normal, rot * Vector3.up), $"{leanAngle:0.#}° lean",
                Mathf.Clamp(Mathf.Min(width, slant) * 2f, 1f, 8f));
        }
    }
}
