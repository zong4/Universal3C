using System;
using Universal3C.Algorithms;
using UnityEngine;

namespace Universal3C.Controller
{
    /// <summary>
    /// 各个移动模式共用的碰撞工具：扫描、扫描 + 滑动、找支撑、推出重叠、查碰到的 Trigger。
    /// PhysX 负责扫描和重叠查询，滑动和贴地的规则都在这里。
    ///
    /// 普通的类（[Serializable]），作为驱动者的一个字段存在，参数在它的 Inspector 里。
    /// 初始化时拿到角色的胶囊（Init），用来知道胶囊的尺寸、扫描时跳过自己。
    /// 不直接移动角色：按传入的位置和朝向计算。横放的胶囊还使用朝向的竖直分量计算俯仰，省略时用场景中的朝向。
    /// 真实移动和预测共用碰撞工具，所以不能把某一次模拟的朝向存在这里。
    ///
    /// 按职责分在几个 partial 文件里：这里是参数、初始化、推出重叠、查 Trigger、底层扫描；另外是扫描 + 滑动、支撑、迈台阶
    /// </summary>
    [Serializable]
    public partial class MoverCollision
    {
        // ---------------- 类型和常量 ----------------

        // skinWidth 占胶囊半径的比例（Unity 的 CharacterController 建议的值）
        private const float SkinWidthRatio = 0.1f;

        // ---------------- 参数 ----------------

        [Tooltip("一次移动里最多沿表面滑几次")]
        [SerializeField, Min(1)] private int maxSlides = 4;   // 0 的话一次都不滑，角色完全走不动

        [Tooltip("和哪些层碰撞")]
        [SerializeField] private LayerMask collisionMask = ~0;

        // ---------------- 对外（属性、事件） ----------------

        /// <summary>
        /// 和碰到的表面保持的距离（米），固定是胶囊半径的 10%，不单独调。每次扫描都从表面外面开始，防止陷进去。角色会悬空这么高。
        /// 要等 Init 拿到胶囊以后才有值
        /// </summary>
        public float SkinWidth => _capsule != null ? _capsule.radius * SkinWidthRatio : 0f;

        internal float CapsuleHeight => _capsule.height;

        // ---------------- 运行时状态 ----------------

        private CapsuleCollider _capsule;
        private readonly Collider[] _overlaps = new Collider[16];
        private float _nextDeepPushWarning;   // 推出重叠推得很远的警告最多每秒一次

        // ---------------- 对外的方法 ----------------

        public void Init(CapsuleCollider capsule)
        {
            _capsule = capsule;
            Transform t = capsule.transform;
            if (capsule.direction != 1 && capsule.direction != 2)
                Debug.LogError("Mover 的 CapsuleCollider 只支持 Y-Axis（竖直）或 Z-Axis（沿朝向横放）", capsule);
            if (t.localPosition != Vector3.zero)
                Debug.LogError("胶囊子物体的局部位置要为零，请用 CapsuleCollider 的 Center 设置偏移", capsule);
            if (t.up != Vector3.up)
                Debug.LogError("胶囊子物体初始只设水平朝向，俯仰由地面支撑决定", capsule);
            if ((t.lossyScale - Vector3.one).sqrMagnitude > Tolerance.ScaleSqr)
                Debug.LogError("胶囊子物体的世界缩放要为 1，尺寸请改 CapsuleCollider 的参数", capsule);
        }

        /// <summary>
        /// 原地转到目标朝向没有新增或加深穿透就返回 true。允许从已有的重叠中转出来。
        /// 只检查转完的姿态，不扫描中间的圆弧
        /// </summary>
        public bool CanRotate(Vector3 position, Vector3 facing, Vector3 targetFacing) =>
            CanChangePose(position, RotationFor(facing), position, RotationFor(targetFacing));

        private bool CanChangePose(Vector3 position, Quaternion rotation, Vector3 targetPosition, Quaternion target)
        {
            GetCapsulePoints(targetPosition, target, out Vector3 p0, out Vector3 p1);
            int count = Trace.OverlapCapsule(p0, p1, _capsule.radius, collisionMask, SelfFilter, _overlaps);
            for (int i = 0; i < count; i++)
            {
                Collider other = _overlaps[i];
                if (!TryPenetration(targetPosition, target, other, out _, out float depth) || depth <= 0f)
                    continue;
                if (!TryPenetration(position, rotation, other, out _, out float previous) || depth > previous)
                    return false;
            }
            return true;
        }

        /// <summary>如果胶囊和别的碰撞体重叠，把它推出来。每帧模拟开始时调用</summary>
        public void Depenetrate(ref Vector3 position, Vector3 facing = default)
        {
            Quaternion rotation = RotationFor(facing);
            GetCapsulePoints(position, rotation, out Vector3 p0, out Vector3 p1);
            int count = Trace.OverlapCapsule(p0, p1, _capsule.radius, collisionMask, SelfFilter, _overlaps);
            for (int i = 0; i < count; i++)
            {
                Collider other = _overlaps[i];
                if (TryPenetration(position, rotation, other, out Vector3 dir, out float depth))
                {
                    position += dir * depth;
                    if (depth > DeepPushWarning && Time.realtimeSinceStartup >= _nextDeepPushWarning)
                    {
                        _nextDeepPushWarning = Time.realtimeSinceStartup + 1f;
                        Debug.LogWarning($"推出重叠推了 {depth:0.###} 米（{other.name}），角色陷得很深。传送到墙里会这样；" +
                                         "正常移动时出现说明扫描漏了这个面。（最多每秒提示一次）", other);
                    }
                }
            }
        }

        /// <summary>
        /// 角色在 position 时，胶囊碰到的 Trigger 里属于 T 的（T 在 Trigger 的物体或者它的上级上）。碰到好几个时返回第一个，没有返回 null。
        /// 按一个时刻的位置查，不扫描：一帧里穿过去的查不到
        /// </summary>
        public T FindTrigger<T>(Vector3 position, Vector3 facing = default) where T : Component
        {
            GetCapsulePoints(position, RotationFor(facing), out Vector3 p0, out Vector3 p1);
            int count = Trace.OverlapCapsuleTriggers(p0, p1, _capsule.radius, collisionMask, SelfFilter, _overlaps);
            for (int i = 0; i < count; i++)
            {
                T owner = _overlaps[i].GetComponentInParent<T>();
                if (owner != null)
                    return owner;
            }
            return null;
        }

        /// <summary>
        /// 胶囊在 position、往外放大 reach 米以后，有没有碰到任何 Trigger（不管属于谁）。
        /// 给开销大的检查（轨迹预测）先粗筛：附近一个 Trigger 都没有，就不用往后模拟了
        /// </summary>
        public bool HasTriggerNear(Vector3 position, float reach, Vector3 facing = default)
        {
            GetCapsulePoints(position, RotationFor(facing), out Vector3 p0, out Vector3 p1);
            return Trace.OverlapCapsuleTriggers(p0, p1, _capsule.radius + Mathf.Max(0f, reach), collisionMask, SelfFilter, _overlaps) > 0;
        }

        // ---------------- 内部 ----------------

        // 一次推出超过 2 × skinWidth（米）就警告：正常移动最多陷进去几毫米，推这么远说明陷得很深（扫描看不到已经陷进去的面）。
        // 跟着 skinWidth（也就是胶囊半径）走，所以是属性不是 const
        private float DeepPushWarning => 2f * SkinWidth;

        // 所有查询都跳过角色自己的胶囊；扫描时一开始就重叠的也跳过（陷进去的交给推出重叠）
        private TraceFilter SelfFilter => new TraceFilter { IgnoreCollider = _capsule, SkipInitialOverlap = true };

        // 用模拟中的位置和朝向计算穿透，查询时不改场景里的胶囊
        private bool TryPenetration(Vector3 position, Quaternion rotation, Collider other, out Vector3 dir, out float depth) =>
            Physics.ComputePenetration(_capsule, ColliderPosition(position, rotation), rotation, other, other.transform.position, other.transform.rotation,
                out dir, out depth);

        // 从 position 沿 dir 扫胶囊，返回最近的、不是自己的碰撞。hit.distance 是从 position 算起的距离，
        // 贴着的表面是 0 左右（可能略小于 0）。
        //
        // 回退扫描：起点先往回退 skinWidth 再扫。PhysX 的扫描如果一开始就碰着东西（比如正好贴在地上），
        // 返回的距离是 0、法线没用；往回退一点，贴着的表面就能被正常扫到。
        // 退了以后距离还是 0 的，才是真的陷进去了，交给推出重叠处理
        private bool CastCapsule(Vector3 position, Quaternion rotation, Vector3 dir, float distance, out RaycastHit closest)
        {
            GetCapsulePoints(position, rotation, out Vector3 p0, out Vector3 p1);
            Vector3 back = dir * SkinWidth;
            if (!Trace.Capsule(p0 - back, p1 - back, _capsule.radius, dir, distance + SkinWidth, collisionMask, SelfFilter, out closest))
                return false;
            closest.distance -= SkinWidth;   // 换算成从当前位置算起
            return true;
        }

        // 竖直胶囊只跟随水平朝向，横向胶囊跟随俯仰，两者都不侧倾
        internal Quaternion RotationFor(Vector3 facing)
        {
            Vector3 horizontal = VectorMath.Horizontal(facing);
            if (VectorMath.IsNearlyZero(horizontal))
            {
                facing = _capsule.transform.forward;
                horizontal = VectorMath.Horizontal(facing);
                if (VectorMath.IsNearlyZero(horizontal))
                    return Quaternion.identity;
            }
            return Quaternion.LookRotation(_capsule.direction == 2 ? facing : horizontal);
        }

        // 中心偏移只随水平转向。俯仰绕胶囊中心转，否则中心离根越高，抬头时车身越往后跑
        private Vector3 CenterOffset(Quaternion rotation)
        {
            Vector3 offset = _capsule.center;
            if (offset.x == 0f && offset.z == 0f)
                return offset;
            if (_capsule.direction != 2)
                return rotation * offset;
            return Quaternion.LookRotation(VectorMath.Horizontal(rotation * Vector3.forward)) * offset;
        }

        // 实体碰撞体和穿透查询的原点。抵消局部中心随俯仰产生的位移，与扫描的球心对齐
        internal Vector3 ColliderPosition(Vector3 position, Quaternion rotation)
        {
            if (_capsule.direction != 2)
                return position;
            return position + (CenterOffset(rotation) - rotation * _capsule.center);
        }

        private void GetCapsulePoints(Vector3 position, Quaternion rotation, out Vector3 p0, out Vector3 p1)
        {
            Vector3 center = position + CenterOffset(rotation);
            float half = Mathf.Max(0f, _capsule.height * 0.5f - _capsule.radius);
            Vector3 axis = _capsule.direction == 2 ? Vector3.forward : Vector3.up;
            Vector3 offset = rotation * axis * half;
            p0 = center - offset;
            p1 = center + offset;
        }

        // 法线去掉竖直分量（压平成竖直的墙）。本身是水平的就原样返回
        private static Vector3 Flatten(Vector3 normal) => Flatten(normal, Vector3.up);

        // 法线去掉沿 up 的分量（压平成垂直于 up 的墙）。up 竖直时就是去掉 y。
        // 地面版滑动传地面法线：压成垂直于地面的墙。法线本身平行于 up 就原样返回
        private static Vector3 Flatten(Vector3 normal, Vector3 up)
        {
            Vector3 flat = Vector3.ProjectOnPlane(normal, up);
            return flat.sqrMagnitude > Tolerance.ParallelSqr ? flat.normalized : normal;   // 单位法线压平后的长度 = 和 up 夹角的 sin
        }
    }
}
