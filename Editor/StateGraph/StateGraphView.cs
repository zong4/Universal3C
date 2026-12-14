using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.Experimental.GraphView;
using UnityEngine;
using UnityEngine.UIElements;

namespace Universal3C.EditorTools
{
    /// <summary>
    /// 状态机面板的图（移动状态机、相机状态机共用）：节点 + 带箭头的线。
    /// 线不用 GraphView 自带的端口和连线，自己画（EdgeLayer）。线中间的箭头（EdgeHandle）可以选中、拖动（线跟着弯曲）。
    /// 这里管通用的交互：缩放平移、连线（Shift + 从节点拖到另一个节点，或者右键节点「连线」再点目标）、点线选中、
    /// 拖箭头、选中变化通知窗口。节点和线代表什么、连上以后做什么、怎么存，由子类决定
    /// </summary>
    public abstract class StateGraphView : GraphView
    {
        // ---------------- 类型和常量 ----------------

        private const float PickDistance = 6f;   // 点线时，离线多近算点中（像素，按缩放换算）
        private const string StyleSheetPath = "StateGraph/StateGraph.uss";   // 相对 Editor 目录

        /// <summary>流动效果持续多久（秒）：线被触发以后，线上的流动这么久淡出</summary>
        public const float FlowDuration = 1.2f;

        // ---------------- 对外（属性、事件） ----------------

        /// <summary>正在连线的起点节点（没在连线时是 null），EdgeLayer 画连线中的那条线用</summary>
        public GraphElement ConnectFrom => _connectFrom;

        /// <summary>正在连线时鼠标的位置（内容坐标）</summary>
        public Vector2 ConnectMouse => _connectMouse;

        /// <summary>所有线上的箭头</summary>
        public IReadOnlyList<EdgeHandle> Handles => _handles;

        // ---------------- 运行时状态 ----------------

        private readonly Action _selectionChanged;   // 选中变了：通知窗口重画右边的参数面板
        private readonly List<GraphElement> _nodes = new List<GraphElement>();   // 能连线的节点
        private readonly List<EdgeHandle> _handles = new List<EdgeHandle>();
        private readonly EdgeLayer _edges;

        // 正在连线：起点节点，鼠标位置（内容坐标）；byDrag = Shift 拖出来的（松开时结束），否则是右键菜单开始的（点击时结束）
        private GraphElement _connectFrom;
        private Vector2 _connectMouse;
        private bool _connectByDrag;
        // 右键菜单开始的连线：左键按下先记下来，松开时才结束（按下时就弹菜单的话，松开会把菜单关掉）
        private bool _finishOnMouseUp;

        // ---------------- 对外的方法 ----------------

        protected StateGraphView(Action selectionChanged)
        {
            _selectionChanged = selectionChanged;
            style.flexGrow = 1;
            focusable = true;
            SetupZoom(ContentZoomer.DefaultMinScale, ContentZoomer.DefaultMaxScale);
            this.AddManipulator(new ContentDragger());
            this.AddManipulator(new SelectionDragger());
            this.AddManipulator(new RectangleSelector());
            var grid = new GridBackground();
            Insert(0, grid);
            grid.StretchToParentSize();

            // 线画在节点下面
            _edges = new EdgeLayer(this);
            contentViewContainer.Insert(0, _edges);

            RegisterCallback<MouseDownEvent>(OnMouseDown, TrickleDown.TrickleDown);
            RegisterCallback<MouseMoveEvent>(OnMouseMove, TrickleDown.TrickleDown);
            RegisterCallback<MouseUpEvent>(OnMouseUp, TrickleDown.TrickleDown);
            RegisterCallback<KeyDownEvent>(e =>
            {
                if (e.keyCode == KeyCode.Escape)
                    CancelConnect();
            });
            graphViewChanged = OnGraphViewChanged;
        }

        /// <summary>给窗口加上网格背景的样式表（按窗口脚本的位置找 Editor 目录，包挪到哪里都不用改路径）</summary>
        public static void AddStyleSheet(EditorWindow window)
        {
            string scriptDir = System.IO.Path.GetDirectoryName(AssetDatabase.GetAssetPath(MonoScript.FromScriptableObject(window)));
            string editorDir = System.IO.Path.GetDirectoryName(scriptDir).Replace('\\', '/');
            var styleSheet = AssetDatabase.LoadAssetAtPath<StyleSheet>(editorDir + "/" + StyleSheetPath);
            if (styleSheet != null)
                window.rootVisualElement.styleSheets.Add(styleSheet);
        }

        /// <summary>选中下标是 index 的那条线（重建以后接着选中原来那条）</summary>
        public void SelectEdge(int index)
        {
            EdgeHandle handle = _handles.FirstOrDefault(h => h.Index == index);
            if (handle == null)
                return;
            ClearSelection();
            AddToSelection(handle);
        }

        /// <summary>这条线距离最近一次触发过了多久（秒）；没触发过、或者已经超过流动时长，返回 -1。默认没有流动效果</summary>
        public virtual float FlowAge(EdgeHandle handle) => -1f;

        // ---------------- 子类实现 ----------------

        /// <summary>现在有没有在编辑的对象；没有时不响应鼠标、不保存</summary>
        protected abstract bool HasTarget { get; }

        /// <summary>连线结束：从 from 连到了 to（两个不同的节点）</summary>
        protected abstract void OnConnected(GraphElement from, GraphElement to);

        /// <summary>箭头被拖动过：把线的形状存起来（bend 不会是 (0, 0)，(0, 0) 表示自动摆放）</summary>
        protected abstract void SaveBend(EdgeHandle handle, Vector2 bend);

        /// <summary>要删除这些元素（Delete 键、右键「删除」）：从数据里删掉，然后重建</summary>
        protected abstract void RemoveElements(List<GraphElement> elements);

        // ---------------- 给子类用：载入 ----------------

        /// <summary>清空图（重建前调用）</summary>
        protected void ClearGraph()
        {
            CancelConnect();
            graphViewChanged = null;
            DeleteElements(graphElements.ToList());
            graphViewChanged = OnGraphViewChanged;
            _nodes.Clear();
            _handles.Clear();
            _edges.MarkDirtyRepaint();
        }

        /// <summary>加一个能连线的节点（节点移动时，线上的箭头跟着走）</summary>
        protected void AddNode(GraphElement node)
        {
            node.RegisterCallback<GeometryChangedEvent>(_ => OnNodeMoved());
            AddElement(node);
            _nodes.Add(node);
        }

        /// <summary>加一条线上的箭头</summary>
        protected void AddHandle(EdgeHandle handle)
        {
            handle.RegisterCallback<GeometryChangedEvent>(_ =>
            {
                handle.OnMoved();
                _edges.MarkDirtyRepaint();
            });
            AddElement(handle);
            _handles.Add(handle);
        }

        /// <summary>节点和线都加完了：摆好箭头，把线层放回最下面（GraphView 新建节点层时会插到最前面，把线层压在上面）</summary>
        protected void FinishLoad()
        {
            RefreshHandles(skipSelected: false);
            _edges.SendToBack();
            _edges.MarkDirtyRepaint();
        }

        protected void RepaintEdges() => _edges.MarkDirtyRepaint();

        /// <summary>开始连线（右键节点「连线」用 byDrag = false：之后左键点目标节点结束）</summary>
        protected void StartConnect(GraphElement from, bool byDrag, Vector2 contentPosition)
        {
            _connectFrom = from;
            _connectByDrag = byDrag;
            _finishOnMouseUp = false;
            _connectMouse = contentPosition;
            Focus();
            _edges.MarkDirtyRepaint();
        }

        /// <summary>选中这个元素，然后走 GraphView 的删除（右键菜单「删除」用）</summary>
        protected void DeleteElement(GraphElement element)
        {
            ClearSelection();
            AddToSelection(element);
            DeleteSelection();
        }

        // ---------------- 选中变化：通知窗口 ----------------

        public override void AddToSelection(ISelectable selectable)
        {
            base.AddToSelection(selectable);
            _selectionChanged?.Invoke();
            _edges?.MarkDirtyRepaint();
        }

        public override void RemoveFromSelection(ISelectable selectable)
        {
            base.RemoveFromSelection(selectable);
            _selectionChanged?.Invoke();
            _edges?.MarkDirtyRepaint();
        }

        public override void ClearSelection()
        {
            base.ClearSelection();
            _selectionChanged?.Invoke();
            _edges?.MarkDirtyRepaint();
        }

        // ---------------- 内部：箭头跟着节点走 ----------------

        // 节点移动时，线上的箭头跟着走（正在被拖的箭头除外）
        private void OnNodeMoved()
        {
            RefreshHandles(skipSelected: true);
            _edges.MarkDirtyRepaint();
        }

        private void RefreshHandles(bool skipSelected)
        {
            foreach (EdgeHandle handle in _handles)
                if (!(skipSelected && handle.selected))
                    handle.PlaceAtBend();
        }

        // ---------------- 内部：鼠标（连线、点线选中） ----------------

        private GraphElement NodeAt(Vector2 contentPosition) =>
            _nodes.FirstOrDefault(n => n.GetPosition().Contains(contentPosition));

        private EdgeHandle LineAt(Vector2 contentPosition)
        {
            EdgeHandle best = null;
            float bestDistance = PickDistance / Mathf.Max(viewTransform.scale.x, 0.1f);
            foreach (EdgeHandle handle in _handles)
            {
                float d = handle.DistanceToLine(contentPosition);
                if (d < bestDistance)
                {
                    bestDistance = d;
                    best = handle;
                }
            }
            return best;
        }

        private void CancelConnect()
        {
            if (_connectFrom == null)
                return;
            _connectFrom = null;
            _edges?.MarkDirtyRepaint();
        }

        private void FinishConnect(Vector2 contentPosition)
        {
            GraphElement from = _connectFrom;
            CancelConnect();
            GraphElement to = NodeAt(contentPosition);
            if (from != null && to != null && to != from)
                OnConnected(from, to);
        }

        private void OnMouseDown(MouseDownEvent evt)
        {
            if (!HasTarget)
                return;
            Vector2 p = contentViewContainer.WorldToLocal(evt.mousePosition);

            if (_connectFrom != null && !_connectByDrag)
            {
                // 右键菜单开始的连线：左键点目标节点结束（松开时），其他键取消
                if (evt.button == 0)
                    _finishOnMouseUp = true;
                else
                    CancelConnect();
                evt.StopImmediatePropagation();
                return;
            }

            if (evt.button != 0)
                return;

            // Shift + 左键按在节点上：开始拖线（不拖动节点）
            GraphElement node = NodeAt(p);
            if (evt.shiftKey && node != null)
            {
                StartConnect(node, byDrag: true, p);
                evt.StopImmediatePropagation();
                return;
            }

            // 点在空白处、离某条线很近：选中那条线
            if (node == null && !(evt.target is EdgeHandle))
            {
                EdgeHandle line = LineAt(p);
                if (line != null)
                {
                    ClearSelection();
                    AddToSelection(line);
                    evt.StopImmediatePropagation();
                }
            }
        }

        private void OnMouseMove(MouseMoveEvent evt)
        {
            if (_connectFrom == null)
                return;
            _connectMouse = contentViewContainer.WorldToLocal(evt.mousePosition);
            _edges.MarkDirtyRepaint();
        }

        private void OnMouseUp(MouseUpEvent evt)
        {
            if (_connectFrom == null || !(_connectByDrag || _finishOnMouseUp))
                return;
            FinishConnect(contentViewContainer.WorldToLocal(evt.mousePosition));
            evt.StopImmediatePropagation();
        }

        // ---------------- 内部：删除、移动 ----------------

        private GraphViewChange OnGraphViewChanged(GraphViewChange change)
        {
            if (!HasTarget)
                return change;

            if (change.elementsToRemove != null && change.elementsToRemove.Count > 0)
                RemoveElements(change.elementsToRemove);

            if (change.movedElements != null)
            {
                foreach (GraphElement element in change.movedElements)
                {
                    if (element is EdgeHandle handle)
                    {
                        Vector2 bend = handle.GetPosition().center - handle.Midpoint;
                        if (bend == Vector2.zero)
                            bend = new Vector2(0.01f, 0f);   // (0, 0) 表示自动摆放，拖到正中间时稍微错开一点
                        handle.Bend = bend;
                        SaveBend(handle, bend);
                    }
                    else if (element is StateNode node)
                    {
                        node.SavePosition();
                    }
                }
                RefreshHandles(skipSelected: false);
                _edges.MarkDirtyRepaint();
            }
            return change;
        }
    }
}
