using System.Collections.Generic;
using UnityEngine;

namespace Universal3C.Controller
{
    /// <summary>
    /// 移动模式和 Transition 能用的全部东西：这一步的输入（Input）、重力（Gravity）、状态（State、Internal、各模式的 ModeData）和碰撞工具（Collision）。
    /// 模式和 Transition 只通过它工作，不知道驱动的人，也不直接动角色的 Transform。
    /// 下面几个方法是对碰撞工具的包装：在 Internal.Position 上扫描、滑动、找地面、试转、查碰到的 Trigger
    /// </summary>
    public class MoverContext
    {
        /// <summary>这一步的输入。驱动的人每一步开头写进来，模式和 Transition 从这里读</summary>
        public MoverInput Input { get; internal set; }

        /// <summary>重力加速度（米/秒²，往下是正）。每一步开头写进来</summary>
        public float Gravity { get; internal set; }

        public MoverState State { get; }
        internal MoverInternalState Internal { get; }

        /// <summary>当前模拟的脚底位置。预测时只修改副本，不写 Transform。</summary>
        public Vector3 Position { get => Internal.Position; set => Internal.Position = value; }
        public float MoveSpeed { get => Internal.MoveSpeed; set => Internal.MoveSpeed = value; }
        public float VerticalSpeed { get => Internal.VerticalSpeed; set => Internal.VerticalSpeed = value; }
        public Component ReleasedFrom { get => Internal.ReleasedFrom; set => Internal.ReleasedFrom = value; }
        public float ReattachDelay { get => Internal.ReattachDelay; set => Internal.ReattachDelay = value; }
        public MoverCollision Collision { get; }
        internal Vector3 CapsuleForward => State.Facing + Vector3.up * Internal.CapsuleSlope;

        // 模式数量少，连续存放，预测复制时无需逐模式分配子字典。
        private readonly List<(MovementMode mode, System.Type type, ModeData data)> _modeData = new();

        internal MoverContext(MoverState state, MoverInternalState internalState, MoverCollision collision)
        {
            State = state;
            Internal = internalState;
            Collision = collision;
        }

        /// <summary>
        /// mode 自己的状态，第一次用到时建。每次切进这个模式都换成新的（字段是初始值），所以不要跨帧存着返回的对象。
        /// 同一个实例的基类和派生类可以用不同的 T，各自保存状态。
        /// </summary>
        public T GetData<T>(MovementMode mode) where T : ModeData, new()
        {
            foreach (var entry in _modeData)
                if (ReferenceEquals(entry.mode, mode) && entry.type == typeof(T))
                    return (T)entry.data;
            var created = new T();
            _modeData.Add((mode, typeof(T), created));
            return created;
        }

        /// <summary>
        /// 丢掉 mode 自己的状态，下次用到时是新的。切进模式时（进入的 Transition 往里写之前）、传送时调用
        /// </summary>
        public void ResetData(MovementMode mode)
        {
            for (int i = _modeData.Count - 1; i >= 0; i--)
                if (ReferenceEquals(_modeData[i].mode, mode))
                    _modeData.RemoveAt(i);
        }

        /// <summary>拷贝一份（所有状态都拷，碰撞工具共用）：轨迹预测时在拷贝上往后模拟，不动真实的状态</summary>
        public MoverContext Clone()
        {
            var copy = new MoverContext(State.Clone(), Internal.Clone(), Collision) { Input = Input, Gravity = Gravity };
            foreach (var entry in _modeData)
                copy._modeData.Add((entry.mode, entry.type, entry.data.Clone()));
            return copy;
        }

        /// <summary>在地面上扫描 + 滑动（站不上去的面压平成垂直于地面的墙），移动 Internal.Position。返回有没有碰到东西</summary>
        public bool MoveAndSlideGrounded(Vector3 delta, float slopeLimit, Vector3 groundNormal, float stepHeight) =>
            Collision.MoveAndSlideGrounded(ref Internal.Position, delta, slopeLimit, groundNormal, stepHeight, CapsuleForward);

        /// <summary>在空中扫描 + 滑动（不能被推高），移动 Internal.Position。support 是被什么托住（没碰到东西是 0）。返回有没有碰到东西</summary>
        public bool MoveAndSlideAirborne(Vector3 delta, out Vector3 support) =>
            Collision.MoveAndSlideAirborne(ref Internal.Position, delta, out support, CapsuleForward);

        /// <summary>能不能原地转到水平朝向 facing（俯仰不变）：没有新增或加深穿透就能。只检查，不写朝向</summary>
        public bool CanTurn(Vector3 facing) =>
            Collision.CanRotate(Internal.Position, CapsuleForward, facing + Vector3.up * Internal.CapsuleSlope);

        /// <summary>胶囊现在碰到的 Trigger 里属于 T 的（T 在 Trigger 的物体或者它的上级上），没有返回 null</summary>
        public T FindTrigger<T>() where T : Component => Collision.FindTrigger<T>(Internal.Position, CapsuleForward);

        /// <summary>往下找支撑，找到就贴过去（移动 Internal.Position）</summary>
        public bool FindSupport(float distance, float slopeLimit, out Vector3 supportNormal) =>
            Collision.FindSupport(ref Internal.Position, distance, slopeLimit, out supportNormal, CapsuleForward);
    }
}
