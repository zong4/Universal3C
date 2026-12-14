using UnityEngine;

namespace Universal3C.World
{
    /// <summary>
    /// 灰盒物件的基类：按参数摆好已有的子物体（缩放、位置、显示 / 隐藏）和标注文字。
    /// - 编辑器里改参数立刻生效（OnValidate）；启用时（打开场景、运行开始）也摆一次，保证形状和文字一定是对的；不每帧检查
    /// - 只调整已有的子物体，不新建东西（数量会变的，比如台阶，是预先放好一批、多余的隐藏）
    /// - 编辑器里改了东西，会标记成已修改并记录 prefab 覆盖，场景才会保存下来
    /// 子类在 Apply 里用 Place / SetText / SetActive 摆放
    /// </summary>
    [ExecuteAlways]
    public abstract class GreyboxShape : MonoBehaviour
    {
        [Tooltip("可选的尺寸或角度标注，留空时只调整几何体")]
        [SerializeField] private GreyboxLabel label;

        // ---------------- Unity 生命周期 ----------------

        private void OnEnable() => Apply();

        // 不用 Update：场景里灰盒很多（几百个），每帧每个都 Apply 一遍（编辑器里拖东西时也是），白白浪费；
        // 运行时它们是静止的，Update 也只是空跑。改成参数变了（Inspector 修改、撤销、prefab 改动）才重新摆
#if UNITY_EDITOR
        private void OnValidate()
        {
            // OnValidate 里不能直接改子物体（SetActive 会报警告），推迟到这次编辑处理完以后；先减再加，同一帧改多次只摆一次
            UnityEditor.EditorApplication.delayCall -= ApplyDelayed;
            UnityEditor.EditorApplication.delayCall += ApplyDelayed;
        }
#endif

        // ---------------- 对外的方法 ----------------

        protected abstract void Apply();

        /// <summary>摆放子物体（本地坐标）。值没变就不写，避免场景一直被标记成已修改</summary>
        protected static void Place(Transform t, Vector3 position, Quaternion rotation, Vector3 scale)
        {
            if (t == null)
                return;
            bool changed = false;
            if (t.localPosition != position) { t.localPosition = position; changed = true; }
            if (t.localRotation != rotation) { t.localRotation = rotation; changed = true; }
            if (t.localScale != scale) { t.localScale = scale; changed = true; }
            if (changed)
                MarkChanged(t);
        }

        /// <summary>摆放标注文字：位置、朝向（文字正面朝 -forward 的反方向，即朝着看它的人）、内容、字号</summary>
        protected void SetText(Vector3 position, Quaternion rotation, string text, float fontSize)
        {
            if (label == null)
                return;
            Place(label.transform, position, rotation, Vector3.one);
            label.SetText(text, fontSize);
        }

        protected static void SetActive(GameObject go, bool active)
        {
            if (go == null || go.activeSelf == active)
                return;
            go.SetActive(active);
            MarkChanged(go);
        }

        /// <summary>编辑器里：标记成已修改，并记录 prefab 实例的覆盖，保证场景会保存这次改动</summary>
        protected internal static void MarkChanged(Object obj)
        {
#if UNITY_EDITOR
            if (Application.isPlaying)
                return;
            UnityEditor.EditorUtility.SetDirty(obj);
            if (UnityEditor.PrefabUtility.IsPartOfPrefabInstance(obj))
                UnityEditor.PrefabUtility.RecordPrefabInstancePropertyModifications(obj);
#endif
        }

        /// <summary>文字贴在一个面上：面的法线 normal（朝外），文字的"上"沿 up</summary>
        protected static Quaternion FaceRotation(Vector3 normal, Vector3 up) => Quaternion.LookRotation(-normal, up);

        // ---------------- 内部 ----------------

#if UNITY_EDITOR
        // OnValidate 推迟到这次编辑处理完以后调用
        private void ApplyDelayed()
        {
            if (this == null)   // 等待期间物体被删了
                return;
            Apply();
        }
#endif
    }
}
