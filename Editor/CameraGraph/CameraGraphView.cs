using System.Collections.Generic;
using System.Linq;
using Universal3C.Cameras;
using UnityEditor;
using UnityEditor.Experimental.GraphView;
using UnityEngine;
using UnityEngine.UIElements;

namespace Universal3C.EditorTools
{
    /// <summary>
    /// 相机状态机的图：节点是 Director 下面的 Rig，加一个「任何 Rig」节点；线是 Director 的 transitions 表里的一条
    /// （从哪个 Rig → 到哪个 Rig，过渡多久、震不震）。数据就是那张表，这里只是换一种方式编辑，Director 的规则不变。
    /// - 连线（Shift + 拖，或者右键节点「连线」）：加一条，过渡时长先用 defaultBlendTime；同一对已经有了就选中那条
    /// - 右键空白处「新建 Rig」，右键节点「设为默认 Rig」「删除 Rig」（连同引用它的线一起删）；拖动节点，位置存在 Rig 上
    /// - 一对 from → to 只有一条，不分先后（Director 取对得上的里面最具体的）；重复的只画第一条
    /// - 表里 from 和 to 一样的（比如两头都是空）、引用丢了的、不是这个 Director 下面的 Rig、重复的：画不出来，在右边的总览里列出
    /// 通用的连线、画线、拖箭头在 StateGraphView
    /// </summary>
    public class CameraGraphView : StateGraphView
    {
        // ---------------- 运行时状态 ----------------

        private readonly CameraGraphWindow _window;
        private readonly Dictionary<CameraRig, RigNode> _nodes = new Dictionary<CameraRig, RigNode>();
        private AnyNode _any;
        private CameraDirector _director;

        // ---------------- 对外的方法 ----------------

        public CameraGraphView(CameraGraphWindow window) : base(window.OnGraphSelectionChanged)
        {
            _window = window;
        }

        public void Load(CameraDirector director)
        {
            _director = director;
            ClearGraph();
            _nodes.Clear();
            _any = null;
            if (director == null)
                return;

            CameraRig defaultRig = DefaultRig();
            foreach (CameraRig rig in director.GetComponentsInChildren<CameraRig>(true))
            {
                var node = new RigNode(rig, rig == defaultRig);
                node.AddManipulator(new ContextualMenuManipulator(e => BuildNodeMenu(e, node)));
                AddNode(node);
                _nodes[rig] = node;
            }
            _any = new AnyNode(director);
            _any.AddManipulator(new ContextualMenuManipulator(e => BuildAnyMenu(e, _any)));
            AddNode(_any);

            // 一对 from → to 只画第一条（重复的 Director 也只用第一条，在总览里列出来）
            var drawn = new HashSet<(GraphElement, GraphElement)>();
            SerializedProperty list = new SerializedObject(director).FindProperty("transitions");
            for (int i = 0; i < list.arraySize; i++)
            {
                SerializedProperty element = list.GetArrayElementAtIndex(i);
                GraphElement from = Endpoint(element.FindPropertyRelative("from"));
                GraphElement to = Endpoint(element.FindPropertyRelative("to"));
                if (from == null || to == null || from == to || !drawn.Add((from, to)))
                    continue;
                var handle = new EdgeHandle(i, from, to, 0, element.FindPropertyRelative("graphBend").vector2Value, EdgeLabel(element));
                handle.AddManipulator(new ContextualMenuManipulator(e => BuildHandleMenu(e, handle)));
                AddHandle(handle);
            }
            FinishLoad();
        }

        /// <summary>第 index 条在图里有没有画出来（画不出来的在右边的总览里列）</summary>
        public bool IsDrawn(int index) => Handles.Any(h => h.Index == index);

        /// <summary>线旁边的字：过渡时长，震的话加上「震动」</summary>
        public static string EdgeLabel(SerializedProperty element)
        {
            string text = $"{element.FindPropertyRelative("blendTime").floatValue:0.##} 秒";
            if (element.FindPropertyRelative("shakeAmplitude").floatValue > 0f)
                text += " · 震动";
            return text;
        }

        /// <summary>参数改了：重新写每条线旁边的字（不重建，选中的线不丢）</summary>
        public void RefreshLabels()
        {
            if (_director == null)
                return;
            SerializedProperty list = new SerializedObject(_director).FindProperty("transitions");
            foreach (EdgeHandle handle in Handles)
                if (handle.Index < list.arraySize)
                    handle.SetLabel(EdgeLabel(list.GetArrayElementAtIndex(handle.Index)));
        }

        public void RefreshModes()
        {
            foreach (RigNode node in _nodes.Values)
                node.RefreshModes();
        }

        public void HighlightCurrent(CameraRig current)
        {
            foreach (RigNode node in _nodes.Values)
                node.SetCurrent(node.Rig == current);
        }

        // ---------------- 内部：载入 ----------------

        // 线的一端：空 = 「任何 Rig」节点；引用丢了（Rig 被删了）、不是这个 Director 下面的 Rig：null（画不出来）
        private GraphElement Endpoint(SerializedProperty rigProperty)
        {
            var rig = rigProperty.objectReferenceValue as CameraRig;
            if (rig != null)
                return _nodes.TryGetValue(rig, out RigNode node) ? node : null;
            return rigProperty.objectReferenceInstanceIDValue == 0 ? _any : null;
        }

        // 和 Director 的规则一样：defaultRig 为空时用第一个子物体上的 Rig
        private CameraRig DefaultRig()
        {
            var rig = new SerializedObject(_director).FindProperty("defaultRig").objectReferenceValue as CameraRig;
            return rig != null ? rig : _director.GetComponentsInChildren<CameraRig>(true).FirstOrDefault();
        }

        // ---------------- 连线 ----------------

        protected override bool HasTarget => _director != null;

        // 连上：同一对（同方向）已经有了就选中那条，没有就在表的最后加一条
        protected override void OnConnected(GraphElement from, GraphElement to)
        {
            CameraRig fromRig = (from as RigNode)?.Rig;
            CameraRig toRig = (to as RigNode)?.Rig;
            var so = new SerializedObject(_director);
            SerializedProperty list = so.FindProperty("transitions");
            for (int i = 0; i < list.arraySize; i++)
            {
                SerializedProperty e = list.GetArrayElementAtIndex(i);
                if (e.FindPropertyRelative("from").objectReferenceValue == fromRig && e.FindPropertyRelative("to").objectReferenceValue == toRig)
                {
                    SelectEdge(i);
                    return;
                }
            }

            // arraySize++ 会把最后一条的值抄过来，所有字段都重新设
            list.arraySize++;
            int index = list.arraySize - 1;
            SerializedProperty element = list.GetArrayElementAtIndex(index);
            element.FindPropertyRelative("from").objectReferenceValue = fromRig;
            element.FindPropertyRelative("to").objectReferenceValue = toRig;
            element.FindPropertyRelative("blendTime").floatValue = so.FindProperty("defaultBlendTime").floatValue;
            element.FindPropertyRelative("shakeAmplitude").floatValue = 0f;
            element.FindPropertyRelative("shakeDuration").floatValue = 0f;
            element.FindPropertyRelative("graphBend").vector2Value = Vector2.zero;
            so.ApplyModifiedProperties();
            _window.Rebuild();
            SelectEdge(index);
        }

        // ---------------- 右键菜单 ----------------

        // 空白处：新建 Rig。点在节点 / 箭头上时，由它们自己的菜单处理
        public override void BuildContextualMenu(ContextualMenuPopulateEvent evt)
        {
            if (_director == null)
                return;
            var target = evt.target as VisualElement;
            if (target?.GetFirstOfType<RigNode>() != null || target?.GetFirstOfType<AnyNode>() != null || target?.GetFirstOfType<EdgeHandle>() != null)
                return;
            Vector2 p = contentViewContainer.WorldToLocal(evt.mousePosition);
            evt.menu.AppendAction("新建 Rig", _ =>
            {
                CameraRig rig = _director.CreateRig();
                var so = new SerializedObject(rig);
                so.FindProperty("graphPosition").vector2Value = p;
                so.ApplyModifiedProperties();
                _window.Rebuild();
            });
        }

        private void BuildNodeMenu(ContextualMenuPopulateEvent evt, RigNode node)
        {
            Vector2 position = contentViewContainer.WorldToLocal(evt.mousePosition);
            evt.menu.AppendAction("连线", _ => StartConnect(node, byDrag: false, position));
            evt.menu.AppendAction("设为默认 Rig", _ =>
            {
                var so = new SerializedObject(_director);
                so.FindProperty("defaultRig").objectReferenceValue = node.Rig;
                so.ApplyModifiedProperties();
                _window.Rebuild();
            });
            evt.menu.AppendAction("在 Hierarchy 里选中", _ => Selection.activeGameObject = node.Rig.gameObject);
            evt.menu.AppendSeparator();
            evt.menu.AppendAction("删除 Rig", _ => DeleteRig(node.Rig));
            evt.StopPropagation();
        }

        private void BuildAnyMenu(ContextualMenuPopulateEvent evt, AnyNode node)
        {
            Vector2 position = contentViewContainer.WorldToLocal(evt.mousePosition);
            evt.menu.AppendAction("连线", _ => StartConnect(node, byDrag: false, position));
            evt.StopPropagation();
        }

        private void BuildHandleMenu(ContextualMenuPopulateEvent evt, EdgeHandle handle)
        {
            evt.menu.AppendAction("删除", _ => DeleteElement(handle));
            evt.StopPropagation();
        }

        // 删 Rig 连同引用它的线：不删的话引用丢了，Director 会把空的 from / to 当成「任何 Rig」，线的意思就变了
        private void DeleteRig(CameraRig rig)
        {
            Undo.SetCurrentGroupName("删除 Rig");
            int group = Undo.GetCurrentGroup();
            var so = new SerializedObject(_director);
            SerializedProperty list = so.FindProperty("transitions");
            for (int i = list.arraySize - 1; i >= 0; i--)
            {
                SerializedProperty e = list.GetArrayElementAtIndex(i);
                if (e.FindPropertyRelative("from").objectReferenceValue == rig || e.FindPropertyRelative("to").objectReferenceValue == rig)
                    list.DeleteArrayElementAtIndex(i);
            }
            SerializedProperty defaultRig = so.FindProperty("defaultRig");
            if (defaultRig.objectReferenceValue == rig)
                defaultRig.objectReferenceValue = null;
            so.ApplyModifiedProperties();
            Undo.DestroyObjectImmediate(rig.gameObject);
            Undo.CollapseUndoOperations(group);
            _window.Rebuild();
        }

        // ---------------- 删除、移动 ----------------

        protected override void SaveBend(EdgeHandle handle, Vector2 bend)
        {
            var so = new SerializedObject(_director);
            so.FindProperty("transitions").GetArrayElementAtIndex(handle.Index)
                .FindPropertyRelative("graphBend").vector2Value = bend;
            so.ApplyModifiedProperties();
        }

        // 只有线能删（节点没有 Deletable，Rig 用右键菜单「删除 Rig」删）
        protected override void RemoveElements(List<GraphElement> elements)
        {
            var indices = elements.OfType<EdgeHandle>().Select(h => h.Index).OrderByDescending(i => i).ToList();
            if (indices.Count == 0)
                return;
            var so = new SerializedObject(_director);
            SerializedProperty list = so.FindProperty("transitions");
            foreach (int i in indices)
                list.DeleteArrayElementAtIndex(i);
            so.ApplyModifiedProperties();
            EditorApplication.delayCall += _window.Rebuild;
        }
    }
}
