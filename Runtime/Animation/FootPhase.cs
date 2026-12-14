using System.Collections.Generic;
using UnityEngine;

namespace Universal3C.Animation
{
    /// <summary>
    /// 脚步阶段：按脚步标记（左右脚落地的时刻，同 UE 的 Sync Marker）把片段里的一个时刻换成 0～1 的阶段，
    /// 不同片段（走、跑、停步）之间就能按"走到一步的哪里"对齐，不管各自多长、标记在片段的什么位置。
    ///
    /// 约定：0 是右脚刚落地，0.5 是左脚刚落地；两个标记之间按时间线性（右脚落地到左脚落地是 0～0.5，左到右是 0.5～1）。
    /// 循环片段首尾相接（按阶段找时刻用 TryFindLoopTime）。不循环的片段：第一个标记之前往前推一步（那段是脚正往下落），
    /// 最后一个标记之后没有阶段（收势，不在迈步）；按阶段找时刻用 FindTimes
    /// </summary>
    public static class FootPhase
    {
        /// <summary>右脚刚落地的阶段</summary>
        public const float RightDown = 0f;

        /// <summary>左脚刚落地的阶段</summary>
        public const float LeftDown = 0.5f;

        /// <summary>
        /// 片段里 time（秒）那一刻的阶段（0～1）。没有标记返回 false。
        /// 不循环的片段和 FindTimes 的范围一样：第一个标记之前往前推一步（片段开头之前的不算），最后一个标记之后没有（收势）
        /// </summary>
        public static bool TryGet(DistanceCurves.Entry entry, float time, out float phase)
        {
            phase = 0f;
            if (entry == null || entry.clip == null || !CollectMarkers(entry))
                return false;
            float length = entry.clip.length;
            int count = Markers.Count;

            // 这一步：start 那一刻 left 那只脚落地，到 end 另一只脚落地
            float start, end;
            bool left;
            if (entry.clip.isLooping)
            {
                // 循环：首尾相接，第一个标记之前的接上一圈的最后一个
                time = Mathf.Repeat(time, length);
                int i = LastMarkerAtOrBefore(time);
                if (i < 0)
                {
                    start = Markers[count - 1].time - length;
                    left = Markers[count - 1].left;
                    end = Markers[0].time;
                }
                else
                {
                    start = Markers[i].time;
                    left = Markers[i].left;
                    end = i + 1 < count ? Markers[i + 1].time : Markers[0].time + length;
                }
            }
            else
            {
                int i = LastMarkerAtOrBefore(time);
                if (i == count - 1)
                    return false;   // 最后一个标记之后：收势
                if (i < 0)
                {
                    // 第一个标记之前：往前推一步（按第一步的长度），脚是另一只
                    if (count < 2)
                        return false;
                    end = Markers[0].time;
                    start = end - (Markers[1].time - end);
                    left = !Markers[0].left;
                    if (time < start)
                        return false;
                }
                else
                {
                    start = Markers[i].time;
                    left = Markers[i].left;
                    end = Markers[i + 1].time;
                }
            }

            float span = end - start;
            float progress = span > 1e-5f ? (time - start) / span : 0f;
            phase = Mathf.Repeat((left ? LeftDown : RightDown) + 0.5f * progress, 1f);
            return true;
        }

        /// <summary>
        /// 循环片段里阶段是 phase（0～1）的时刻（秒，0～片段长度）。一圈里每个阶段只有一个时刻。
        /// 不是循环片段、少于两个标记时返回 false（不循环的用 FindTimes）
        /// </summary>
        public static bool TryFindLoopTime(DistanceCurves.Entry entry, float phase, out float time)
        {
            time = 0f;
            if (entry == null || entry.clip == null || !entry.clip.isLooping || !CollectMarkers(entry) || Markers.Count < 2)
                return false;
            float length = entry.clip.length;
            for (int i = 0; i < Markers.Count; i++)
            {
                float start = Markers[i].time;
                float end = i + 1 < Markers.Count ? Markers[i + 1].time : Markers[0].time + length;
                if (end - start <= 1e-5f)
                    continue;
                float into = Mathf.Repeat(phase - (Markers[i].left ? LeftDown : RightDown), 1f);   // 这一步开始后走了多少阶段
                if (into > 0.5f)
                    continue;   // 不在这一步里
                time = Mathf.Repeat(start + (end - start) * (into / 0.5f), length);
                return true;
            }
            return false;
        }

        /// <summary>
        /// 不循环的片段里，阶段是 phase（0～1）的所有时刻（秒），从早到晚加进 times（先清空）。
        /// 范围：第一个标记之前往前推一步（按第一步的长度，片段开头截住），到最后一个标记为止。
        /// 第一个标记之前那段是"这只脚正往下落"，相当于上一步的后半段：
        /// 比如第一个标记是右脚落地，之前那段的阶段是 0.5～1（左脚落地之后、右脚落地之前）。
        /// 最后一个标记之后没有（收势，不在迈步）。只有一个标记时不往前推（不知道一步多长）
        /// </summary>
        public static void FindTimes(DistanceCurves.Entry entry, float phase, List<float> times)
        {
            times.Clear();
            if (!CollectMarkers(entry) || Markers.Count < 2)
                return;
            // 往前推出来的那一步：起点 = 第一个标记 - 第一步的长度，脚是另一只
            (float time, bool left) first = Markers[0];
            float before = first.time - (Markers[1].time - first.time);
            AddTimes(before, first.time, !first.left, phase, times);
            for (int i = 0; i + 1 < Markers.Count; i++)
                AddTimes(Markers[i].time, Markers[i + 1].time, Markers[i].left, phase, times);
        }

        // ---------------- 内部 ----------------

        // FindTimes 用的标记（从早到晚），复用一个列表不分配
        private static readonly List<(float time, bool left)> Markers = new List<(float time, bool left)>();

        private static bool CollectMarkers(DistanceCurves.Entry entry)
        {
            Markers.Clear();
            if (entry == null)
                return false;
            if (entry.leftFootDown != null)
                foreach (float t in entry.leftFootDown)
                    Markers.Add((t, true));
            if (entry.rightFootDown != null)
                foreach (float t in entry.rightFootDown)
                    Markers.Add((t, false));
            Markers.Sort((a, b) => a.time.CompareTo(b.time));
            return Markers.Count > 0;
        }

        // Markers 里不晚于 time 的最后一个（下标），都比 time 晚是 -1
        private static int LastMarkerAtOrBefore(float time)
        {
            int index = -1;
            for (int i = 0; i < Markers.Count && Markers[i].time <= time; i++)
                index = i;
            return index;
        }

        // 一步（start 那一刻 startLeft 那只脚落地，到 end 另一只脚落地）里阶段是 phase 的时刻，在片段范围内就加进去
        private static void AddTimes(float start, float end, bool startLeft, float phase, List<float> times)
        {
            if (end - start <= 1e-5f)
                return;
            float into = Mathf.Repeat(phase - (startLeft ? LeftDown : RightDown), 1f);   // 这一步开始后走了多少阶段
            if (into > 0.5f)
                return;   // 不在这一步里
            float time = start + (end - start) * (into / 0.5f);
            if (time >= 0f)
                times.Add(time);
        }
    }
}
