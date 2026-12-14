using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Universal3C.Controller;
using UnityEditor;
using UnityEditor.Experimental.GraphView;
using UnityEngine;

namespace Universal3C.EditorTools
{
    /// <summary>
    /// 移动状态机面板（菜单 Window → 3C → 移动状态机），样式参考 Animator 窗口。
    /// - 选中带移动驱动者的物体，自动列出它上面挂的移动模式（节点）和 Transition（带箭头的线）
    /// - 右键空白处"添加模式"：往物体上加对应的模式组件
    /// - 连线：Shift + 从节点拖到另一个节点松开，或者右键节点"连线"再点目标节点。松开后弹出列表：
    ///   上面是 A → B 方向能用的 Transition，下面是 B → A 方向能用的（Validate 通过）；图里已经有的是灰色
    /// - 线中间的箭头可以拖动，线跟着弯曲；点线或箭头选中这条 Transition，右边编辑参数，
    ///   下面列出同一个起点出发的所有 Transition，拖动排序（OrderList）
    /// - 选中节点：右边编辑模式的参数；右键节点"设为初始模式"（橙色）；Delete 删除节点或线
    /// - 运行时当前模式亮青色边框，刚触发的 Transition 线上有流动效果
    /// 所有修改都走 Unity 的 Undo，可以 Ctrl+Z。
    /// 分工：找 Mover、重建这些窗口的通用部分在 StateGraphWindow；这里管右边的参数面板；
    /// 图在 MovementGraphView（通用的连线、画线在 StateGraph 目录，和相机状态机共用）
    /// </summary>
    public class MovementGraphWindow : StateGraphWindow<Mover>
    {
        // ---------------- 运行时状态 ----------------

        private MovementGraphView _graph;
        private readonly List<MovementMode> _modeBuffer = new List<MovementMode>();
        private Editor _modeEditor;                   // 右边画模式参数用的 Inspector
        private readonly OrderList _orderList = new OrderList();

        // ---------------- Unity 生命周期 ----------------

        protected override void OnDisable()
        {
            base.OnDisable();
            if (_modeEditor != null)
                DestroyImmediate(_modeEditor);
        }

        // ---------------- 对外的方法 ----------------

        [MenuItem("Window/3C/移动状态机")]
        public static void Open() => GetWindow<MovementGraphWindow>("移动状态机");

        // ---------------- 窗口的通用部分（StateGraphWindow） ----------------

        protected override string HelpText => "右键空白：添加模式　·　右键节点 / Shift + 拖：连线　·　拖箭头：弯曲　·　Delete：删除";

        protected override string EmptyHint => "选中一个带 Mover 的物体（比如 Player）";

        protected override bool FrameOnReselect => true;

        protected override StateGraphView CreateGraph() => _graph = new MovementGraphView(this);

        protected override void LoadGraph(Mover target) => _graph.Load(target);

        protected override Mover FromSelection(GameObject go) => go.GetComponent<Mover>();

        // 模式数量和 Transition 数量，不分配内存
        protected override int ComputeSignature(Mover target)
        {
            target.GetComponents(_modeBuffer);
            return _modeBuffer.Count * 10007 + target.TransitionList.Count;
        }

        protected override void UpdatePlaying(Mover target)
        {
            _graph.HighlightCurrent(target.CurrentMode);
            _graph.RepaintIfFlowing();
        }

        // ---------------- 右边的参数面板 ----------------

        protected override void DrawDetails(GraphElement selected)
        {
            if (selected is TransitionHandle handle)
                // 拖动排序以后、图重建之前（delayCall），线上的 Index 还是挪之前的，那个位置现在是别的 Transition：用算好的新下标画，
                // 不然松手的那一下会闪成另一个 Transition 再切回来
                DrawTransition(SelectAfterRebuild >= 0 ? SelectAfterRebuild : handle.Index);
            else if (selected is ModeNode node && node.Mode != null)
                DrawMode(node.Mode);
            else
                DrawOverview();
        }

        // ---------------- 右边：总览（什么都没选） ----------------

        // 画不出来的 Transition：两端不全（模式在 Inspector 里被删了，没经过面板）、不是这个物体上的模式、类型丢了。
        // 图里看不到，运行时会报错并跳过，列出来可以删
        private void DrawOverview()
        {
            EditorGUILayout.HelpBox("点一条线（或线上的箭头），编辑这个 Transition 的参数；点一个节点，编辑这个模式的参数。", MessageType.Info);
            SerializedObject so = TargetObject();
            so.Update();
            SerializedProperty list = so.FindProperty("transitions");
            int remove = -1;
            bool header = false;
            for (int i = 0; i < list.arraySize; i++)
            {
                if (_graph.IsDrawn(i))
                    continue;
                if (!header)
                {
                    EditorGUILayout.Space();
                    EditorGUILayout.HelpBox("下面这些 Transition 在图里画不出来，运行时 Mover 会报错并跳过。" +
                                            "一般是模式没在面板里删（比如在 Inspector 里 Remove Component），连着它的线留下了。", MessageType.Warning);
                    header = true;
                }
                var t = list.GetArrayElementAtIndex(i).managedReferenceValue as MovementTransition;
                EditorGUILayout.BeginHorizontal();
                EditorGUILayout.LabelField($"{i + 1}. {Describe(t)}", EditorStyles.wordWrappedMiniLabel);
                if (GUILayout.Button("删除", GUILayout.Width(50)))
                    remove = i;
                EditorGUILayout.EndHorizontal();
            }
            if (remove >= 0)
            {
                list.DeleteArrayElementAtIndex(remove);
                EditorApplication.delayCall += Rebuild;
            }
            so.ApplyModifiedProperties();
        }

        // 画不出来的这条是什么、为什么画不出来
        private string Describe(MovementTransition t)
        {
            if (t == null)
                return "（类型丢了：Transition 的类被删了或者改了名）";
            string why = t.FromMode == null || t.ToMode == null ? "一端是空的，模式被删了"
                       : t.FromMode.gameObject != Target.gameObject || t.ToMode.gameObject != Target.gameObject ? "一端不是这个物体上的模式"
                       : "画不出来";
            return $"{t.GetType().Name}：{Name(t.FromMode)} → {Name(t.ToMode)}（{why}）";
        }

        private void DrawMode(MovementMode mode)
        {
            EditorGUILayout.LabelField(mode.GetType().Name, EditorStyles.boldLabel);
            Editor.CreateCachedEditor(mode, null, ref _modeEditor);
            _modeEditor.OnInspectorGUI();
        }

        private void DrawTransition(int index)
        {
            SerializedObject so = TargetObject();
            so.Update();
            SerializedProperty list = so.FindProperty("transitions");
            if (index >= list.arraySize)
                return;
            SerializedProperty element = list.GetArrayElementAtIndex(index);
            if (!(element.managedReferenceValue is MovementTransition t))
                return;

            EditorGUILayout.LabelField(t.GetType().Name, EditorStyles.boldLabel);
            EditorGUILayout.LabelField($"{Name(t.FromMode)} → {Name(t.ToMode)}");
            string error = t.Validate();
            if (error != null)
                EditorGUILayout.HelpBox(error, MessageType.Error);

            SerializedProperty disabled = element.FindPropertyRelative("disabled");
            disabled.boolValue = EditorGUILayout.Toggle(new GUIContent("停用", "不检查这条线。运行中也能切，对比两条线时用"), disabled.boolValue);

            EditorGUILayout.Space();
            EditorGUILayout.LabelField("参数", EditorStyles.miniBoldLabel);
            DrawOwnFields(element, t.GetType());

            // 同一个起点出发的 Transition：从上往下是检查顺序，拖动排序
            EditorGUILayout.Space();
            EditorGUILayout.LabelField($"{Name(t.FromMode)} 出发的 Transition（从上往下检查，第一个满足条件的触发；拖动排序）", EditorStyles.miniBoldLabel);
            List<int> siblings = Enumerable.Range(0, list.arraySize)
                .Where(i => list.GetArrayElementAtIndex(i).managedReferenceValue is MovementTransition o && o.FromMode == t.FromMode)
                .ToList();
            IReadOnlyList<MovementTransition> all = Target.TransitionList;
            (int from, int to)? move = _orderList.Draw(siblings, index,
                gi => gi < all.Count && all[gi] != null ? $"{all[gi].GetType().Name}  →  {Name(all[gi].ToMode)}{(all[gi].Disabled ? "（停用）" : "")}" : "（空）");
            EditorGUILayout.Space();
            bool resetShape = GUILayout.Button("线条恢复自动摆放");

            if (move is (int from, int to))
            {
                // 在整个 transitions 里挪：from 和 to 之间别的起点的 Transition 会跟着错一位，但它们自己之间的先后不变，
                // 顺序只在同一个起点之间有意义，所以不影响
                list.MoveArrayElement(from, to);
                so.ApplyModifiedProperties();
                SelectAfterRebuild = OrderList.IndexAfterMove(index, from, to);   // 重建以后接着选中原来那条（下标可能被挤动了）
                EditorApplication.delayCall += Rebuild;
                return;
            }
            if (resetShape)
            {
                element.FindPropertyRelative("graphBend").vector2Value = Vector2.zero;
                so.ApplyModifiedProperties();
                EditorApplication.delayCall += Rebuild;
                return;
            }
            so.ApplyModifiedProperties();
        }

        // Transition 自己的参数：只画子类里声明的字段（基类的 from / to 是线的两端，graphBend 是线的形状，不在这里改）。
        // 用 Next 不用 NextVisible：transitions 列表标了 HideInInspector，Unity 把隐藏标记传给了里面所有字段，
        // NextVisible 会一个都找不到；Next 会连 Unity 内部的属性一起走到，所以按子类的字段名筛
        private static void DrawOwnFields(SerializedProperty element, Type type)
        {
            HashSet<string> fields = OwnFields(type);
            bool any = false;
            SerializedProperty it = element.Copy();
            SerializedProperty end = element.GetEndProperty();
            bool enterChildren = true;
            while (it.Next(enterChildren) && !SerializedProperty.EqualContents(it, end))
            {
                enterChildren = false;
                if (!fields.Contains(it.name))
                    continue;
                EditorGUILayout.PropertyField(it, true);
                any = true;
            }
            if (!any)
                EditorGUILayout.LabelField("（没有参数）");
        }

        // Transition 子类自己声明的、会被序列化的字段名（不含 MovementTransition 基类的）
        private static HashSet<string> OwnFields(Type type)
        {
            var names = new HashSet<string>();
            const BindingFlags flags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;
            for (Type ty = type; ty != null && ty != typeof(MovementTransition); ty = ty.BaseType)
                foreach (FieldInfo f in ty.GetFields(flags))
                    if (!f.IsNotSerialized && (f.IsPublic || f.IsDefined(typeof(SerializeField), false)))
                        names.Add(f.Name);
            return names;
        }

        private static string Name(MovementMode mode) => mode != null ? mode.GetType().Name : "（空）";
    }
}
