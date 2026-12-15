using System.Collections.Generic;
using Universal3C.Controller;
using Universal3C.Inputs;
using UnityEngine;

namespace Universal3C.Cameras
{
    /// <summary>
    /// 镜头的调度者（参考 UE Gameplay Cameras 的 Camera Director），挂在镜头上。
    /// 管着自己下面子物体上的所有 Rig（自动收集），决定现在用哪个，切换时做过渡、触发效果。
    ///
    /// 每帧（LateUpdate，目标这一帧已经移动完了）：
    ///   1. 过渡栈里的每个 Rig 算出姿态，从下往上按各自的过渡进度混合；不在过渡中时栈里只有当前 Rig
    ///   2. 跑自己身上的全局模块：Collision → Effects
    ///   3. 输出到 Transform 和视野角；Effects 之前的姿态另外写给 view：移动方向、瞄准读它，不被震动带偏
    ///
    /// 切换：每帧看移动现在是什么模式（过场里看要去的模式：过场只是在路上），问状态机要不要切、切到哪个 Rig、用哪条过渡（时长、震动），再压进过渡栈、触发震动。
    /// 状态机的数据存在这里（在面板里改），Rig 列表或这些参数变了就重建状态机。
    /// 这里管：当前 Rig（过渡栈最上面一层）、执行过渡和效果、全局模块、yaw / pitch、编辑器预览；
    /// 用哪个 Rig、用哪条过渡是状态机的事，怎么混合是过渡栈的事。
    ///
    /// 编辑器里（不运行时）：按默认 Rig 把镜头摆好，改参数 Game 视图马上跟着变。不读输入，平滑直接到位（每次都清状态），
    /// 朝向用镜头现在的 Y 旋转和 pitch 参数。
    ///
    /// - yaw / pitch、"多久没转视角"、缩放倍数存在这里，所有 Rig 共用：切换 Rig 时朝向不跳、计时不清零、缩放不变
    /// - 只读移动组件（模式、状态），移动组件不知道镜头
    /// </summary>
    [ExecuteAlways]
    [RequireComponent(typeof(Camera))]
    [DisallowMultipleComponent]
    [AddComponentMenu("Universal3C/Cameras/CameraDirector")]
    public class CameraDirector : MonoBehaviour
    {
        // ---------------- 参数 ----------------

        [Tooltip("跟随的目标（玩家）")]
        [SerializeField] private Transform target;

        [Tooltip("当前模式没有对应的 Rig 时用哪个；编辑器里预览的也是它。空 = 第一个子物体上的 Rig")]
        [SerializeField] private CameraRig defaultRig;

        [Tooltip("没加效果（震动）的视角：镜头下面的空物体，每帧写成 Effects 之前的位置和朝向。" +
                 "移动组件的 cameraTransform 指向它，震动时移动方向不会跟着抖。空的话不写")]
        [SerializeField] private Transform view;

        [Tooltip("初始俯仰角（度），正数是从上往下看。编辑器预览也用它；运行时改它不影响镜头（运行时的俯仰角另存一份）")]
        [SerializeField] private float pitch = 15f;

        [Tooltip("transitions 里没有对得上的时候，过渡多久（秒）")]
        [SerializeField] private float defaultBlendTime = 0.3f;

        // 相机状态机面板里「任何 Rig」节点的位置（只给编辑器用）
        [SerializeField, HideInInspector] private Vector2 anyGraphPosition = new Vector2(-240f, 0f);

        // Rig 之间切换时的过渡和效果。一对 from → to 只有一条，对上好几条时越具体的越优先。
        // 只在面板里编辑（线就是这里的一条）
        [SerializeField, HideInInspector] private List<RigTransition> transitions = new List<RigTransition>();

        // ---------------- 对外（属性、事件） ----------------

        /// <summary>跟随的目标。运行中可以换（比如重生以后的新角色）：下一帧重新找它上面的移动组件、重新按它的模式选 Rig</summary>
        public Transform Target
        {
            get => target;
            set => target = value;
        }

        /// <summary>目标上的移动组件（可能没有）：模块从这里读状态</summary>
        public Mover Mover { get; private set; }

        /// <summary>镜头组件</summary>
        public Camera Camera { get; private set; }

        /// <summary>现在用的 Rig（过渡中是要切过去的那个，也就是过渡栈的最上面一层）</summary>
        public CameraRig CurrentRig => _blend.Current;

        /// <summary>正从哪个 Rig 过渡过来，不在过渡中是 null</summary>
        public CameraRig PreviousRig => _blend.Previous;

        /// <summary>过渡到 CurrentRig 的进度（0～1，缓动以后的），不在过渡中是 1</summary>
        public float BlendWeight => _blend.Weight;

        /// <summary>这一帧的 dt（编辑器预览时是 0）</summary>
        public float DeltaTime { get; private set; }

        /// <summary>水平朝向（度）。模块执行时是上一帧的结果，这一帧的在姿态里</summary>
        public float Yaw => _yaw;

        /// <summary>俯仰角（度），正数是从上往下看。什么时候的和 Yaw 一样</summary>
        public float Pitch => _pitch;

        // ---------------- 运行时状态 ----------------

        private float _yaw;
        private float _pitch;          // 运行时的俯仰角（度）。和参数 pitch 分开：pitch 只是开局的值，Inspector 里不会跟着变
        private float _lookIdleTime;   // 玩家多久没转视角（秒），和 yaw / pitch 一样所有 Rig 共用
        private float _zoom = 1f;      // 玩家缩放的倍数，所有 Rig 共用
        private float _fov;
        private readonly CameraBlendStack _blend = new CameraBlendStack();
        private CameraBlendStack.RigEvaluator _evaluateRig;   // 交给过渡栈的"算一个 Rig"，存一份，不每帧新建委托
        // 用哪个 Rig、用哪条过渡。重新收集 Rig 时重建（Rig 列表、参数变了都会走到那里）
        private CameraStateMachine _stateMachine;
        private readonly List<CameraRig> _rigs = new List<CameraRig>();
        // 自己身上的全局模块（Collision / Effects）。每次用之前 Refresh：加、删组件不会触发这里的 OnValidate，
        // 每次比较一下组件有没有变，变了才重新排序
        private readonly CameraModuleList _moduleList = new CameraModuleList(global: true);
        private bool _rigsDirty = true;
        private Transform _moverSource;   // Mover 是从哪个目标上找的：target 换了就重新找

        // ---------------- Unity 生命周期 ----------------

        private void Awake()
        {
            Camera = GetComponent<Camera>();
            _fov = Camera.fieldOfView;
            _yaw = transform.eulerAngles.y;
            _pitch = pitch;
            RefreshMover();
            RefreshRigs();
            _moduleList.Refresh(this);
        }

        private void OnValidate() => _rigsDirty = true;

        // 子物体（Rig）加了、删了：重新收集
        private void OnTransformChildrenChanged() => _rigsDirty = true;

        private void LateUpdate()
        {
            if (target == null)
                return;
            if (target != _moverSource)
                RefreshMover();
            if (_rigsDirty)
                RefreshRigs();
            _moduleList.Refresh(this);
            if (!Application.isPlaying)
            {
                Preview();
                return;
            }
            // 过渡栈里的 Rig 被删了：丢掉那一层；栈空了（开局、当时还没有 Rig、Rig 都被删了）按现在的模式直接选一个
            _blend.RemoveMissing();
            if (_blend.IsEmpty)
                StartRig();
            if (_blend.IsEmpty)
                return;
            DeltaTime = Time.deltaTime;
            UpdateCurrentRig();

            // 1. 过渡栈从下往上混合（朝向只由最上面一层算，所以混合后的 yaw / pitch 就是当前 Rig 的）
            _evaluateRig ??= EvaluateRig;
            CameraPose pose = _blend.Evaluate(DeltaTime, _yaw, _pitch, _evaluateRig);
            _yaw = pose.Yaw;
            _pitch = pose.Pitch;
            _lookIdleTime = pose.LookIdleTime;
            _zoom = pose.Zoom;

            // 2. 全局模块，3. 输出
            _moduleList.RunAll(this, ref pose, skip: CameraStage.Effects);
            CameraPose steady = pose;   // 没加效果的
            _moduleList.RunStage(this, ref pose, CameraStage.Effects);
            Apply(pose);
            // 在镜头之后写：它是镜头的子物体，会被镜头带着动
            if (view != null)
                view.SetPositionAndRotation(steady.Position, steady.Rotation);
        }

        // ---------------- 对外的方法 ----------------

        /// <summary>
        /// 当前渲染帧由 Mover 提交的输入，所有模块共享同一份快照。
        /// </summary>
        public InputFrame ReadInput() => Mover != null ? Mover.CurrentInput : default;

        /// <summary>设置水平朝向（度），比如传送以后。镜头直接到位：取消过渡，清掉所有平滑状态</summary>
        public void Teleport(float yaw)
        {
            _yaw = yaw;
            _blend.Cut();
            _moduleList.Refresh(this);
            foreach (CameraRig rig in _rigs)
                if (rig != null)
                    rig.ResetState();
            _moduleList.ResetAll();
        }

#if UNITY_EDITOR
        /// <summary>
        /// 编辑器里用（组件的右键菜单、面板的「新建 Rig」）：在自己下面新建一个 Rig 子物体，基础模块由 Rig 的 RequireComponent 自动加上，
        /// 其他模块在 Inspector 里自己加。还没有默认 Rig 时设成默认。可以撤销
        /// </summary>
        [ContextMenu("新建 Rig")]
        public CameraRig CreateRig()
        {
            var go = new GameObject(UnityEditor.GameObjectUtility.GetUniqueNameForSibling(transform, "Rig"));
            UnityEditor.Undo.RegisterCreatedObjectUndo(go, "新建 Rig");
            go.transform.SetParent(transform, false);
            CameraRig rig = UnityEditor.Undo.AddComponent<CameraRig>(go);
            // 还没有默认 Rig：新建的就是默认的（不设的话运行时也会退回第一个子物体，但面板和 Inspector 里看不出来是哪个）
            if (defaultRig == null)
            {
                UnityEditor.Undo.RecordObject(this, "新建 Rig");
                defaultRig = rig;
            }
            UnityEditor.Selection.activeGameObject = go;
            return rig;
        }
#endif

        // ---------------- 内部 ----------------

        // 编辑器预览：默认 Rig 静止时的样子
        private void Preview()
        {
            CameraRig rig = _stateMachine.DefaultRig;
            if (rig == null)
                return;
            Camera = GetComponent<Camera>();
            _yaw = transform.eulerAngles.y;
            _fov = Camera.fieldOfView;
            DeltaTime = 0f;
            rig.ResetState();
            _moduleList.ResetAll();
            CameraPose pose = EvaluateRig(rig, true, _yaw, pitch);
            _moduleList.RunAll(this, ref pose);
            Apply(pose);
        }

        // 让 rig 算一帧（过渡栈和编辑器预览用）。runOrbit = false 时跳过 Orbit 阶段，朝向就是传进来的 yaw / pitch
        private CameraPose EvaluateRig(CameraRig rig, bool runOrbit, float yaw, float pitchNow)
        {
            var pose = new CameraPose
            {
                Collision = CollisionParams.Default,
                Pivot = target.position,
                Yaw = yaw,
                Pitch = pitchNow,
                LookIdleTime = _lookIdleTime,
                Zoom = _zoom,
                FieldOfView = _fov,
                Rotation = Quaternion.identity,
            };
            // 全局模块先把自己的默认参数填进新建的 pose 当起点，Rig 上的设置模块再覆盖
            for (int i = 0; i < _moduleList.Count; i++)
                if (_moduleList[i].Active && _moduleList[i] is ICameraParamsProvider provider)
                    provider.ProvideParams(ref pose);
            rig.Evaluate(this, ref pose, runOrbit);
            return pose;
        }

        private void Apply(CameraPose pose)
        {
            transform.SetPositionAndRotation(pose.Position, pose.Rotation);
            Camera.fieldOfView = pose.FieldOfView;
        }

        // 找目标上的移动组件。换了目标、移动的模式也跟着换了，Rig 的对应关系要重建
        private void RefreshMover()
        {
            _moverSource = target;
            Mover = target != null ? target.GetComponent<Mover>() : null;
            _rigsDirty = true;
        }

        // 栈是空的时候：按现在的模式选 Rig，不过渡。
        // 各物体的 Start 谁先谁后不确定，先让移动组件初始化，当前模式才有值
        private void StartRig()
        {
            if (Mover != null)
                Mover.EnsureInitialized();
            _blend.Push(_stateMachine.RigFor(CurrentMode()), 0f);
        }

        private void RefreshRigs()
        {
            _rigsDirty = false;
            _rigs.Clear();
            GetComponentsInChildren(true, _rigs);
            var modes = Mover != null ? Mover.GetComponents<MovementMode>() : System.Array.Empty<MovementMode>();
            _stateMachine = new CameraStateMachine(new ModeBindings(modes), _rigs, defaultRig, transitions, defaultBlendTime);
        }

        // 选 Rig 用的移动模式：过场里是要去的模式，不然是当前模式
        private MovementMode CurrentMode()
        {
            if (Mover == null)
                return null;
            return Mover.State.AttachMode != null ? Mover.State.AttachMode : Mover.CurrentMode;
        }

        // 模式对应的 Rig 变了就切过去
        private void UpdateCurrentRig()
        {
            if (!_stateMachine.Evaluate(CurrentRig, CurrentMode(), out RigTransition next))
                return;
            _blend.Push(next.to, next.blendTime);
            if (next.shakeAmplitude > 0f)
                for (int i = 0; i < _moduleList.Count; i++)
                    if (_moduleList[i] is CameraShake shake && shake.Active)
                        shake.Shake(next.shakeAmplitude, next.shakeDuration);
        }
    }
}
