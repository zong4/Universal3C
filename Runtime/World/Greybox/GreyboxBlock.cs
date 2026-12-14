using UnityEngine;

namespace Universal3C.World
{
    /// <summary>
    /// 灰盒方块：平台、台子。正面标着高度。
    /// - 轴心在背面底边的中点（和斜坡一致，方便贴着别的东西对齐）；方块往 -z 方向延伸，正面朝 -z
    /// </summary>
    [AddComponentMenu("Universal3C/World/Greybox/GreyboxBlock")]
    public class GreyboxBlock : GreyboxShape
    {
        [Tooltip("高度（米）")]
        [Min(0.01f)]
        [SerializeField] private float height = 1f;

        [Tooltip("宽度（米，x 方向）")]
        [Min(0.01f)]
        [SerializeField] private float width = 2f;

        [Tooltip("长度（米，往 -z 方向延伸）")]
        [Min(0.01f)]
        [SerializeField] private float length = 2f;

        [Tooltip("方块（内置 Cube）")]
        [SerializeField] private Transform body;

        protected override void Apply()
        {
            Place(body, new Vector3(0f, height * 0.5f, -length * 0.5f), Quaternion.identity, new Vector3(width, height, length));

            // 文字贴在正面（朝 -z），竖着读
            Vector3 front = new Vector3(0f, height * 0.5f, -length - 0.01f);
            SetText(front, FaceRotation(Vector3.back, Vector3.up), $"{height:0.##}m", Mathf.Clamp(Mathf.Min(width, height) * 3f, 1f, 8f));
        }
    }
}
