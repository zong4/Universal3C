using System;
using UnityEngine;

namespace Universal3C.Animation
{
    /// <summary>
    /// 脚锁定（foot locking）：把两只脚钉在地上原来的位置，身体照样播动画，再渐变交回动画。
    /// 用在两个站姿不一样的动画互相过渡时：直接混的话脚在地上被拖过去。
    ///
    /// 普通的类（[Serializable]），作为使用者的一个字段。什么时候锁、什么时候放由使用者决定：
    /// - Lock：在接下来的 IK 回调里记下两只脚这一刻的目标，权重直接是 1（脚本来就在那，不跳）
    /// - Release：权重在 unlockTime 里降到 0，脚交回动画。离地时放开要只拉水平、高度照动画：
    ///   全拉的话起跳那几帧脚被往地上拽，马上放开的话脚从锁住的站姿一下跳回动画的
    /// - 动画里的脚离钉住的点超过 maxDistance（被传送、被推走）自动马上放开
    ///
    /// 使用者每帧（Update）调 Tick，IK 回调里每只脚调一次 Apply，两只都处理完调 EndApply
    /// </summary>
    [Serializable]
    public class FootLock
    {
        // ---------------- 参数 ----------------

        [Tooltip("放开以后，钉住的脚多久（秒）交回动画")]
        [SerializeField, Min(0f)] private float unlockTime = 0.15f;

        [Tooltip("动画里的脚离钉住的点超过这个距离（米）就马上放开（被传送、被推走时）")]
        [SerializeField] private float maxDistance = 0.3f;

        // ---------------- 运行时状态 ----------------

        private bool _requested;        // 要开始锁：下一个 IK 回调记下脚的位置
        private bool _held;             // 锁着（还没开始放开）
        private float _weight;          // 往钉住的点拉多少（0～1）
        private bool _horizontalOnly;   // 离地放开中：只拉水平，高度照动画
        private readonly Vector3[] _positions = new Vector3[2];      // 左、右
        private readonly Quaternion[] _rotations = new Quaternion[2];

        // ---------------- 对外的方法 ----------------

        /// <summary>锁住两只脚现在的位置。已经锁着、还没完全放开时不重新锁</summary>
        public void Lock()
        {
            if (!_held && _weight <= 0f)
                _requested = true;
        }

        /// <summary>开始渐变放开。horizontalOnly：只拉水平、高度照动画（离地时）。没锁着就没事</summary>
        public void Release(bool horizontalOnly = false)
        {
            _requested = false;
            if (horizontalOnly && (_held || _weight > 0f))
                _horizontalOnly = true;
            _held = false;
        }

        /// <summary>每帧（Update，在 Lock / Release 之后）：放开中降权重</summary>
        public void Tick(float dt)
        {
            // unlockTime 是 0：马上交回动画（dt 也可能是 0，0 / 0 会变成 NaN）
            if (!_held && !_requested)
                _weight = unlockTime > 0f ? Mathf.MoveTowards(_weight, 0f, dt / unlockTime) : 0f;
        }

        /// <summary>IK 回调里的一只脚：要开始锁就记下，锁着就按权重往钉住的点拉。index：左 0、右 1</summary>
        public void Apply(int index, ref Vector3 position, ref Quaternion rotation)
        {
            if (_requested)
            {
                _positions[index] = position;
                _rotations[index] = rotation;
                return;
            }
            if (_weight <= 0f)
                return;
            Vector3 pinned = _positions[index];
            if (_horizontalOnly)
                pinned.y = position.y;   // 离地放开：高度照动画（距离也只量水平的，跳起来的高度不算）
            if ((position - pinned).sqrMagnitude > maxDistance * maxDistance)
            {
                ReleaseNow();
                return;
            }
            position = Vector3.Lerp(position, pinned, _weight);
            rotation = Quaternion.Slerp(rotation, _rotations[index], _weight);
        }

        /// <summary>IK 回调里两只脚都处理完：这一帧刚记下位置的话，从下一帧起锁住</summary>
        public void EndApply()
        {
            if (!_requested)
                return;
            _requested = false;
            _held = true;
            _weight = 1f;
            _horizontalOnly = false;
        }

        // ---------------- 内部 ----------------

        // 马上放开（不渐变）
        private void ReleaseNow()
        {
            _requested = false;
            _held = false;
            _weight = 0f;
            _horizontalOnly = false;
        }
    }
}
