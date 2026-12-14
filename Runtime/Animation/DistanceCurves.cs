using System;
using System.Collections.Generic;
using UnityEngine;

namespace Universal3C.Animation
{
    /// <summary>
    /// 片段的距离曲线：时间（秒）→ 从片段开头起根运动累计走过的水平距离。给距离匹配按距离查时间用。
    ///
    /// 运行时读不到片段自己的曲线，所以另存一份。列哪些片段在 Inspector 里填，曲线由编辑器里的烘焙脚本从导入后的片段算出来写回，不手改。
    /// 距离是归一化的（Humanoid 根运动的单位），乘 Animator.humanScale 是米：换身材不用重烘。
    /// 每帧一个关键帧，只增不减（按路程累加，不是离起点的直线距离）。
    ///
    /// 另外存脚步标记（左、右脚各自落地的时刻，同 UE 的 Sync Marker）：算脚步阶段用（切换动画时两边对上同一只脚）。
    /// 标记要采样姿势，所以烘焙要一个 Humanoid 模型（片段本身不带模型）。
    /// 名字叫距离曲线，但只要脚步标记的片段也列在这里（移动的循环、跑跳的落地）
    /// </summary>
    [CreateAssetMenu(menuName = "Universal3C/Distance Curves")]
    public class DistanceCurves : ScriptableObject
    {
        // ---------------- 类型和常量 ----------------

        [Serializable]
        public class Entry
        {
            [Tooltip("片段")]
            public AnimationClip clip;

            [Tooltip("用它做距离匹配（按剩下的距离挑帧）。关掉的话只用它的脚步标记，片段按时间播（比如原地停步：根几乎不动，距离对不上移动）")]
            public bool distanceMatching = true;

            [Tooltip("时间（秒）→ 累计水平距离（归一化）。烘焙生成，不手改")]
            public AnimationCurve distance = new AnimationCurve();

            [Tooltip("左脚落地的时刻（秒），从早到晚（脚步标记，同 UE 的 Sync Marker）。烘焙生成，不手改")]
            public float[] leftFootDown = new float[0];

            [Tooltip("右脚落地的时刻（秒），从早到晚。烘焙生成，不手改")]
            public float[] rightFootDown = new float[0];

            [Tooltip("片段播放时的周期偏移（归一化）= 片段导入设置里的 Cycle Offset + 混合树里给它设的。" +
                     "混合树里这段实际播到 = 状态的归一化时间 + 它。运行时读不到，烘焙生成，不手改")]
            public float cycleOffset;
        }

        // ---------------- 参数 ----------------

        [Tooltip("要算距离曲线的片段")]
        [SerializeField] private List<Entry> entries = new List<Entry>();

        [Tooltip("烘焙时采样姿势用的 Humanoid 模型（找脚步标记）。只在编辑器里用；空的话不烘焙脚步标记")]
        [SerializeField] private GameObject poseModel;

        // ---------------- 对外的方法 ----------------

        public IReadOnlyList<Entry> Entries => entries;

        public GameObject PoseModel => poseModel;

        /// <summary>找这个片段的那一项（曲线和其他设置）。没列、或者还没烘焙（没有关键帧）返回 false</summary>
        public bool TryGet(AnimationClip clip, out Entry entry)
        {
            foreach (Entry e in entries)
            {
                if (e.clip == clip && e.distance != null && e.distance.length > 0)
                {
                    entry = e;
                    return true;
                }
            }
            entry = null;
            return false;
        }
    }
}
