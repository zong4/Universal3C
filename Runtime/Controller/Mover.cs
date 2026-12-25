using System.Collections.Generic;
using Universal3C.Algorithms;
using Universal3C.Inputs;
using UnityEngine;

namespace Universal3C.Controller
{
    /// <summary>
    /// 移动的驱动者（参考 UE 的 Mover 插件）。它本身不包含任何移动规则：
    /// - 持有状态机的数据：同一个物体上挂的移动模式组件是状态，transitions 列表是模式之间的单向箭头（只在面板里编辑）；
    ///   切换的逻辑在状态机里，这里只记着当前模式
    /// - 每帧从输入源拿输入（不直接读设备；为空就是零输入，照样模拟，也可以从外面调 Step 驱动），
    ///   先检查当前模式出发的 Transition，再交给当前模式执行
    /// - 持有真实的移动状态和碰撞工具；模式和 Transition 只拿到打包好的上下文，不知道这个组件
    /// - 每帧：从 Transform 读位置 → Simulate（推出重叠 → 检查切换 → 当前模式执行）→ 把位置写回 Transform
    /// - 轨迹预测不经过这里：拷贝一份上下文，让模式自己在拷贝上往后走（MovementMode.Step），不检查 Transition
    /// 移动相关的参数都在各个模式里，这里只有碰撞参数。
    ///
    /// 加一种移动方式 = 写一个模式子类挂上去，再用 Transition 把它和别的模式连起来
    /// </summary>
    [DisallowMultipleComponent]
    [AddComponentMenu("Universal3C/Controller/Mover")]
    public class Mover : MonoBehaviour
    {
        // ---------------- 参数 ----------------

        [Tooltip("移动方向参考的视角：用镜头下面没加震动的那个物体，不用镜头本身（震动会带偏方向）。为空时按世界方向移动")]
        [SerializeField] private Transform cameraTransform;

        [Tooltip("从哪拿输入：玩家用 DeviceInputSource（读键盘、手柄），AI 用自己的 InputSource。为空就是零输入（照样模拟，在空中照样下落）")]
        [SerializeField] private InputSource inputSource;

        [Tooltip("独立子物体上的胶囊，初始局部位置为零，只设水平朝向。Y 轴竖放，Z 轴横放")]
        [SerializeField] private CapsuleCollider capsule;

        [Tooltip("重力加速度（米/秒²），所有模式共用：下落、起跳速度，和载具按重力贴地的判断")]
        [SerializeField, Min(0f)] private float gravity = 20f;

        [Tooltip("碰撞参数和共用的碰撞工具")]
        [SerializeField] private MoverCollision collision = new MoverCollision();

        // 一开始的移动模式（这个物体上挂的模式之一）。在面板里设置，为空时用第一个模式
        [SerializeField, HideInInspector] private MovementMode startMode;

        // 模式之间的单向箭头。不同子类有不同的参数，所以用 [SerializeReference]；
        // 只在面板里编辑
        [SerializeReference, HideInInspector] private List<MovementTransition> transitions = new List<MovementTransition>();

        // ---------------- 对外（属性、事件） ----------------

        /// <summary>移动方向参考的视角（没加镜头震动的，可能为空）。瞄准也读它</summary>
        public Transform CameraTransform => cameraTransform;

        /// <summary>自动驱动的输入源（可能为空）</summary>
        public InputSource InputSource => inputSource;

        /// <summary>开启后由调用方在镜头 LateUpdate 之前调用 Step，自动 Update 不再采样或模拟。在 Awake 里设。没放到面板上：开着却没人调用 Step 时，角色会不动</summary>
        public bool ManualUpdate { get; set; }

        // 没有提交的帧不能重放上一帧的鼠标增量和滚轮。
        private InputFrame _frame;
        private int _inputFrameNumber = -1;
        /// <summary>本渲染帧最后一次提交的输入。未推进时返回空输入。</summary>
        public InputFrame CurrentInput => _inputFrameNumber == Time.frameCount ? _frame : default;

        public MovementMode CurrentMode { get; private set; }

        /// <summary>真实的移动状态里对外的部分，只读（给动画、镜头、调试读；改它请通过模式）</summary>
        public IMoverStateView State => _state;

        /// <summary>所有 Transition（给面板用）</summary>
        public IReadOnlyList<MovementTransition> TransitionList => transitions.AsReadOnly();

        /// <summary>OnTrigger 之后、旧模式 Exit 之前通知。连切时每条通知的两端以事件参数为准，CurrentMode 在本步结束才更新。</summary>
        public event System.Action<MovementTransition> TransitionTriggered;

        /// <summary>跟随移动朝向旋转的胶囊，和模型各自独立</summary>
        public CapsuleCollider Capsule => capsule;

        /// <summary>当前载具模式的贴地扫描，供模型侧倾和调试绘制使用。其他模式返回空结果</summary>
        public MoverCollision.SupportSweeps SupportSweeps =>
            CurrentMode is VehicleModeBase vehicle ? vehicle.GetSupportSweeps(_context) : default;

        /// <summary>共用的碰撞工具：扫描 + 滑动、找地面、推出重叠</summary>
        public MoverCollision Collision => collision;

        // ---------------- 运行时状态 ----------------

        private bool _initialized;
        private readonly MoverState _state = new MoverState();
        private readonly MoverInternalState _internal = new MoverInternalState();
        private MoverContext _context;
        // 模式和 Transition 组成的状态机（初始化时建）。当前模式不在它里面，在这个组件上
        private MovementStateMachine _stateMachine;
        // 触发 Transition 时转发成事件（缓存起来，每帧不分配）
        private System.Action<MovementTransition> _raiseTriggered;

        // ---------------- Unity 生命周期 ----------------

        // 放在 Start 不放 Awake：初始模式 Enter 时可能要做碰撞检测（地面模式找支撑），
        // Start 时场景里所有物体都已经 Awake、碰撞体都已经加进物理场景了
        private void Start()
        {
            Init();
            // 输入源要自己挂、自己连（不自动加）。为空也能跑（零输入），但多半是忘了连，提醒一下
            if (!ManualUpdate && inputSource == null)
                Debug.LogWarning("Mover 没有连输入源（inputSource），按零输入模拟。玩家挂一个 DeviceInputSource 连上；" +
                                 "自己调用 Step 的，在 Awake 里把 ManualUpdate 设为 true", this);
        }

        private void Update()
        {
            if (ManualUpdate)
                return;
            // 调试菜单打开时输入源给空输入（但照样模拟：在空中会继续下落）
            InputFrame frame = inputSource != null ? inputSource.Read() : default;
            Advance(frame, Time.deltaTime);
        }

        // ---------------- 对外的方法 ----------------

        /// <summary>
        /// 确保已经初始化（选好初始模式）。别的组件在自己的 Start 里要读当前模式时先调用它：
        /// 各个物体的 Start 谁先谁后不确定，这里的 Start 可能还没跑。重复调用没关系
        /// </summary>
        public void EnsureInitialized() => Init();

        /// <summary>
        /// 手动驱动时走一步。按键沿由调用者只提交一次。镜头读本帧最后一次提交的输入，
        /// 同一渲染帧多步时，最后一步需包含整帧的鼠标增量和滚轮。
        /// </summary>
        public void Step(InputFrame frame, float dt)
        {
            if (!ManualUpdate)
                throw new System.InvalidOperationException("调用 Step 前请开启 Mover.ManualUpdate。");
            Advance(frame, dt);
        }

        private void Advance(InputFrame frame, float dt)
        {
            _frame = frame;
            _inputFrameNumber = Time.frameCount;
            Init();
            if (CurrentMode == null)
                return;   // 没有模式，错误已经打印过了

            // RawMove 每个轴各自限制在 -1～1（坦克式操控两个轴各管各的，W+D 是满油门 + 满转向）；
            // Move 长度限制到 1，避免斜着走更快
            var raw = new Vector2(Mathf.Clamp(frame.Move.x, -1f, 1f), Mathf.Clamp(frame.Move.y, -1f, 1f));
            var cmd = new MoverInput
            {
                RawMove = raw,
                Move = MoveDirection(Vector2.ClampMagnitude(raw, 1f)),
                JumpPressed = frame.JumpPressed,
                SprintHeld = frame.SprintHeld,
            };

            // 从 Transform 读位置（编辑器里拖动、传送也能接上），模拟一帧，再写回去
            _internal.Position = transform.position;
            Simulate(cmd, dt);
            ApplyPose();
        }

        /// <summary>
        /// 传送到 position（脚底的位置）：直接改位置，速度清零。不改当前模式，怎么接着走由当前模式的 OnTeleport 决定：
        /// 一般是换一份新的模式状态、重新 Enter 一次，把地面状态按新位置算：地面模式重新找支撑（传到地上会贴住，传到空中下一帧离开地面、落下来），
        /// 下落模式清掉地面状态。不然下一帧用的是传送前的地面状态
        /// （比如传到空中还算站在地上，能起跳一次、按旧的坡面法线走一帧）。给调试用
        /// </summary>
        public void Teleport(Vector3 position)
        {
            Init();
            _internal.Position = position;
            _internal.CapsuleSlope = 0f;
            _internal.VerticalSpeed = 0f;
            _state.Velocity = Vector3.zero;
            _internal.MoveSpeed = 0f;
            if (CurrentMode != null)
                CurrentMode.OnTeleport(_context);
            ApplyPose();
        }

        // ---------------- 内部 ----------------

        private void Init()
        {
            if (_initialized)
                return;
            _initialized = true;
            if (capsule == null || capsule.transform.parent != transform)
            {
                Debug.LogError("请把 Mover 的 Capsule 指向独立的直接子物体上的 CapsuleCollider", this);
                return;
            }
            collision.Init(capsule);
            _state.Facing = VectorMath.HorizontalDirection(capsule.transform.forward);
            _internal.Position = transform.position;
            _context = new MoverContext(_state, _internal, collision);
            _raiseTriggered = t => TransitionTriggered?.Invoke(t);

            // 状态是这个物体上挂的所有模式（两端不对的箭头，状态机会报错并跳过）
            _stateMachine = new MovementStateMachine(GetComponents<MovementMode>(), startMode, transitions, this);
            if (_stateMachine.StartMode == null)
                return;   // 没有模式，状态机已经报错了
            CurrentMode = _stateMachine.StartMode;
            CurrentMode.Enter(_context);
            // Enter 可能挪了位置（贴地），写回 Transform：
            // 不然第一帧 Step 开头从 Transform 读位置，贴地的结果就被盖掉了
            ApplyPose();
        }

        // 只有真实模拟写回场景。根只移动，胶囊转向和模型的表现互不影响
        private void ApplyPose()
        {
            transform.position = _internal.Position;
            if (_context == null)
                return;
            Quaternion rotation = collision.RotationFor(_context.CapsuleForward);
            capsule.transform.SetPositionAndRotation(collision.ColliderPosition(_internal.Position, rotation), rotation);
        }

        /// <summary>
        /// 模拟一帧：推出重叠 → 检查切换 → 当前模式执行。
        /// 先检查切换再执行：上一帧写下的状态（落地、离开地面）在这一帧开头切换，新模式马上执行；
        /// 输入引起的切换（起跳）也在这里，起跳的这一帧就开始上升
        /// </summary>
        private void Simulate(MoverInput input, float dt)
        {
            _context.Input = input;   // 这一步的输入，模式和 Transition 从 ctx.Input 读
            _context.Gravity = gravity;
            collision.Depenetrate(ref _internal.Position, _context.CapsuleForward);
            MovementMode mode = _stateMachine.Evaluate(_context, CurrentMode, _raiseTriggered);
            _state.HasMoveIntent = input.Move.sqrMagnitude > 1e-8f;   // 模式替玩家走完动作时会改成真
            // 速度从切换之后的位置开始量：进模式时放位置（贴地、挂到线上）不是走出来的，算进速度会冒出一帧假的高速
            mode.Step(_context, dt);
            CurrentMode = mode;
        }

        private Vector3 MoveDirection(Vector2 input)
        {
            if (cameraTransform == null)
                return new Vector3(input.x, 0f, input.y);

            Vector3 forward = VectorMath.HorizontalDirection(cameraTransform.forward);
            Vector3 right = Vector3.Cross(Vector3.up, forward);
            return right * input.x + forward * input.y;
        }
    }
}
