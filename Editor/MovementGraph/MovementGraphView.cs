using System;
using System.Collections.Generic;
using System.Linq;
using Universal3C.Controller;
using UnityEditor;
using UnityEditor.Experimental.GraphView;
using UnityEngine;
using UnityEngine.UIElements;

namespace Universal3C.EditorTools
{
    /// <summary>
    /// 移动状态机的图：节点是模式（ModeNode），线是 Transition（TransitionHandle）。
    /// 连线、点线选中、拖箭头这些通用的交互在 StateGraphView；这里管：载入 Mover、连上以后弹 Transition 列表、
    /// 右键菜单（添加模式、设为初始模式）、删除、存位置，还有运行时线上的流动效果
    /// </summary>
    public class MovementGraphView : StateGraphView
    {
        // ---------------- 运行时状态 ----------------

        private readonly MovementGraphWindow _window;
        private readonly Dictionary<MovementMode, ModeNode> _nodes = new Dictionary<MovementMode, ModeNode>();
        private Mover _mover;

        // 每条 Transition 最近一次被真实的角色触发的时间（编辑器时间），流动效果用
        private readonly Dictionary<MovementTransition, double> _firedAt = new Dictionary<MovementTransition, double>();
        private bool _flowing;   // 上一次检查时有没有线在流动（流动刚结束时再画一次，把最后的效果擦掉）

        // ---------------- 对外的方法 ----------------

        public MovementGraphView(MovementGraphWindow window) : base(window.OnGraphSelectionChanged)
        {
            _window = window;
        }

        public void Load(Mover mover)
        {
            if (_mover != null)
                _mover.TransitionTriggered -= OnTransitionTriggered;
            _mover = mover;
            if (_mover != null)
                _mover.TransitionTriggered += OnTransitionTriggered;
            // 触发记录跟着这次的 Transition 走：重建（进入 / 退出运行时、换角色）以后旧的对象都用不到了，清掉，不然每次运行都多攒一批
            _firedAt.Clear();
            ClearGraph();
            _nodes.Clear();
            if (mover == null)
                return;

            MovementMode start = StartMode();
            foreach (MovementMode mode in mover.GetComponents<MovementMode>())
            {
                var node = new ModeNode(mode, mode == start);
                // 节点自己挂右键菜单（只靠 GraphView 的右键菜单时，点在节点上收不到）
                node.AddManipulator(new ContextualMenuManipulator(e => BuildNodeMenu(e, node)));
                AddNode(node);
                _nodes[mode] = node;
            }

            // 同一对节点之间（同方向）的多条线，自动摆放时一条比一条离得远
            var pairCount = new Dictionary<(MovementMode, MovementMode), int>();
            IReadOnlyList<MovementTransition> transitions = mover.TransitionList;
            for (int i = 0; i < transitions.Count; i++)
            {
                MovementTransition t = transitions[i];
                if (t == null || t.FromMode == null || t.ToMode == null)
                    continue;
                if (!_nodes.TryGetValue(t.FromMode, out ModeNode fromNode) || !_nodes.TryGetValue(t.ToMode, out ModeNode toNode))
                    continue;
                pairCount.TryGetValue((t.FromMode, t.ToMode), out int n);
                pairCount[(t.FromMode, t.ToMode)] = n + 1;
                var handle = new TransitionHandle(i, t, fromNode, toNode, n, StoredBend(i));
                handle.AddManipulator(new ContextualMenuManipulator(e => BuildHandleMenu(e, handle)));
                AddHandle(handle);
            }
            FinishLoad();
        }

        /// <summary>第 index 条在图里有没有画出来（画不出来的在右边的总览里列）</summary>
        public bool IsDrawn(int index) => Handles.Any(h => h.Index == index);

        /// <summary>这条线距离最近一次触发过了多久（秒）；没触发过、或者已经超过流动时长，返回 -1</summary>
        public override float FlowAge(EdgeHandle handle)
        {
            if (!Application.isPlaying || !(handle is TransitionHandle th) || !_firedAt.TryGetValue(th.Transition, out double at))
                return -1f;
            float age = (float)(EditorApplication.timeSinceStartup - at);
            return age <= FlowDuration ? age : -1f;
        }

        /// <summary>有线正在流动时重画线条层；流动刚结束时再画一次，把最后的效果擦掉</summary>
        public void RepaintIfFlowing()
        {
            bool flowing = false;
            double now = EditorApplication.timeSinceStartup;
            foreach (double at in _firedAt.Values)
            {
                if (now - at <= FlowDuration)
                {
                    flowing = true;
                    break;
                }
            }
            if (flowing || _flowing)
                RepaintEdges();
            _flowing = flowing;
        }

        /// <summary>运行时当前模式的节点亮青色边框；current 是 null 时都不亮</summary>
        public void HighlightCurrent(MovementMode current)
        {
            foreach (ModeNode node in _nodes.Values)
                node.SetCurrent(node.Mode == current);
        }

        /// <summary>T 的所有具体子类（不含抽象类和泛型类），按名字排序：添加模式、连线菜单用</summary>
        private static IEnumerable<(Type type, string label)> ConcreteTypes<T>()
        {
            var groups = TypeCache.GetTypesDerivedFrom<T>()
                .Where(t => !t.IsAbstract && !t.IsGenericType)
                .GroupBy(t => t.Name).OrderBy(g => g.Key);
            foreach (var group in groups)
                foreach (Type type in group)
                    yield return (type, group.Count() == 1 ? type.Name : $"{type.FullName} ({type.Assembly.GetName().Name})");
        }

        // ---------------- 内部：载入 ----------------

        private void OnTransitionTriggered(MovementTransition t)
        {
            _firedAt[t] = EditorApplication.timeSinceStartup;
            RepaintEdges();
        }

        private MovementMode StartMode() =>
            new SerializedObject(_mover).FindProperty("startMode").objectReferenceValue as MovementMode;

        private Vector2 StoredBend(int index) =>
            new SerializedObject(_mover).FindProperty("transitions").GetArrayElementAtIndex(index)
                .FindPropertyRelative("graphBend").vector2Value;

        // ---------------- 连线 ----------------

        protected override bool HasTarget => _mover != null;

        protected override void OnConnected(GraphElement from, GraphElement to)
        {
            if (from is ModeNode a && to is ModeNode b)
                ShowTransitionMenu(a.Mode, b.Mode);
        }

        // 连线结束后弹出：上面是 A → B 方向能用的 Transition，下面是 B → A 方向能用的（Validate 通过的才列出来）。
        // 图里已经有的（同类型、同方向）是灰色，不能重复加
        private void ShowTransitionMenu(MovementMode a, MovementMode b)
        {
            var menu = new GenericMenu();
            AddDirection(menu, a, b);
            menu.AddSeparator("");
            AddDirection(menu, b, a);
            menu.ShowAsContext();
        }

        private void AddDirection(GenericMenu menu, MovementMode from, MovementMode to)
        {
            menu.AddDisabledItem(new GUIContent($"{ModeNode.ShortName(from)} → {ModeNode.ShortName(to)}"));
            bool any = false;
            foreach (var (type, name) in ConcreteTypes<MovementTransition>())
            {
                if (!type.IsDefined(typeof(SerializableAttribute), false) || type.GetConstructor(Type.EmptyTypes) == null)
                    continue;
                MovementTransition transition;
                try
                {
                    transition = (MovementTransition)Activator.CreateInstance(type);
                    if (!transition.Accepts(from, to))
                        continue;
                    transition.Connect(from, to);
                }
                catch (Exception ex)
                {
                    Debug.LogWarning($"跳过无法创建的过渡 {type.FullName}：{ex.GetBaseException().Message}");
                    continue;
                }
                any = true;
                bool exists = _mover.TransitionList.Any(t => t != null && t.GetType() == type && t.FromMode == from && t.ToMode == to);
                var label = new GUIContent($"　{name}" + (exists ? "（已经有了）" : ""));
                if (exists)
                    menu.AddDisabledItem(label);
                else
                    menu.AddItem(label, false, () => AddTransition(transition));
            }
            if (!any)
                menu.AddDisabledItem(new GUIContent("　（没有能用的 Transition）"));
        }

        private void AddTransition(MovementTransition transition)
        {
            var so = new SerializedObject(_mover);
            SerializedProperty list = so.FindProperty("transitions");
            list.arraySize++;
            list.GetArrayElementAtIndex(list.arraySize - 1).managedReferenceValue = transition;
            so.ApplyModifiedProperties();
            _window.Rebuild();
        }

        // ---------------- 右键菜单 ----------------

        // 空白处的右键菜单：添加模式。点在节点 / 箭头上时，由它们自己的菜单处理
        public override void BuildContextualMenu(ContextualMenuPopulateEvent evt)
        {
            if (_mover == null)
                return;
            var target = evt.target as VisualElement;
            if (target?.GetFirstOfType<ModeNode>() != null || target?.GetFirstOfType<TransitionHandle>() != null)
                return;
            Vector2 position = contentViewContainer.WorldToLocal(evt.mousePosition);
            // 同一种模式只能加一个（每个模式带 DisallowMultipleComponent）：已经有的显示成灰色
            foreach (var (type, name) in ConcreteTypes<MovementMode>())
            {
                bool exists = _mover.GetComponent(type) != null;
                evt.menu.AppendAction($"添加模式/{name}" + (exists ? "（已经有了）" : ""), _ => AddMode(type, position),
                    exists ? DropdownMenuAction.Status.Disabled : DropdownMenuAction.Status.Normal);
            }
        }

        private void BuildNodeMenu(ContextualMenuPopulateEvent evt, ModeNode node)
        {
            if (_mover == null)
                return;
            Vector2 position = contentViewContainer.WorldToLocal(evt.mousePosition);
            evt.menu.AppendAction("连线", _ => StartConnect(node, byDrag: false, position));
            evt.menu.AppendAction("设为初始模式", _ => SetStartMode(node.Mode));
            evt.menu.AppendSeparator();
            evt.menu.AppendAction("删除", _ => DeleteElement(node));
            evt.StopPropagation();
        }

        private void BuildHandleMenu(ContextualMenuPopulateEvent evt, TransitionHandle handle)
        {
            if (_mover == null)
                return;
            evt.menu.AppendAction("删除", _ => DeleteElement(handle));
            evt.StopPropagation();
        }

        private void AddMode(Type type, Vector2 position)
        {
            Undo.SetCurrentGroupName($"添加 {type.Name}");
            var mode = (MovementMode)Undo.AddComponent(_mover.gameObject, type);
            var so = new SerializedObject(mode);
            so.FindProperty("graphPosition").vector2Value = position;
            so.ApplyModifiedProperties();
            if (StartMode() == null)
                SetStartMode(mode);
            _window.Rebuild();
        }

        private void SetStartMode(MovementMode mode)
        {
            var so = new SerializedObject(_mover);
            so.FindProperty("startMode").objectReferenceValue = mode;
            so.ApplyModifiedProperties();
            _window.Rebuild();
        }

        // ---------------- 删除、移动 ----------------

        protected override void SaveBend(EdgeHandle handle, Vector2 bend)
        {
            var so = new SerializedObject(_mover);
            so.FindProperty("transitions").GetArrayElementAtIndex(handle.Index)
                .FindPropertyRelative("graphBend").vector2Value = bend;
            so.ApplyModifiedProperties();
        }

        // 删除线 → 从列表里移除那个 Transition；删除节点 → 移除模式组件，连同从它出发和指向它的 Transition
        protected override void RemoveElements(List<GraphElement> elements)
        {
            Undo.SetCurrentGroupName("删除");
            int group = Undo.GetCurrentGroup();

            var removedModes = new HashSet<MovementMode>(elements.OfType<ModeNode>().Select(n => n.Mode));
            var indices = new HashSet<int>(elements.OfType<EdgeHandle>().Select(h => h.Index));
            IReadOnlyList<MovementTransition> transitions = _mover.TransitionList;
            for (int i = 0; i < transitions.Count; i++)
            {
                MovementTransition t = transitions[i];
                if (t == null || removedModes.Contains(t.FromMode) || removedModes.Contains(t.ToMode))
                    indices.Add(i);
            }

            var so = new SerializedObject(_mover);
            SerializedProperty list = so.FindProperty("transitions");
            foreach (int i in indices.OrderByDescending(i => i))
                list.DeleteArrayElementAtIndex(i);
            SerializedProperty start = so.FindProperty("startMode");
            if (removedModes.Contains(start.objectReferenceValue as MovementMode))
                start.objectReferenceValue = null;
            so.ApplyModifiedProperties();

            foreach (MovementMode mode in removedModes)
                if (mode != null)
                    Undo.DestroyObjectImmediate(mode);

            Undo.CollapseUndoOperations(group);
            EditorApplication.delayCall += _window.Rebuild;
        }
    }
}
