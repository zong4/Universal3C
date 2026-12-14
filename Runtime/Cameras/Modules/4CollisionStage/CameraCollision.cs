using Universal3C.Algorithms;
using UnityEngine;

namespace Universal3C.Cameras
{
    /// <summary>
    /// 碰撞：扫两次球，撞到东西就把镜头拉近，不穿墙。挂在调度者上（Rig 混合之后）。
    ///   1. 横着扫：从跟随点扫到"看的点"（跟随点 + 偏移，比如肩部偏移）。被挡住（角色侧面贴着墙）就把偏移缩短
    ///   2. 往后扫：从（缩短后的）看的点，沿着镜头的方向往后扫到镜头位置。撞到就拉近
    /// 分两次扫，镜头被拉近时偏移保持不变，角色在画面里的位置不跑（UE 的 Spring Arm 是从起点直接扫到带偏移的镜头位置，
    /// 拉近时偏移按比例变小，角色会往画面中间跑）。没有偏移时第 1 步什么都不做，和直接扫一次一样。
    /// - 拉近是立刻的（不然会看到墙里面），恢复是慢慢的（离开墙以后不会一下弹回去）；两次扫各自平滑
    /// - 平滑的是"被挡掉多少"，不是长度本身：没有墙时，前面算好的长度（缩放、切换 Rig、按俯仰调距离）变长也直接跟上，不被恢复速度拖慢
    /// - 跳过目标自己的碰撞体
    /// - 球的半径要比镜头的近裁剪面大一点，不然镜头贴着墙时还是会看到墙里面
    /// - 这里的参数是默认值，实际读姿态里的（Rig 可以覆盖，切换时跟着混合）。碰撞的层所有 Rig 共用
    /// </summary>
    [AddComponentMenu("Universal3C/Cameras/4 CollisionStage/CameraCollision")]
    public class CameraCollision : OptionalCameraModule, ICameraParamsProvider
    {
        // ---------------- 类型和常量 ----------------

        // 一次扫的平滑状态
        private struct Sweep
        {
            public float Length;    // 上一帧实际用的长度；-1 表示还没算过
            public float Blocked;   // 上一帧被挡掉多少（想要的长度 - 实际长度）

            public static Sweep None => new Sweep { Length = -1f };

            // 这一帧用多长。wanted：前面算好的长度；allowed：扫出来不撞墙的长度（不超过 wanted）
            // - 挡得更多：立刻缩到 allowed
            // - 挡得少了：被挡掉的部分按 recoverSpeed 慢慢减少；wanted 本身变了（缩放、切换 Rig）直接跟着变
            // - 恢复途中 wanted 变短：不比上一帧更近（也不超过 allowed），镜头不会因为拉近反而往里跳
            public float Update(float wanted, float allowed, float recoverSpeed, float dt)
            {
                float length = allowed;
                if (Length >= 0f)
                {
                    float blocked = Mathf.MoveTowards(Blocked, wanted - allowed, recoverSpeed * dt);
                    float target = wanted - blocked;              // 按平滑后的被挡量算出的长度
                    float nearest = Mathf.Min(Length, allowed);   // 下限：wanted 还比镜头远时不往里走
                    length = Mathf.Clamp(target, nearest, allowed);   // 上限：不超过扫出来的安全长度（撞墙立刻拉近）
                }
                Length = length;
                Blocked = wanted - length;
                return length;
            }
        }

        // ---------------- 参数 ----------------

        [Tooltip("默认参数。Rig 上挂了 CollisionSettings 就用 Rig 的（切换 Rig 时跟着混合）")]
        [SerializeField] private CollisionParams parameters = CollisionParams.Default;

        [Tooltip("和哪些层碰撞（所有 Rig 共用）")]
        [SerializeField] private LayerMask collisionMask = ~0;

        // ---------------- 对外（属性、事件） ----------------

        public override CameraStage Stage => CameraStage.Collision;

        // ---------------- 运行时状态 ----------------

        private Sweep _side = Sweep.None;   // 第 1 步：偏移有多长
        private Sweep _back = Sweep.None;   // 第 2 步：镜头离看的点多远

        // ---------------- 对外的方法 ----------------

        public void ProvideParams(ref CameraPose pose) => pose.Collision = parameters;

        public override void Process(CameraDirector director, ref CameraPose pose)
        {
            // 合成出来的：看的点 = 跟随点 + 偏移，镜头在看的点后面
            Vector3 look = pose.LookPoint;

            // 1. 横着扫：跟随点 → 看的点
            Vector3 safeLook = pose.Pivot;
            Vector3 toLook = look - pose.Pivot;
            float sideWanted = toLook.magnitude;
            if (sideWanted > Tolerance.Length)
            {
                Vector3 sideDir = toLook / sideWanted;
                float sideAllowed = Cast(pose.Pivot, sideDir, sideWanted, pose.Collision.Radius, director);
                safeLook = pose.Pivot + sideDir * _side.Update(sideWanted, sideAllowed, pose.Collision.RecoverSpeed, director.DeltaTime);
            }
            else
            {
                _side = Sweep.None;
            }

            // 2. 往后扫：看的点 → 镜头
            Vector3 back = pose.Position - look;
            float backWanted = back.magnitude;
            if (backWanted < Tolerance.Length)
                return;
            Vector3 backDir = back / backWanted;
            float allowed = Mathf.Max(Cast(safeLook, backDir, backWanted, pose.Collision.Radius, director), Mathf.Min(pose.Collision.MinDistance, backWanted));
            pose.Position = safeLook + backDir * _back.Update(backWanted, allowed, pose.Collision.RecoverSpeed, director.DeltaTime);
        }

        public override void ResetState()
        {
            _side = Sweep.None;
            _back = Sweep.None;
        }

        // ---------------- 内部 ----------------

        // 从 origin 沿 dir 扫 length 米，返回能走多远（撞到的地方，没撞到就是 length）
        private float Cast(Vector3 origin, Vector3 dir, float length, float radius, CameraDirector director)
        {
            // 一开始就重叠的、玩家自己的（目标和它的子物体），跳过
            var filter = new TraceFilter { IgnoreRoot = director.Target, SkipInitialOverlap = true };
            return Trace.Sphere(origin, radius, dir, length, collisionMask, filter, out RaycastHit hit)
                ? Mathf.Min(length, hit.distance)
                : length;
        }
    }
}
