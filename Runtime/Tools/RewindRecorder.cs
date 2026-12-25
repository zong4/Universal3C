using System.Collections.Generic;
using System.Linq;
using Universal3C.Algorithms;
using Universal3C.Cameras;
using Universal3C.Controller;
using Universal3C.Inputs;
using UnityEngine;

namespace Universal3C.Tools
{
    /// <summary>
    /// 回放调试的录制（参考 UE 的 Rewind Debugger）：运行时把最近一段每帧的样子录下来，暂停以后在回放窗口里拖着看。
    /// - 录什么：角色（连同骨骼）和镜头的姿势、移动模式、速度、动画状态、镜头用的 Rig、触发的 Transition
    /// - 怎么看：只把录下的姿势摆回去，不倒退游戏逻辑。继续运行的第一帧先把姿势还原成暂停时的，逻辑从暂停的地方接着走
    /// - 每帧最先执行：这时场景还是上一帧结束的样子（骨骼、镜头都算完了），录的就是它；要还原也得赶在别人读位置之前
    /// </summary>
    [DefaultExecutionOrder(-10000)]
    [AddComponentMenu("Universal3C/Tools/RewindRecorder")]
    public class RewindRecorder : MonoBehaviour
    {
        // ---------------- 类型和常量 ----------------

        /// <summary>一帧</summary>
        public class Frame
        {
            public float Time;
            public string Mode;                // 移动模式的名字
            public Vector3 Position;           // 角色（脚底）的位置
            public Vector3 Velocity;
            public bool Grounded;
            public float AttachTime = -1f;     // 过场还有多久到（秒），不在过场里是 -1
            public int State;                  // 动画状态（名字的哈希）
            public int NextState;              // 正过渡进去的状态，不在过渡里是 0
            public float StateTime;            // 动画状态播到哪（归一化）
            public float TransitionProgress;   // 过渡的进度（0～1）
            public CameraRig Rig;              // 镜头用的 Rig，没有 CameraDirector 是 null
            public CameraRig PreviousRig;      // 镜头正从哪个 Rig 过渡过来，不在过渡里是 null
            public float RigBlend;             // 镜头过渡的进度（0～1）
            public float Yaw;                  // 镜头的水平朝向（度）
            public float Pitch;                // 镜头的俯仰角（度）
            public float? FaceAngle;           // 镜头离模式要求的朝向多少度（右边是正），没要求是空
            public float FieldOfView;          // 镜头的视野角（度）
            public float CameraAspect;         // 回看时 Game 窗口大小可能已经变了
            public readonly List<string> Events = new List<string>();   // 这一帧触发的 Transition

            internal Vector3[] Positions;
            internal Quaternion[] Rotations;
            internal bool[] Actives;
        }

        // ---------------- 参数 ----------------

        [Tooltip("录谁：它和它下面的所有物体（开始运行时就在的；之后新加的子物体不录，被删掉的跳过）")]
        [SerializeField] private Mover mover;

        [Tooltip("角色的 Animator，录动画状态。没有动画的（载具）空着")]
        [SerializeField] private Animator animator;

        [Tooltip("录哪个镜头。上面有 CameraDirector 的话，Rig 也录")]
        [SerializeField] private Camera view;

        [Tooltip("保留最近多少秒")]
        [SerializeField, Min(1f)] private float maxSeconds = 30f;

        [Tooltip("旧 Input Manager 下按它暂停并放开鼠标，设为 None 禁用")]
        [SerializeField] private KeyCode pauseKey = KeyCode.F9;

        // ---------------- 对外（属性、事件） ----------------

        /// <summary>录下的帧，旧的在前</summary>
        public IReadOnlyList<Frame> Frames => _frames;

        /// <summary>现在看的是第几帧，没在回看是 -1</summary>
        public int Cursor { get; private set; } = -1;

        public Animator Animator => animator;
        public Camera RecordedCamera => view;

        // ---------------- 运行时状态 ----------------

        private readonly List<Frame> _frames = new List<Frame>();
        private readonly List<string> _events = new List<string>();   // 这一帧触发的，录的时候带走
        private CameraDirector _director;
        private Transform[] _transforms;
        private SkinnedMeshRenderer[] _skins = new SkinnedMeshRenderer[0];
        private float _frameTime = -1f;   // 正在进行的这一帧的时间，录的时候用。还没跑过是 -1
#if ENABLE_LEGACY_INPUT_MANAGER
        private bool _cursorReleased;     // 暂停时放开了鼠标，继续时锁回去
#endif

        // ---------------- Unity 生命周期 ----------------

        private void Awake()
        {
            IEnumerable<Transform> all = Enumerable.Empty<Transform>();
            if (mover != null)
                all = all.Concat(mover.GetComponentsInChildren<Transform>(true));
            if (view != null)
                all = all.Concat(view.GetComponentsInChildren<Transform>(true));
            _director = view != null ? view.GetComponent<CameraDirector>() : null;
            _transforms = all.Distinct().ToArray();
            if (mover != null)
                _skins = mover.GetComponentsInChildren<SkinnedMeshRenderer>(true);
        }

        private void OnEnable()
        {
            if (mover != null)
                mover.TransitionTriggered += OnTransitionTriggered;
        }

        private void OnDisable()
        {
            if (mover != null)
                mover.TransitionTriggered -= OnTransitionTriggered;
        }

        private void Update()
        {
            if (mover == null)
                return;
            if (Cursor >= 0)
            {
                Apply(_frames[_frames.Count - 1]);   // 开始回看时录过这一帧了，只还原
                Cursor = -1;
                SetSkinningPerRender(false);
            }
            else if (_frameTime >= 0f)
                Capture();
            _frameTime = Time.time;
#if ENABLE_LEGACY_INPUT_MANAGER
            UpdatePause();
#endif
        }

        // 回看时画录下的路线，球是现在看的位置
        private void OnDrawGizmos()
        {
            if (Cursor < 0)
                return;
            Gizmos.color = Color.magenta;
            for (int i = 1; i < _frames.Count; i++)
                Gizmos.DrawLine(_frames[i - 1].Position, _frames[i].Position);
            Gizmos.DrawSphere(_frames[Cursor].Position, 0.05f);
        }

        // ---------------- 对外的方法 ----------------

        /// <summary>看第 index 帧。要先暂停</summary>
        public void Seek(int index)
        {
            if (_frameTime < 0f)
                return;
            if (Cursor < 0)
            {
                // 新增暂停帧可能挤掉开头的旧帧，保持时间轴选中的时间不变。
                int count = _frames.Count;
                Capture();   // 暂停时的样子还没录，继续运行时要靠它还原
                index -= count + 1 - _frames.Count;
                SetSkinningPerRender(true);
            }
            Cursor = Mathf.Clamp(index, 0, _frames.Count - 1);
            Apply(_frames[Cursor]);
        }

        // ---------------- 内部 ----------------

        private void OnTransitionTriggered(MovementTransition transition) => _events.Add(transition.GetType().Name);

#if ENABLE_LEGACY_INPUT_MANAGER
        private void UpdatePause()
        {
            if (_cursorReleased)
            {
                _cursorReleased = false;
                GameplayInput.SetEnabled(GameplayInput.Enabled);   // 鼠标按开关恢复
            }
            if (pauseKey == KeyCode.None || !Input.GetKeyDown(pauseKey))
                return;
            // 只放开鼠标，不关输入：关了的话这一帧会被当成松手
            UnityEngine.Cursor.lockState = CursorLockMode.None;
            UnityEngine.Cursor.visible = true;
            _cursorReleased = true;
            Debug.Break();
        }
#endif

        private void Capture()
        {
            // 太旧的丢掉，数组接着用
            Frame old = null;
            while (_frames.Count > 0 && _frameTime - _frames[0].Time > maxSeconds)
            {
                old = _frames[0];
                _frames.RemoveAt(0);
            }

            int count = _transforms.Length;
            var frame = new Frame
            {
                Time = _frameTime,
                Mode = mover.CurrentMode != null ? mover.CurrentMode.GetType().Name : "",
                Position = mover.transform.position,
                Velocity = mover.State.Velocity,
                Grounded = mover.State.IsGrounded,
                AttachTime = mover.State.AttachTarget != null ? mover.State.AttachTime : -1f,
                Positions = old?.Positions ?? new Vector3[count],
                Rotations = old?.Rotations ?? new Quaternion[count],
                Actives = old?.Actives ?? new bool[count],
                FieldOfView = view != null ? view.fieldOfView : 0f,
                CameraAspect = view != null ? view.aspect : 0f,
            };
            for (int i = 0; i < count; i++)
            {
                Transform t = _transforms[i];
                if (t == null)
                    continue;   // 运行中被删掉的（特效、换下来的道具）：跳过，不然每帧抛异常、录制中断
                frame.Positions[i] = t.localPosition;
                frame.Rotations[i] = t.localRotation;
                frame.Actives[i] = t.gameObject.activeSelf;
            }
            if (animator != null)
            {
                AnimatorStateInfo state = animator.GetCurrentAnimatorStateInfo(0);
                frame.State = state.shortNameHash;
                frame.StateTime = state.normalizedTime;
                if (animator.IsInTransition(0))
                {
                    frame.NextState = animator.GetNextAnimatorStateInfo(0).shortNameHash;
                    frame.TransitionProgress = animator.GetAnimatorTransitionInfo(0).normalizedTime;
                }
            }
            if (_director != null)
                CaptureCamera(frame);
            frame.Events.AddRange(_events);
            _events.Clear();
            _frames.Add(frame);
        }

        private void CaptureCamera(Frame frame)
        {
            frame.Rig = _director.CurrentRig;
            frame.PreviousRig = _director.PreviousRig;
            frame.RigBlend = _director.BlendWeight;
            frame.Yaw = Mathf.DeltaAngle(0f, _director.Yaw);
            frame.Pitch = _director.Pitch;
            Vector3 face = mover.State.FaceDirection;
            if (face != Vector3.zero)
                frame.FaceAngle = Mathf.DeltaAngle(VectorMath.Yaw(face), _director.Yaw);
        }

        // 蒙皮平时每个游戏帧算一次，暂停时没有游戏帧，摆了骨骼模型也不动：回看时改成每次渲染都重算
        private void SetSkinningPerRender(bool perRender)
        {
            foreach (SkinnedMeshRenderer skin in _skins)
                if (skin != null)
                    skin.forceMatrixRecalculationPerRender = perRender;
        }

        private void Apply(Frame frame)
        {
            for (int i = 0; i < _transforms.Length; i++)
            {
                Transform t = _transforms[i];
                if (t == null)
                    continue;
                t.localPosition = frame.Positions[i];
                t.localRotation = frame.Rotations[i];
                if (t.gameObject.activeSelf != frame.Actives[i])
                    t.gameObject.SetActive(frame.Actives[i]);
            }
            if (view != null)
                view.fieldOfView = frame.FieldOfView;
        }
    }
}
