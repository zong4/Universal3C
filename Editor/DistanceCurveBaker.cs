using System.Collections.Generic;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;
using Universal3C.Animation;

namespace Universal3C.EditorTools
{
    /// <summary>
    /// 给项目里所有距离曲线资源烘焙：对列出的每个片段（导入后的），逐帧读根运动，水平距离累加成曲线写回资源。
    ///
    /// 根运动从哪来：Humanoid 片段的根运动是身体重心（RootT 曲线）的移动，单位是归一化的，乘 humanScale 是米。
    /// 只取水平（x、z），竖直的起伏不算距离。
    ///
    /// 脚步标记：把片段逐帧采样到资源里设的模型上，看脚踝离它在片段里的最低点多高，从抬起变成落下的时刻记一个（见 BakeFootDown）。
    ///
    /// Cycle Offset：片段自己导入设置里的（Sprint 导出时设了 0.5），加上项目里 Animator Controller 的混合树里给它设的，
    /// 运行时读不到，算阶段要用。采样（SampleAnimation）不算片段的 Cycle Offset，标记的时刻是没偏移的。
    ///
    /// 给 batchmode 用（编辑器关着的时候）：
    ///   Unity.exe -batchmode -quit -projectPath &lt;项目&gt; -logFile &lt;日志&gt; -executeMethod Universal3C.EditorTools.DistanceCurveBaker.Run
    /// </summary>
    public static class DistanceCurveBaker
    {
        // ---------------- 类型和常量 ----------------

        private static readonly EditorCurveBinding RootX = EditorCurveBinding.FloatCurve("", typeof(Animator), "RootT.x");
        private static readonly EditorCurveBinding RootZ = EditorCurveBinding.FloatCurve("", typeof(Animator), "RootT.z");

        // 脚步标记：脚踝离这段片段里的最低点低于这个（米）算落下、高于另一个算抬起
        private const float FootDownHeight = 0.01f;   // 1 厘米：脚放平。3 厘米时脚跟还在往下落，标得早一两帧
        private const float FootUpHeight = 0.03f;     // 3 厘米：Walk_Stop 最后一步左脚只抬 5.6 厘米

        // ---------------- 对外的方法 ----------------

        public static void Run()
        {
            var cycleOffsets = CollectCycleOffsets();
            foreach (string guid in AssetDatabase.FindAssets("t:" + nameof(DistanceCurves)))
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                var asset = AssetDatabase.LoadAssetAtPath<DistanceCurves>(path);
                Animator model = CreatePoseModel(asset, path);
                foreach (DistanceCurves.Entry entry in asset.Entries)
                {
                    if (entry.clip == null)
                        continue;
                    entry.distance = Bake(entry.clip);
                    // 片段自己导入设置里的（采样不算它，标记的时刻是没偏移的）+ 混合树里的
                    entry.cycleOffset = AnimationUtility.GetAnimationClipSettings(entry.clip).cycleOffset
                                        + (cycleOffsets.TryGetValue(entry.clip, out float offset) ? offset : 0f);
                    string markers = $"\n  Cycle Offset {entry.cycleOffset:F2}";
                    if (model != null)
                    {
                        entry.leftFootDown = BakeFootDown(entry.clip, model, HumanBodyBones.LeftFoot, out string left);
                        entry.rightFootDown = BakeFootDown(entry.clip, model, HumanBodyBones.RightFoot, out string right);
                        markers += $"\n  左脚落地 {left}\n  右脚落地 {right}";
                    }
                    Debug.Log($"DistanceCurveBaker：{path} / {entry.clip.name}：{entry.clip.length:F3} 秒，" +
                              $"总距离 {DistanceMatching.TotalDistance(entry.distance):F3}（归一化）{markers}");
                }
                if (model != null)
                    Object.DestroyImmediate(model.gameObject);
                EditorUtility.SetDirty(asset);
            }
            AssetDatabase.SaveAssets();
        }

        // ---------------- 内部 ----------------

        // 项目里所有 Animator Controller 的混合树里，每个片段的 Cycle Offset（运行时读不到）。
        // 同一个片段在不同地方设了不同的值时报警告，用先找到的
        private static Dictionary<AnimationClip, float> CollectCycleOffsets()
        {
            var offsets = new Dictionary<AnimationClip, float>();
            foreach (string guid in AssetDatabase.FindAssets("t:AnimatorController"))
            {
                var controller = AssetDatabase.LoadAssetAtPath<AnimatorController>(AssetDatabase.GUIDToAssetPath(guid));
                if (controller == null)
                    continue;
                foreach (AnimatorControllerLayer layer in controller.layers)
                    CollectFromStateMachine(layer.stateMachine, offsets);
            }
            return offsets;
        }

        private static void CollectFromStateMachine(AnimatorStateMachine machine, Dictionary<AnimationClip, float> offsets)
        {
            foreach (ChildAnimatorState child in machine.states)
                CollectFromMotion(child.state.motion, offsets);
            foreach (ChildAnimatorStateMachine child in machine.stateMachines)
                CollectFromStateMachine(child.stateMachine, offsets);
        }

        private static void CollectFromMotion(Motion motion, Dictionary<AnimationClip, float> offsets)
        {
            if (!(motion is BlendTree tree))
                return;
            foreach (ChildMotion child in tree.children)
            {
                if (child.motion is AnimationClip clip)
                {
                    if (offsets.TryGetValue(clip, out float existing))
                    {
                        if (!Mathf.Approximately(existing, child.cycleOffset))
                            Debug.LogWarning($"DistanceCurveBaker：{clip.name} 在不同的混合树里 Cycle Offset 不一样（{existing}、{child.cycleOffset}），用 {existing}");
                    }
                    else
                        offsets[clip] = child.cycleOffset;
                }
                else
                    CollectFromMotion(child.motion, offsets);
            }
        }

        // 采样姿势用的模型实例（烘焙完删掉）。资源里没设、或者不是 Humanoid 时返回空
        private static Animator CreatePoseModel(DistanceCurves asset, string path)
        {
            if (asset.PoseModel == null)
            {
                Debug.LogWarning($"DistanceCurveBaker：{path} 没设 poseModel，不烘焙脚步标记");
                return null;
            }
            var instance = (GameObject)Object.Instantiate(asset.PoseModel);
            Animator animator = instance.GetComponent<Animator>();
            if (animator == null || animator.avatar == null || !animator.avatar.isHuman)
            {
                Debug.LogError($"DistanceCurveBaker：{path} 的 poseModel 不是 Humanoid 模型");
                Object.DestroyImmediate(instance);
                return null;
            }
            instance.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
            return animator;
        }

        // 一只脚落地的时刻（秒）。脚踝（Foot 骨骼）离它在这段片段里的最低点：
        // 低于 FootDownHeight 算落下，高于 FootUpHeight 算抬起（两条线防抖），从抬起变成落下的那一刻（帧之间按高度线性插值）记一个标记。
        // 循环片段先走一遍定结尾的状态，接到开头（开头那一刻落地也能记上）；不循环的开头已经踩着不算落地。
        // 脚一直不抬（高低差不到 FootUpHeight，比如待机）没有标记。report：给日志看的（时刻、帧号、高度范围）
        private static float[] BakeFootDown(AnimationClip clip, Animator model, HumanBodyBones bone, out string report)
        {
            Transform foot = model.GetBoneTransform(bone);
            int frames = Mathf.Max(1, Mathf.RoundToInt(clip.length * clip.frameRate));
            var heights = new float[frames + 1];
            for (int i = 0; i <= frames; i++)
            {
                clip.SampleAnimation(model.gameObject, clip.length * i / frames);
                heights[i] = foot.position.y;
            }
            float min = Mathf.Min(heights), max = Mathf.Max(heights);
            var times = new System.Collections.Generic.List<float>();
            if (max - min > FootUpHeight)
            {
                // 开头的状态：循环的按结尾（先走一遍），不循环的按第 0 帧
                bool down = heights[0] - min < FootDownHeight;
                if (clip.isLooping)
                    for (int i = 0; i <= frames; i++)
                        down = NextFootState(down, heights[i] - min);
                for (int i = 0; i <= frames; i++)
                {
                    float h = heights[i] - min;
                    bool next = NextFootState(down, h);
                    if (next && !down)
                    {
                        // 落下：在上一帧和这一帧之间找高度穿过 FootDownHeight 的时刻
                        float time = clip.length * i / frames;
                        if (i > 0)
                        {
                            float before = heights[i - 1] - min;
                            float t = before > h ? Mathf.InverseLerp(before, h, FootDownHeight) : 1f;
                            time = clip.length * (i - 1 + t) / frames;
                        }
                        if (clip.isLooping && time >= clip.length - 1e-4f)
                            time = 0f;   // 循环片段结尾和开头是同一刻
                        if (!times.Exists(x => Mathf.Abs(x - time) < 1e-4f))
                            times.Add(time);
                    }
                    down = next;
                }
            }
            times.Sort();
            var parts = new System.Text.StringBuilder();
            foreach (float t in times)
                parts.Append($"{t:F3}s（第 {t * clip.frameRate:F1} 帧） ");
            report = $"{(times.Count > 0 ? parts.ToString() : "无 ")}| 脚踝高 {min * 100f:F1}～{max * 100f:F1} cm";
            return times.ToArray();
        }

        // 脚的状态（true 是落下）按这一帧的高度（离最低点多高）往下走：两条线之间保持原来的
        private static bool NextFootState(bool down, float height)
        {
            if (height < FootDownHeight)
                return true;
            if (height > FootUpHeight)
                return false;
            return down;
        }

        // 每帧一个关键帧，线性
        private static AnimationCurve Bake(AnimationClip clip)
        {
            AnimationCurve x = AnimationUtility.GetEditorCurve(clip, RootX);
            AnimationCurve z = AnimationUtility.GetEditorCurve(clip, RootZ);
            var curve = new AnimationCurve();
            if (x == null || z == null)
            {
                Debug.LogError($"DistanceCurveBaker：{clip.name} 没有根运动曲线（RootT），不是 Humanoid 片段？");
                return curve;
            }

            int frames = Mathf.Max(1, Mathf.RoundToInt(clip.length * clip.frameRate));
            float distance = 0f;
            Vector2 previous = new Vector2(x.Evaluate(0f), z.Evaluate(0f));
            for (int i = 0; i <= frames; i++)
            {
                float t = clip.length * i / frames;
                var p = new Vector2(x.Evaluate(t), z.Evaluate(t));
                distance += Vector2.Distance(p, previous);
                previous = p;
                curve.AddKey(new Keyframe(t, distance));
            }
            SetLinear(curve);
            return curve;
        }

        private static void SetLinear(AnimationCurve curve)
        {
            for (int i = 0; i < curve.length; i++)
            {
                AnimationUtility.SetKeyLeftTangentMode(curve, i, AnimationUtility.TangentMode.Linear);
                AnimationUtility.SetKeyRightTangentMode(curve, i, AnimationUtility.TangentMode.Linear);
            }
        }
    }
}
