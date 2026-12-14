using System;
using System.Collections.Generic;
using UnityEngine;

namespace Universal3C.Animation
{
    /// <summary>
    /// 脚步同步：整个 Animator 状态机共用一个"现在的姿势迈到一步的哪里"（脚步阶段，0 右脚刚落地，0.5 左脚刚落地），
    /// 切到别的状态时按它对齐，两边是同一只脚、同一步的位置（同 UE 的 Sync Group + Sync Marker）。
    /// 不认识具体的状态：哪个状态用哪些 Animator 参数，在 states 表里配。只看 Animator 的第 0 层。
    ///
    /// 普通的类（[Serializable]），作为使用者的一个字段，参数在它的 Inspector 里。使用者：开始时 Init；每帧先 UpdatePhase，
    /// 再推自己的时间参数（按时间参数播的状态），最后 UpdateOffsets。
    ///
    /// 1. 姿势的阶段（每帧算）：当前状态和正过渡进去的状态里，有脚步标记的才算，两个都有时取在姿势里占得多的
    ///    - 一个状态的阶段：它的片段里有标记、权重最大的那段，换成片段里的时刻，按标记算
    ///    - 片段里的时刻：
    ///      表里配了时间参数的 = 参数 × 长度；还没定起点的不算（它要按别人的阶段定起点，由推时间参数的一方用 SetAligned 说定没定）
    ///      其他 = 状态的归一化时间 +（配了偏移参数的再加它）+ 片段的 Cycle Offset（烘焙在资源里），循环的取小数
    ///    - 表里配了镜像参数、正镜像播的，阶段 +0.5（左右脚对调）
    ///    - 混合树里几段的标记位置不完全一样，按权重最大的那段算有一点误差
    ///    - 刚从没有标记的状态（待机）过渡进有标记的，权重还小也用它的（刚迈出一步就停时，停步要按这一步对齐）
    ///
    /// 2. 按阶段进一个状态，两种：
    ///    - 循环状态：状态的 Cycle Offset 接偏移参数，配在表里就行。不在也不去这个状态时，按姿势的阶段换成循环里同阶段的位置
    ///      写进去（按最近一次在这个状态里用的片段换算）；没有阶段是 0。
    ///      在这个状态里、正过渡进去时不改：Cycle Offset 每帧按参数算，改了会跳（UpdateOffsets，在推时间参数之后调：用这一帧推好的）
    ///    - 按时间参数播的不循环状态：片段里阶段和姿势一样的时刻都是起点候选，原版、镜像各找一遍，
    ///      调用的一方筛，挑离想要的时刻最近的（TryFindAlignedStart），时间、镜像参数由调用的一方写
    ///
    /// 没验证的假定：状态的 normalizedTime 不含状态的 Cycle Offset（所以算循环状态的时刻自己加偏移参数）。
    ///
    /// 调试显示（drawPhase）：最近落地的那只脚上画一根竖线，刚落地时最长（左红右蓝），到另一只脚落地时缩到 0。
    /// Scene 视图（Game 视图开 Gizmos 也行）里逐帧看：脚一踩下去，竖线就应该换到这只脚上
    /// </summary>
    [Serializable]
    public class FootSync
    {
        // ---------------- 类型和常量 ----------------

        /// <summary>一个（或者同一个 Tag 的一组）状态怎么和脚步阶段打交道。没列的状态：按归一化时间算阶段，进来时不对齐</summary>
        [Serializable]
        public class State
        {
            [Tooltip("Animator 里的状态名，或者状态的 Tag（一组状态）")]
            public string state;

            [Tooltip("循环状态：接在 Cycle Offset 上的参数（Float），进来时按脚步阶段对齐。空 = 不对齐")]
            public string offsetParameter;

            [Tooltip("按时间参数播的状态：Motion Time 参数（Float）。空 = 按状态自己的时间")]
            public string timeParameter;

            [Tooltip("镜像参数（Bool）：真的时候左右脚对调。空 = 不镜像")]
            public string mirrorParameter;
        }

        // 上面一项的运行时数据（Init 时建）。和配置分开：运行中在 Inspector 里改参数，Unity 会重新写一遍序列化的对象
        private class Runtime
        {
            public string Name;
            public int StateId, OffsetId, TimeId, MirrorId;   // 状态、参数的哈希。没填、Animator 里没有的参数是 0
            public bool Aligned;                              // 按时间参数播的：这次定好起点了
            public DistanceCurves.Entry LastEntry;            // 循环状态：最近一次在里面算阶段用的片段（换算偏移用）

            public bool Matches(AnimatorStateInfo info) => info.shortNameHash == StateId || info.tagHash == StateId;
        }

        private const float LineLength = 0.4f;   // 调试竖线最长多少（米）

        // ---------------- 参数 ----------------

        [Tooltip("哪些状态用参数控制播放位置、镜像，脚步阶段怎么算、怎么对齐。没列的按状态自己的时间算。运行中改不生效")]
        [SerializeField] private State[] states = new State[0];

        [Tooltip("调试：在最近落地的那只脚上画竖线（左红右蓝），长度随这一步走完缩短。核对脚步阶段用")]
        [SerializeField] private bool drawPhase;

        // ---------------- 对外（属性、事件） ----------------

        /// <summary>这一帧姿势有没有阶段（只有没标记的状态时没有）</summary>
        public bool HasPhase { get; private set; }

        /// <summary>姿势的脚步阶段（0～1），HasPhase 时有意义</summary>
        public float Phase { get; private set; }

        /// <summary>阶段来自哪个状态（诊断用）</summary>
        public string PhaseSource { get; private set; } = "";

        // ---------------- 运行时状态 ----------------

        private Animator _animator;
        private DistanceCurves _markers;     // 片段的脚步标记
        private readonly List<Runtime> _states = new List<Runtime>();   // 状态表
        private readonly List<AnimatorClipInfo> _clipInfos = new List<AnimatorClipInfo>();
        private readonly List<float> _phaseTimes = new List<float>();   // 按阶段找起点的候选（复用）

        // ---------------- 对外的方法 ----------------

        public FootSync() { }

        /// <summary>带默认的状态表（给使用者的字段当初始值）</summary>
        public FootSync(params State[] states)
        {
            this.states = states;
        }

        /// <summary>开始时调一次。markers：片段的脚步标记，空的话一直没有阶段</summary>
        public void Init(Animator animator, DistanceCurves markers)
        {
            _animator = animator;
            _markers = markers;
            _states.Clear();
            var parameters = new HashSet<int>();
            foreach (AnimatorControllerParameter p in animator.parameters)
                parameters.Add(p.nameHash);
            foreach (State config in states)
            {
                if (string.IsNullOrEmpty(config.state))
                    continue;   // 空名字的哈希是 0，会和所有没有 Tag 的状态对上
                _states.Add(new Runtime
                {
                    Name = config.state,
                    StateId = Animator.StringToHash(config.state),
                    OffsetId = ParameterId(config.offsetParameter, parameters),
                    TimeId = ParameterId(config.timeParameter, parameters),
                    MirrorId = ParameterId(config.mirrorParameter, parameters),
                });
            }
        }

        /// <summary>每帧先调：算姿势的阶段</summary>
        public void UpdatePhase()
        {
            HasPhase = TryGetPosePhase(out float phase, out string source);
            Phase = phase;
            PhaseSource = source;
            if (drawPhase && HasPhase)
                DrawPhase(phase);
        }

        /// <summary>
        /// 每帧最后：写循环状态的偏移参数，决定进去时从哪接着播。不在也不去这个状态时按姿势的阶段算（没有阶段是 0）；在里面不动。
        /// 在推时间参数之后调：重新算一次姿势的阶段，用这一帧推好的
        /// </summary>
        public void UpdateOffsets()
        {
            foreach (Runtime sync in _states)
            {
                if (sync.OffsetId == 0 || IsInOrEntering(sync))
                    continue;
                float offset = 0f;
                DistanceCurves.Entry entry = sync.LastEntry;
                if (entry != null && TryGetPosePhase(out float phase, out _)
                    && FootPhase.TryFindLoopTime(entry, phase, out float time))
                    offset = Mathf.Repeat(time / entry.clip.length - entry.cycleOffset, 1f);
                _animator.SetFloat(sync.OffsetId, offset);
            }
        }

        /// <summary>按时间参数播的状态（state 和表里写的一样）这次的起点定好没有：没定好的不算阶段</summary>
        public void SetAligned(string state, bool aligned)
        {
            foreach (Runtime sync in _states)
                if (sync.Name == state)
                    sync.Aligned = aligned;
        }

        /// <summary>
        /// 按姿势的阶段在不循环的片段里找起点：阶段一样的时刻都是候选（原版、镜像各找一遍，镜像时找阶段 +0.5 的），
        /// accept 不为空时只留它认可的，挑离 target（秒）最近的。
        /// candidates：一共几个候选，rejected：其中被 accept 筛掉的（诊断用）。姿势没有阶段、片段没有标记、没有能用的候选时返回 false
        /// </summary>
        public bool TryFindAlignedStart(DistanceCurves.Entry entry, float target, Func<float, bool> accept,
            out float start, out bool mirror, out int candidates, out int rejected)
        {
            start = 0f;
            mirror = false;
            candidates = 0;
            rejected = 0;
            if (!HasPhase || entry == null)
                return false;
            float best = float.MaxValue;
            for (int m = 0; m < 2; m++)
            {
                bool mirrored = m == 1;
                // 镜像播时左右脚对调：片段里右脚落地（阶段 0）在画面上是左脚落地（0.5）
                FootPhase.FindTimes(entry, mirrored ? Mathf.Repeat(Phase + 0.5f, 1f) : Phase, _phaseTimes);
                candidates += _phaseTimes.Count;
                foreach (float time in _phaseTimes)
                {
                    if (accept != null && !accept(time))
                    {
                        rejected++;
                        continue;
                    }
                    float gap = Mathf.Abs(time - target);
                    if (gap >= best)
                        continue;
                    best = gap;
                    start = time;
                    mirror = mirrored;
                }
            }
            return best < float.MaxValue;
        }

        // ---------------- 内部：状态表 ----------------

        // 参数名 → 哈希。没填是 0；填了但 Animator 里没有，警告，当没填
        private int ParameterId(string parameter, HashSet<int> parameters)
        {
            if (string.IsNullOrEmpty(parameter))
                return 0;
            int id = Animator.StringToHash(parameter);
            if (parameters.Contains(id))
                return id;
            Debug.LogWarning($"脚步同步的状态表里的参数 {parameter} 在 Animator 里没有", _animator);
            return 0;
        }

        // 这个状态在表里的那一项，没列是空
        private Runtime FindState(AnimatorStateInfo info)
        {
            foreach (Runtime sync in _states)
                if (sync.Matches(info))
                    return sync;
            return null;
        }

        // ---------------- 内部：姿势的阶段 ----------------

        // 姿势的阶段：当前状态、正过渡进去的状态里有阶段的，两个都有时取在姿势里占得多的。都没有返回 false
        private bool TryGetPosePhase(out float phase, out string source)
        {
            phase = 0f;
            source = "";
            if (_markers == null)
                return false;
            bool hasCurrent = TryGetStatePhase(_animator.GetCurrentAnimatorStateInfo(0), false, out float current, out string currentName);
            float next = 0f;
            string nextName = "";
            bool hasNext = _animator.IsInTransition(0)
                && TryGetStatePhase(_animator.GetNextAnimatorStateInfo(0), true, out next, out nextName);
            if (!hasCurrent && !hasNext)
                return false;
            bool useNext = hasNext && (!hasCurrent || _animator.GetAnimatorTransitionInfo(0).normalizedTime > 0.5f);
            phase = useNext ? next : current;
            source = useNext ? nextName : currentName;
            return true;
        }

        // 一个状态的阶段（next：是正过渡进去的那个）。片段没有标记、按时间参数播但还没定起点、不循环的片段在标记范围外返回 false
        private bool TryGetStatePhase(AnimatorStateInfo state, bool next, out float phase, out string name)
        {
            phase = 0f;
            name = "";
            if (next)
                _animator.GetNextAnimatorClipInfo(0, _clipInfos);
            else
                _animator.GetCurrentAnimatorClipInfo(0, _clipInfos);

            DistanceCurves.Entry best = null;
            float bestWeight = -1f;   // 刚开始过渡进去时权重还是 0，也要认出来
            foreach (AnimatorClipInfo info in _clipInfos)
            {
                if (info.weight <= bestWeight || !_markers.TryGet(info.clip, out DistanceCurves.Entry entry))
                    continue;
                if (entry.leftFootDown.Length + entry.rightFootDown.Length == 0)
                    continue;
                best = entry;
                bestWeight = info.weight;
            }
            if (best == null)
                return false;
            float length = best.clip.length;

            Runtime sync = FindState(state);
            name = sync != null ? sync.Name : best.clip.name;
            float time;
            if (sync != null && sync.TimeId != 0)
            {
                // 还没定起点的不算：它的时间参数还是 0，起点正要按别人的阶段定
                if (!sync.Aligned)
                    return false;
                time = _animator.GetFloat(sync.TimeId) * length;
            }
            else
            {
                // 状态的归一化时间不含状态的 Cycle Offset，自己加上
                float offset = 0f;
                if (sync != null && sync.OffsetId != 0)
                {
                    sync.LastEntry = best;
                    offset = _animator.GetFloat(sync.OffsetId);
                }
                float normalized = state.normalizedTime + offset + best.cycleOffset;
                time = (best.clip.isLooping ? Mathf.Repeat(normalized, 1f) : Mathf.Clamp01(normalized)) * length;
            }

            if (!FootPhase.TryGet(best, time, out phase))
                return false;
            if (sync != null && sync.MirrorId != 0 && _animator.GetBool(sync.MirrorId))
                phase = Mathf.Repeat(phase + 0.5f, 1f);   // 镜像播时左右脚对调
            return true;
        }

        // 当前是这个状态，或者正过渡进去
        private bool IsInOrEntering(Runtime sync) =>
            sync.Matches(_animator.GetCurrentAnimatorStateInfo(0))
            || (_animator.IsInTransition(0) && sync.Matches(_animator.GetNextAnimatorStateInfo(0)));

        // ---------------- 内部：调试 ----------------

        // 最近落地的那只脚上画竖线，长度 = 这一步还剩多少
        private void DrawPhase(float phase)
        {
            bool left = phase >= FootPhase.LeftDown;
            float progress = Mathf.Repeat(phase, 0.5f) / 0.5f;   // 这一步走了多少（0～1）
            Transform foot = _animator.GetBoneTransform(left ? HumanBodyBones.LeftFoot : HumanBodyBones.RightFoot);
            if (foot == null)
                return;
            Vector3 bottom = foot.position;
            Debug.DrawLine(bottom, bottom + Vector3.up * (LineLength * (1f - progress)), left ? Color.red : Color.blue);
        }
    }
}
