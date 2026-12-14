using System.Collections.Generic;
using UnityEngine;

namespace Universal3C.Cameras
{
    /// <summary>
    /// 一套镜头（参考 UE Gameplay Cameras 的 Camera Rig）：一串模块组件，决定跟随点、朝向、距离、偏移。
    /// 放在调度者下面当子物体，由它调度。在 Inspector 里加、删、开关模块，就是编辑这个 Rig；不同的 Rig 对应不同的移动模式。
    ///
    /// - 自己不 Update：调度者需要它时调用 Evaluate，跑 Pivot / Orbit / Framing 三个阶段，再合成出 Position / Rotation
    /// - modes：这个 Rig 用于哪些移动模式（稳定 ID，兼容唯一的旧类名）。切到这些模式时用这个 Rig。只在面板里勾选
    /// - 基础模块用 RequireComponent 声明，删不掉
    /// - 只放 Rig 阶段的模块；后两个阶段的模块挂在调度者上，挂在这里不会执行
    /// - 每次计算前检查组件有没有变，加、删模块马上生效（编辑器预览、运行中都是）
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(TargetPivot), typeof(OrbitInput), typeof(BoomDistance))]
    [AddComponentMenu("Universal3C/Cameras/CameraRig")]
    public class CameraRig : MonoBehaviour
    {
        // ---------------- 参数 ----------------

        // 这个 Rig 用于哪些移动模式（稳定 ID，兼容唯一的旧类名）。只在面板里勾选
        [SerializeField, HideInInspector] private string[] modes = new string[0];

        // 在面板里的位置（只给编辑器用）
        [SerializeField, HideInInspector] private Vector2 graphPosition;

        // ---------------- 对外（属性、事件） ----------------

        /// <summary>这个 Rig 用于哪些移动模式（稳定 ID，兼容唯一的旧类名）</summary>
        public IReadOnlyList<string> Modes => modes;

        // ---------------- 运行时状态 ----------------

        private readonly CameraModuleList _moduleList = new CameraModuleList(global: false);   // Pivot / Orbit / Framing 阶段的模块

        // ---------------- 对外的方法 ----------------

        /// <summary>
        /// 算一帧：Pivot → Orbit → Framing → 合成。pose 进来时带着调度者给的 yaw / pitch、视野。
        /// runOrbit = false：跳过 Orbit 阶段，直接用传进来的 yaw / pitch。过渡中被压在下面的 Rig 这样算：
        /// 朝向是玩家控制的、所有 Rig 共用，只由当前 Rig 算一次；不然旧 Rig 的 Orbit 模块会再读一遍输入、再回正一次
        /// （结果虽然被丢掉，但它们的计时、状态照样在走，混合出来的朝向也不对）
        /// </summary>
        public void Evaluate(CameraDirector director, ref CameraPose pose, bool runOrbit = true)
        {
            _moduleList.Refresh(this);
            _moduleList.RunAll(director, ref pose, skip: runOrbit ? null : CameraStage.Orbit);

            // 合成：看的点 = 跟随点 + 镜头空间的偏移；镜头在看的点后面 Distance 米
            pose.Rotation = Quaternion.Euler(pose.Pitch, pose.Yaw, 0f);
            pose.Position = pose.LookPoint - pose.Rotation * Vector3.forward * pose.Distance;
        }

        /// <summary>被切换进来，或者镜头被直接挪走时：清掉模块的平滑状态（切换时有过渡，不会跳）</summary>
        public void ResetState()
        {
            _moduleList.Refresh(this);
            _moduleList.ResetAll();
        }
    }
}
