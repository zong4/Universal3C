using System;
using UnityEngine;

namespace Universal3C.Cameras
{
    /// <summary>
    /// 镜头模块在哪个阶段执行。前三个在 Rig 里（每个 Rig 各算各的），后两个在 Director 上（所有 Rig 共用，混合之后做）：
    ///   Rig：     1. Pivot → 2. Orbit → 3. Framing →【合成】
    ///   Director：【混合新旧 Rig】→ 4. Collision → 5. Effects →【输出】
    /// 同一阶段里先基础模块、后修饰模块，再按 Order、组件顺序
    /// </summary>
    public enum CameraStage
    {
        Pivot,       // 1. 跟随点：镜头围着哪个点转（Rig）
        Orbit,       // 2. 环绕：yaw / pitch（Rig）
        Framing,     // 3. 取景：距离、偏移、视野（Rig）
        Collision,   // 4. 碰撞：改 Position，不穿墙（Director，混合之后）
        Effects,     // 5. 效果：震动这类，叠加在最终的 Position / Rotation 上（Director）
    }

    /// <summary>
    /// 镜头碰撞的参数。每个 Rig 可以覆盖，切换 Rig 时跟着混合。
    /// 可以序列化：全局模块（默认参数）和 Rig 上的设置模块都直接用一个这样的字段，参数只在这里写一遍，
    /// 加参数只改这里（两边的 Inspector、混合都会带上）
    /// </summary>
    [Serializable]
    public struct CollisionParams
    {
        [Tooltip("扫的球的半径（米），比近裁剪面大一点，不然镜头贴着墙时还是会看到墙里面")]
        public float Radius;

        [Tooltip("离开墙以后，距离恢复的速度（米/秒）")]
        public float RecoverSpeed;

        [Tooltip("镜头最近能拉到离看的点多近（米）")]
        public float MinDistance;

        /// <summary>默认值（结构体的字段不能写初始值，用它初始化模块上的字段）</summary>
        public static CollisionParams Default => new CollisionParams { Radius = 0.2f, RecoverSpeed = 3f, MinDistance = 0.3f };

        public static CollisionParams Lerp(CollisionParams a, CollisionParams b, float t) => new CollisionParams
        {
            Radius = Mathf.Lerp(a.Radius, b.Radius, t),
            RecoverSpeed = Mathf.Lerp(a.RecoverSpeed, b.RecoverSpeed, t),
            MinDistance = Mathf.Lerp(a.MinDistance, b.MinDistance, t),
        };
    }

    /// <summary>
    /// 挂在 Director 上的全局模块，如果它的参数允许每个 Rig 不一样，就实现这个接口。
    /// ProvideParams 在 pose 刚建出来、Rig 计算之前调用（过渡栈里每一层各调一次）：把模块自己的默认参数填进去当起点，
    /// Rig 上的设置模块再覆盖。不是"重置成默认"：之后 Rig 改过的值不会被它盖掉
    /// </summary>
    public interface ICameraParamsProvider
    {
        void ProvideParams(ref CameraPose pose);
    }

    /// <summary>
    /// 镜头姿态：每帧从头算一遍，模块依次在它上面改。只有 Yaw / Pitch / LookIdleTime / Zoom 是跨帧保留的（调度者存着，所有 Rig 共用），
    /// 需要跨帧记东西的模块（平滑、碰撞恢复）自己存。
    /// 除了镜头本身的位置、朝向这些，还带着全局模块的参数（Collision）：参数跟着 Rig 走，执行在 Director 上，
    /// 切换 Rig 时参数也跟着混合
    /// </summary>
    public struct CameraPose
    {
        /// <summary>碰撞的参数：先填全局模块的默认值，Rig 上的设置模块可以覆盖</summary>
        public CollisionParams Collision;

        /// <summary>跟随点（世界坐标），镜头围着它转、看着它</summary>
        public Vector3 Pivot;

        /// <summary>水平角（度）</summary>
        public float Yaw;

        /// <summary>俯仰角（度），正数是从上往下看</summary>
        public float Pitch;

        /// <summary>
        /// 玩家多久没转视角了（秒，给自动回正之类的模块看）。和 Yaw / Pitch 一样跨帧保留、所有 Rig 共用：
        /// 调度者存着，每帧填进来；当前 Rig 处理朝向输入的模块更新它（有输入清零，没有就加 dt）。
        /// 不放在各个 Rig 的模块里：不在过渡栈里的 Rig 不执行，它存的计时会过期
        /// </summary>
        public float LookIdleTime;

        /// <summary>玩家缩放的倍数（1 = 不缩放）。和 Yaw / Pitch 一样跨帧保留、所有 Rig 共用；处理缩放的模块更新它、乘到 Distance 上</summary>
        public float Zoom;

        /// <summary>镜头离看的那个点多远（米）</summary>
        public float Distance;

        /// <summary>看的那个点相对跟随点的偏移，在镜头空间里（x 右、y 上），比如肩部偏移</summary>
        public Vector3 Offset;

        /// <summary>竖直视野角（度）</summary>
        public float FieldOfView;

        /// <summary>镜头的最终位置（合成之后才有）</summary>
        public Vector3 Position;

        /// <summary>镜头的最终朝向（合成之后才有）</summary>
        public Quaternion Rotation;

        /// <summary>看的点 = 跟随点 + 偏移（合成之后才有意义）</summary>
        public Vector3 LookPoint => Pivot + Rotation * Offset;

        /// <summary>两个姿态按 t（0～1）混合：位置、跟随点、偏移、距离、视野、全局模块的参数插值，朝向球面插值；yaw / pitch / LookIdleTime / Zoom 取 b 的</summary>
        public static CameraPose Blend(CameraPose a, CameraPose b, float t)
        {
            CameraPose p = b;
            p.Collision = CollisionParams.Lerp(a.Collision, b.Collision, t);
            p.Pivot = Vector3.Lerp(a.Pivot, b.Pivot, t);
            p.Offset = Vector3.Lerp(a.Offset, b.Offset, t);
            p.Distance = Mathf.Lerp(a.Distance, b.Distance, t);
            p.FieldOfView = Mathf.Lerp(a.FieldOfView, b.FieldOfView, t);
            p.Position = Vector3.Lerp(a.Position, b.Position, t);
            p.Rotation = Quaternion.Slerp(a.Rotation, b.Rotation, t);
            return p;
        }
    }
}
