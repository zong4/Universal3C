using UnityEngine;

namespace Universal3C.Controller
{
    /// <summary>
    /// 移动状态里对外的部分，只读：给动画、镜头、调试这些框架外面的东西看。改它请通过模式。位置不在这里，看角色本身的位置
    /// </summary>
    public interface IMoverStateView
    {
        /// <summary>朝向（水平的单位向量）。会影响移动的模式（比如载具）才写它</summary>
        Vector3 Facing { get; }

        /// <summary>这一帧实际的速度（米/秒）= 这一帧走的位移 / dt，包括被墙挡住、沿坡滑动的结果。过场里的位移不算，留着进去之前的</summary>
        Vector3 Velocity { get; }

        /// <summary>是否站在能站的支撑上</summary>
        bool IsGrounded { get; }

        /// <summary>脚下支撑的法线（一个面的法线，或者被两个面夹住时交线算的法线）；不在地面上时朝上</summary>
        Vector3 GroundNormal { get; }

        /// <summary>
        /// 这一帧在按意图往前走：推着方向，或者模式替玩家把动作走完（Locomotion 起步还没走够最小一步）。
        /// 表现判断"推没推方向"（开始停步、起步）读它，不读输入
        /// </summary>
        bool HasMoveIntent { get; }

        /// <summary>模式要求身体朝哪（水平的单位向量），比如单杠要垂直于杠。没要求是 0，表现自己定（朝移动方向）</summary>
        Vector3 FaceDirection { get; }

        /// <summary>正在过场里移过去挂的东西（比如一条滑索），不在过场里是 null。表现提前准备（抬手）读它</summary>
        Component AttachTarget { get; }

        /// <summary>移到以后要切到的模式，不在过场里是 null。过场只是在路上，按"去哪"表现的（镜头）读它</summary>
        AttachMode AttachMode { get; }

        /// <summary>还有多久移到（秒），AttachTarget 不是 null 时有意义</summary>
        float AttachTime { get; }
    }

    /// <summary>
    /// 移动状态里对外的部分：模式之间共享、每帧会变、框架外面要读的量（外面不读的都放内部那份）。纯数据，可以拷贝。
    /// 模式和 Transition 读写字段；框架外面通过 IMoverStateView 只读。
    /// 框架内部共用的量放 MoverInternalState，只有一个模式用的量放它自己的 ModeData。
    ///
    /// 规则：会变的量都放状态里（这里、内部那份或者模式的 ModeData），移动模式组件自己只存参数，不存运行时状态（不然拷贝出来模拟时会出错）
    /// </summary>
    public class MoverState : IMoverStateView
    {
        /// <summary>朝向（水平的单位向量）。会影响移动的模式（比如载具）读写它；角色的模型朝向由表现层自己转</summary>
        public Vector3 Facing = Vector3.forward;

        /// <summary>
        /// 这一帧实际的速度（米/秒）= 这一帧走的位移 / dt，包括被墙挡住、沿坡滑动的结果。
        /// 驱动的人每帧算好（模式执行前后的位置差；推出重叠、切模式时放位置的不算；模式说了保持速度就不算，留着上一帧的），模式不用管。动画按实际速度混合，不按输入
        /// </summary>
        public Vector3 Velocity;

        /// <summary>是否站在能站的支撑上（地面模式找到支撑）</summary>
        public bool IsGrounded = false;

        /// <summary>脚下支撑的法线（一个面的法线，或者被两个面夹住时交线算的法线）；不在地面上时朝上</summary>
        public Vector3 GroundNormal = Vector3.up;

        /// <summary>
        /// 这一帧在按意图往前走。驱动的人每帧按输入写（推着方向就是真），模式替玩家把动作走完时改成真
        /// （Locomotion 起步还没走够最小一步就松手）
        /// </summary>
        public bool HasMoveIntent;

        /// <summary>模式要求身体朝哪（水平的单位向量），没要求是 0。过场、挂着的模式进来时写、离开时清掉</summary>
        public Vector3 FaceDirection;

        /// <summary>正在过场里移过去挂的东西，不在过场里是 null。过场模式写</summary>
        public Component AttachTarget;

        /// <summary>移到以后要切到的模式，不在过场里是 null。过场模式写</summary>
        public AttachMode AttachMode;

        /// <summary>还有多久移到（秒），AttachTarget 不是 null 时有意义</summary>
        public float AttachTime;

        Vector3 IMoverStateView.Facing => Facing;
        Vector3 IMoverStateView.Velocity => Velocity;
        bool IMoverStateView.IsGrounded => IsGrounded;
        Vector3 IMoverStateView.GroundNormal => GroundNormal;
        bool IMoverStateView.HasMoveIntent => HasMoveIntent;
        Vector3 IMoverStateView.FaceDirection => FaceDirection;
        Component IMoverStateView.AttachTarget => AttachTarget;
        AttachMode IMoverStateView.AttachMode => AttachMode;
        float IMoverStateView.AttachTime => AttachTime;

        /// <summary>离开地面：不站在支撑上，法线朝上。不在地面上的模式 Enter 时调用</summary>
        public void ClearGround()
        {
            IsGrounded = false;
            GroundNormal = Vector3.up;
        }

        public MoverState Clone() => (MoverState)MemberwiseClone();
    }

    /// <summary>
    /// 移动状态里内部的部分：框架外面不读、模式之间要接着用的量。纯数据，可以拷贝；轨迹预测时和 MoverState 一起拷。
    /// 只有一个模式（和从它出发、进入它的 Transition）用的量不放这里，放那个模式的 ModeData
    /// </summary>
    internal sealed class MoverInternalState
    {
        /// <summary>角色的位置（脚底）。碰撞工具在它上面扫描、滑动；驱动的人每帧开头从角色读、结束写回角色，外面看角色本身的位置</summary>
        public Vector3 Position;

        // 沿水平车头每前进一米升高多少。和水平朝向分开，转向、倒车和下落都能保留俯仰
        public float CapsuleSlope;

        /// <summary>
        /// 上一帧模式想走的水平速度（米/秒，大小）。每个会水平移动的模式每帧都写，切模式时下一个模式接着用。
        /// 要惯性的模式下一帧取 min(实际水平速度, 它) 当加速的起点：
        /// 实际速度会被不是自己走出来的位移抬高（迈台阶那一帧多走的、推出重叠），只用它会越滚越快；
        /// 撞墙变慢时实际速度更小，照样从实际速度接着算
        /// </summary>
        public float MoveSpeed;

        /// <summary>竖直速度（米/秒），往上是正。外面要竖直速度看 Velocity.y</summary>
        public float VerticalSpeed = 0f;

        /// <summary>刚放开、或者没挂上的东西（滑索、单杠），ReattachDelay 没走完之前不能再挂上它</summary>
        public Component ReleasedFrom;

        /// <summary>还有多久（秒）才能再挂上 ReleasedFrom</summary>
        public float ReattachDelay;

        public MoverInternalState Clone() => (MoverInternalState)MemberwiseClone();
    }
}
