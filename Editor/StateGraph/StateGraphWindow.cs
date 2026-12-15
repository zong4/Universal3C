using System.Linq;
using UnityEditor;
using UnityEditor.Experimental.GraphView;
using UnityEditor.UIElements;
using UnityEngine;
using UnityEngine.UIElements;

namespace Universal3C.EditorTools
{
    /// <summary>
    /// 状态机面板的窗口（移动状态机、相机状态机共用）：上面工具栏（物体名字、操作说明），左边是图，右边是参数面板。
    /// 这里管：找要编辑的对象（选中物体、进出运行时和重新加载以后按层级路径找回来、都没有时用场景里第一个）、
    /// 什么时候重建图（选中换了、撤销、层级变了、数据的签名变了）、运行时每 16 毫秒刷新一次（当前状态、流动效果）。
    /// 子类管：图是哪一种、怎么从选中的物体找到对象、签名算什么、右边画什么
    /// </summary>
    public abstract class StateGraphWindow<TTarget> : EditorWindow where TTarget : Component
    {
        // ---------------- 参数 ----------------

        // 记住对象在层级里的路径：进入 / 退出运行时脚本会重新加载，靠它重新找到对象
        [SerializeField] private string targetPath;

        // 图的视角（平移、缩放）。存在窗口上：进入 / 退出运行时脚本重新加载、图重建以后接着用，画面不跳。
        // 不存的话新建的图是默认视角（原点、缩放 1），先显示在别处，等 FrameAll 再挪回来
        [SerializeField] private bool hasView;
        [SerializeField] private Vector3 viewPosition;
        [SerializeField] private Vector3 viewScale = Vector3.one;

        // ---------------- 对外（属性、事件） ----------------

        /// <summary>正在编辑的对象，可能为空</summary>
        protected TTarget Target => _target;

        /// <summary>重建以后选中第几条线（重建会丢掉选中，子类在要重建之前设）；-1 表示不选</summary>
        protected int SelectAfterRebuild { get; set; } = -1;

        // ---------------- 运行时状态 ----------------

        private TTarget _target;
        private StateGraphView _graph;
        private Label _objectName;
        private IMGUIContainer _details;
        private Vector2 _detailsScroll;
        private int _signature;                   // 数据的签名，变了就重建
        private SerializedObject _targetObject;   // 右边编辑用的，缓存起来（IMGUI 每个事件都会画一次，不每次都新建）

        // ---------------- Unity 生命周期 ----------------

        protected virtual void OnEnable()
        {
            StateGraphView.AddStyleSheet(this);

            // 顶部工具栏：左边是物体名字，右边是操作说明
            var toolbar = new Toolbar();
            _objectName = new Label();
            _objectName.style.unityFontStyleAndWeight = FontStyle.Bold;
            _objectName.style.unityTextAlign = TextAnchor.MiddleLeft;
            _objectName.style.paddingLeft = 6;
            toolbar.Add(_objectName);
            toolbar.Add(new ToolbarButton(() => _graph.FrameAll()) { text = "全图" });
            toolbar.Add(new ToolbarSpacer { flex = true });
            var help = new Label(HelpText);
            help.tooltip = HelpText;
            help.style.flexShrink = 1;
            help.style.overflow = Overflow.Hidden;
            help.style.textOverflow = TextOverflow.Ellipsis;
            help.style.unityTextAlign = TextAnchor.MiddleRight;
            help.style.color = new Color(0.65f, 0.65f, 0.65f);
            help.style.paddingRight = 6;
            toolbar.Add(help);
            rootVisualElement.Add(toolbar);

            var split = new TwoPaneSplitView(1, 300, TwoPaneSplitViewOrientation.Horizontal);
            split.style.flexGrow = 1;
            _graph = CreateGraph();
            if (hasView)
                _graph.UpdateViewTransform(viewPosition, viewScale);
            _graph.viewTransformChanged = graph =>
            {
                hasView = true;
                viewPosition = graph.viewTransform.position;
                viewScale = graph.viewTransform.scale;
            };
            _details = new IMGUIContainer(DrawDetailsPanel);
            split.Add(_graph);
            split.Add(_details);
            rootVisualElement.Add(split);

            Selection.selectionChanged += OnSelectionChanged;
            Undo.undoRedoPerformed += Rebuild;
            EditorApplication.hierarchyChanged += OnHierarchyChanged;
            EditorApplication.playModeStateChanged += OnPlayModeChanged;
            Reacquire();
            OnSelectionChanged();
            if (_target == null)
                SetTarget(FindFirstObjectByType<TTarget>());
            // 存过视角就接着用（重新加载脚本、进入运行时都走这里）；第一次打开窗口才移到内容中间
            Rebuild(frame: !hasView);

            // 运行时约 60 帧刷新一次，流动效果才流畅（编辑时不用）
            _graph.schedule.Execute(() =>
            {
                if (Application.isPlaying && _target != null)
                    UpdatePlaying(_target);
            }).Every(16);
        }

        protected virtual void OnDisable()
        {
            Selection.selectionChanged -= OnSelectionChanged;
            Undo.undoRedoPerformed -= Rebuild;
            EditorApplication.hierarchyChanged -= OnHierarchyChanged;
            EditorApplication.playModeStateChanged -= OnPlayModeChanged;
            // 清空图（子类的图在这里退订对象的事件，不然面板关掉以后还会被回调）
            LoadGraph(null);
            _targetObject?.Dispose();
            _targetObject = null;
        }

        // 每秒 10 次：对象丢了（场景重新加载）就按路径找回来；数据的签名变了（比如在 Inspector 里改了）就重建
        private void OnInspectorUpdate()
        {
            if (_target == null && !string.IsNullOrEmpty(targetPath))
            {
                Reacquire();
                if (_target != null)
                {
                    Rebuild();   // 按路径找回来的还是同一个对象，视角不动
                    return;
                }
            }
            if (Signature() != _signature)
                Rebuild();
            if (Application.isPlaying)
                _details.MarkDirtyRepaint();
        }

        // ---------------- 对外的方法 ----------------

        /// <summary>重建图</summary>
        public void Rebuild() => Rebuild(false);

        /// <summary>重建图。frame = true 时，等节点摆好以后把视角移到内容中间（换了对象、第一次打开窗口用）；否则视角不动</summary>
        public void Rebuild(bool frame)
        {
            _objectName.text = _target != null ? _target.gameObject.name : EmptyHint;
            LoadGraph(_target);
            if (SelectAfterRebuild >= 0)
            {
                _graph.SelectEdge(SelectAfterRebuild);
                SelectAfterRebuild = -1;
            }
            if (frame)
                _graph.schedule.Execute(() => _graph.FrameAll()).ExecuteLater(30);
            _signature = Signature();
            _details.MarkDirtyRepaint();
        }

        /// <summary>图里选中的东西变了：右边的参数面板重画</summary>
        public void OnGraphSelectionChanged() => _details?.MarkDirtyRepaint();

        // ---------------- 子类实现 ----------------

        /// <summary>工具栏右边的操作说明</summary>
        protected abstract string HelpText { get; }

        /// <summary>没有对象时工具栏和右边显示的提示</summary>
        protected abstract string EmptyHint { get; }

        /// <summary>新建图（OnEnable 时调一次）</summary>
        protected abstract StateGraphView CreateGraph();

        /// <summary>把对象载入图（null = 清空）</summary>
        protected abstract void LoadGraph(TTarget target);

        /// <summary>选中的物体对应哪个对象；不对应时返回 null（保持原来的）</summary>
        protected abstract TTarget FromSelection(GameObject go);

        /// <summary>数据的签名：图上画的东西（节点、线、线上的字）变了它就要变，变了就重建</summary>
        protected abstract int ComputeSignature(TTarget target);

        /// <summary>右边的参数面板。selected 是图里选中的第一个元素（可能为空）；对象一定不为空</summary>
        protected abstract void DrawDetails(GraphElement selected);

        /// <summary>运行时每 16 毫秒调一次：亮当前状态、流动效果</summary>
        protected abstract void UpdatePlaying(TTarget target);

        /// <summary>重新选中正在编辑的对象时，要不要把视角移到内容中间</summary>
        protected virtual bool FrameOnReselect => false;

        // ---------------- 给子类用 ----------------

        /// <summary>对象的 SerializedObject（缓存的，用之前自己 Update）</summary>
        protected SerializedObject TargetObject()
        {
            if (_targetObject == null || _targetObject.targetObject != _target)
            {
                _targetObject?.Dispose();
                _targetObject = new SerializedObject(_target);
            }
            return _targetObject;
        }

        /// <summary>子类自己改了线上的字、没有重建：重新记一次签名，免得下一次检查又重建一遍</summary>
        protected void RefreshSignature() => _signature = Signature();

        // ---------------- 内部 ----------------

        private int Signature() => _target != null ? ComputeSignature(_target) : 0;

        // 选中别的对象就换过去；选中不对应的东西时保持原来的
        private void OnSelectionChanged()
        {
            GameObject go = Selection.activeGameObject;
            TTarget target = go != null ? FromSelection(go) : null;
            if (target != null && target != _target)
            {
                SetTarget(target);
                Rebuild(frame: true);
            }
            else if (target != null && FrameOnReselect)
            {
                _graph.FrameAll();
            }
        }

        // 层级变了（加、删、改名子物体，或者在 Inspector 里改了数据）：签名变了才重建
        private void OnHierarchyChanged()
        {
            if (Signature() != _signature)
                Rebuild();
        }

        // 进入 / 退出运行时以后，场景里的物体换了一批，按路径重新找。还是同一个对象，视角不动
        private void OnPlayModeChanged(PlayModeStateChange change)
        {
            if (change == PlayModeStateChange.EnteredPlayMode || change == PlayModeStateChange.EnteredEditMode)
            {
                Reacquire();
                Rebuild();
            }
        }

        private void SetTarget(TTarget target)
        {
            _target = target;
            targetPath = target != null ? PathOf(target.transform) : null;
        }

        private void Reacquire()
        {
            if (string.IsNullOrEmpty(targetPath))
                return;
            GameObject go = GameObject.Find(targetPath);
            TTarget target = go != null ? go.GetComponent<TTarget>() : null;
            if (target != null)
                _target = target;
        }

        private static string PathOf(Transform t) => t.parent == null ? "/" + t.name : PathOf(t.parent) + "/" + t.name;

        private void DrawDetailsPanel()
        {
            _detailsScroll = EditorGUILayout.BeginScrollView(_detailsScroll);
            if (_target == null)
                EditorGUILayout.HelpBox(EmptyHint, MessageType.Info);
            else
                DrawDetails(_graph.selection.OfType<GraphElement>().FirstOrDefault());
            EditorGUILayout.EndScrollView();
        }
    }
}
