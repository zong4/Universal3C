using UnityEngine;

namespace Universal3C.World
{
    /// <summary>
    /// 灰盒墙角：两面墙在一条竖直的棱上相交，开口朝 -z（朝着走过来的人）。地面上标着夹角。
    /// 用来测：往锐角墙角里走时会不会来回撞、抖动（UE 用 TwoWallAdjust 处理）。
    /// - 轴心在两面墙交线的底部；夹角是两面墙内侧面之间的角度
    /// </summary>
    [AddComponentMenu("Universal3C/World/Greybox/GreyboxCorner")]
    public class GreyboxCorner : GreyboxShape
    {
        [Tooltip("两面墙之间的夹角（度）")]
        [Range(5f, 175f)]
        [SerializeField] private float angle = 90f;

        [Tooltip("每面墙的长度（米）")]
        [Min(0.01f)]
        [SerializeField] private float length = 3f;

        [Tooltip("高度（米）")]
        [Min(0.01f)]
        [SerializeField] private float height = 2.5f;

        [Tooltip("厚度（米）")]
        [Min(0.01f)]
        [SerializeField] private float thickness = 0.3f;

        [Tooltip("左边的墙（内置 Cube）")]
        [SerializeField] private Transform wallA;

        [Tooltip("右边的墙（内置 Cube）")]
        [SerializeField] private Transform wallB;

        protected override void Apply()
        {
            // 两面墙从交线往外伸，方向是 -z 往两边各转半个夹角
            Vector3 dirA = Quaternion.Euler(0f, angle * 0.5f, 0f) * Vector3.back;
            Vector3 dirB = Quaternion.Euler(0f, -angle * 0.5f, 0f) * Vector3.back;
            PlaceWall(wallA, dirA, dirB);
            PlaceWall(wallB, dirB, dirA);

            // 文字平躺在墙角里面的地上，站在开口外面往里看是正的
            Vector3 onFloor = Vector3.back * Mathf.Min(length * 0.5f, 1.2f) + Vector3.up * 0.01f;
            SetText(onFloor, FaceRotation(Vector3.up, Vector3.forward), $"{angle:0.#}°", Mathf.Clamp(length, 1f, 4f));
        }

        // 墙的内侧面经过交线：墙板沿 dir 伸出 length，再往外侧（远离另一面墙的一侧）挪半个厚度
        private void PlaceWall(Transform wall, Vector3 dir, Vector3 otherDir)
        {
            Vector3 outward = Vector3.Cross(Vector3.up, dir);
            if (Vector3.Dot(outward, otherDir) > 0f)
                outward = -outward;
            Vector3 center = dir * (length * 0.5f) + outward * (thickness * 0.5f) + Vector3.up * (height * 0.5f);
            Place(wall, center, Quaternion.LookRotation(dir, Vector3.up), new Vector3(thickness, height, length));
        }
    }
}
