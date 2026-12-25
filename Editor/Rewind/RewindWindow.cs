using System;
using System.Collections.Generic;
using Universal3C.Tools;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;
using UnityEngine.Rendering;
using Frame = Universal3C.Tools.RewindRecorder.Frame;

namespace Universal3C.EditorTools
{
    /// <summary>
    /// 回放调试窗口（菜单 Window → 3C → 回放），参考 UE 的 Rewind Debugger。配合场景里的录制组件用，运行时一直在录。
    /// - 在时间轴上点、拖：暂停，角色和镜头摆成那一帧的样子；鼠标指着哪里，提示框显示那里的内容
    /// - 选区：Shift + 拖，或者双击一段（比如一次过场）。显示它多长，播放时在里面循环
    /// - 轨道：移动模式、动画状态、镜头的 Rig（灰的是过渡中）、触发的 Transition、速度、镜头离要求的朝向多少度
    /// - 快捷键写在按钮的提示里
    /// </summary>
    public class RewindWindow : EditorWindow
    {
        // ---------------- 类型和常量 ----------------

        // 分段显示的轨道，从上往下
        private enum Track
        {
            Mode,
            Animation,
            Rig,
        }

        // 时间轴各行的位置，相对时间轴的左上角
        private struct Layout
        {
            public float Width;
            public float Height;

            // 剩下的高度两张曲线图平分
            public float GraphHeight => (Height - Speed) * 0.5f;
            public float Events => RulerHeight + RowHeight * TrackCount;
            public float Speed => Events + EventHeight;
            public float Camera => Speed + GraphHeight;
            public Rect SpeedRect => new Rect(0f, Speed, Width, GraphHeight);
            public Rect CameraRect => new Rect(0f, Camera, Width, GraphHeight);

            public static float TrackY(Track track) => RulerHeight + RowHeight * (int)track;
        }

        private const int TrackCount = 3;
        private const float LabelWidth = 76f;
        private const float RulerHeight = 20f;
        private const float RowHeight = 22f;
        private const int EventRows = 3;   // 事件的名字错开成几行
        private const float EventRowHeight = 17f;
        private const float EventHeight = EventRows * EventRowHeight + 3f;
        private const float MinGraphHeight = 60f;
        private const float MinViewLength = 0.2f;
        private const float MaxViewLength = 60f;
        private const float MinAngleRange = 30f;   // 角度的曲线图上下至少到多少度
        private const int BigStep = 10;            // 按住 Shift 一次走几帧

        private static readonly float[] Speeds = { 0.05f, 0.1f, 0.25f, 0.5f, 1f };
        private static readonly string[] SpeedNames = { "0.05×", "0.1×", "0.25×", "0.5×", "1×" };
        private static readonly string[] TrackNames = { "模式", "动画", "镜头" };
        private static readonly Color HorizontalColor = new Color(0.3f, 0.9f, 1f);
        private static readonly Color VerticalColor = new Color(1f, 0.65f, 0.2f);
        private static readonly Color AngleColor = new Color(0.6f, 1f, 0.4f);
        private static readonly Color SelectionColor = new Color(0.3f, 0.6f, 1f);

        // ---------------- 运行时状态 ----------------

        private RewindRecorder _recorder;
        private float _viewStart;          // 时间轴左端的时间
        private float _viewLength = 10f;   // 时间轴一共显示多少秒
        private bool _playing;
        private int _speed = 1;
        private float _playTime;           // 播放到哪
        private double _lastUpdate;
        private bool _hasSelection;
        private float _selectionFrom;      // 选区的两头（时间），开始拖的那头在前，不分大小
        private float _selectionTo;
        private bool _selecting;           // 这次拖动是在拉选区
        private Vector2 _detailsScroll;
        [SerializeField] private bool showCamera;
        private bool _largeCamera;
        private RenderTexture _preview;
        private Frame _previewFrame;
        private bool _previewIsReplay;
        private double _nextLiveRender;
        private readonly RenderPipeline.StandardRequest _request = new RenderPipeline.StandardRequest();
        private readonly Dictionary<int, string> _stateNames = new Dictionary<int, string>();
        private readonly List<Vector3> _points = new List<Vector3>();    // 画曲线用（复用）
        private readonly float[] _eventRowEnds = new float[EventRows];   // 每行事件名字写到哪了（复用）

        // ---------------- Unity 生命周期 ----------------

        private void OnEnable() => wantsMouseMove = true;   // 鼠标移动时刷新提示框

        private void OnDisable() => ReleasePreview();

        private void Update()
        {
            float dt = (float)(EditorApplication.timeSinceStartup - _lastUpdate);
            _lastUpdate = EditorApplication.timeSinceStartup;
            if (!FindRecorder() || Frames.Count == 0)
            {
                ReleasePreview();
                return;
            }

            if (!EditorApplication.isPaused)
            {
                _playing = false;
                _viewStart = LastTime - _viewLength;   // 运行时跟着最新的
                Repaint();
            }
            else if (_playing)
                UpdatePlaying(dt);
            UpdatePreview();
        }

        private void OnGUI()
        {
            if (!EditorApplication.isPlaying)
            {
                EditorGUILayout.HelpBox("运行游戏以后自动开始录。按 F9（或 Unity 的暂停）暂停，在这里拖时间轴回看。", MessageType.Info);
                return;
            }
            if (!FindRecorder() || Frames.Count == 0)
            {
                EditorGUILayout.HelpBox("场景里没有 RewindRecorder，或者还没录到东西。", MessageType.Warning);
                return;
            }

            HandleKeys();
            DrawToolbar();
            float minHeight = RulerHeight + RowHeight * TrackCount + EventHeight + MinGraphHeight * 2f;
            Rect rect = GUILayoutUtility.GetRect(100f, minHeight, GUILayout.ExpandWidth(true), GUILayout.ExpandHeight(true));
            if (showCamera)
            {
                float width = _largeCamera ? rect.width : rect.width * 0.38f;
                // 底部停靠时，窗口可能比时间轴的最小高度还矮。
                float height = Mathf.Clamp(position.height - rect.y, 1f, rect.height);
                DrawPreview(new Rect(rect.xMax - width, rect.y, width, height));
                rect.width -= width;
            }
            if (rect.width > LabelWidth)
                DrawTracks(rect);
            DrawDetails();
            if (Event.current.type == EventType.MouseMove)
                Repaint();
        }

        private void DrawTracks(Rect rect)
        {
            var timeline = new Rect(rect.x + LabelWidth, rect.y, Mathf.Max(1f, rect.width - LabelWidth), rect.height);
            var layout = new Layout { Width = timeline.width, Height = timeline.height };
            HandleMouse(timeline);
            DrawLabels(rect, layout);
            GUI.BeginClip(timeline);
            if (Event.current.type == EventType.Repaint)
                DrawTimeline(layout);
            GUI.EndClip();
        }

        // ---------------- 对外的方法 ----------------

        [MenuItem("Window/3C/回放")]
        public static void Open() => GetWindow<RewindWindow>("回放");

        // ---------------- 内部：相机预览 ----------------

        // Seek 已经还原了相机、骨骼和视野角。直接用原相机渲染，保留 URP 的后处理和图层设置。
        // 在 EditorWindow.Update 而非 IMGUI 绘制途中发起渲染，暂停时同一帧只画一次。
        private void UpdatePreview()
        {
            Camera camera = _recorder.RecordedCamera;
            if (!showCamera || camera == null)
            {
                ReleasePreview();
                return;
            }
            bool replay = _recorder.Cursor >= 0;
            Frame frame = Frames[Current];
            if (_preview != null && _preview.IsCreated() && replay == _previewIsReplay)
            {
                if (_previewFrame == frame) return;
                if (!replay && !EditorApplication.isPaused && _lastUpdate < _nextLiveRender) return;
            }

            float aspect = replay ? frame.CameraAspect : camera.aspect;
            if (!(aspect > 0f)) return;
            int width = Mathf.Max(1, Mathf.RoundToInt(1280f * Mathf.Min(1f, aspect)));
            int height = Mathf.Max(1, Mathf.RoundToInt(1280f / Mathf.Max(1f, aspect)));
            if (_preview == null || _preview.width != width || _preview.height != height)
            {
                ReleasePreview();
                _preview = new RenderTexture(width, height, 24)
                {
                    name = "Rewind Camera", hideFlags = HideFlags.HideAndDontSave
                };
                _preview.Create();
            }

            var target = camera.targetTexture;
            var active = RenderTexture.active;
            try
            {
                _request.destination = _preview;
                if (RenderPipeline.SupportsRenderRequest(camera, _request))
                    RenderPipeline.SubmitRenderRequest(camera, _request);
                else
                {
                    camera.targetTexture = _preview;
                    camera.Render();
                }
            }
            finally
            {
                camera.targetTexture = target;
                RenderTexture.active = active;
            }
            _previewFrame = frame;
            _previewIsReplay = replay;
            _nextLiveRender = _lastUpdate + 1.0 / 30;
            Repaint();
        }

        private void ReleasePreview()
        {
            _previewFrame = null;
            _request.destination = null;
            if (_preview != null) DestroyImmediate(_preview);
            _preview = null;
        }

        private void DrawPreview(Rect rect)
        {
            Event e = Event.current;
            if (e.type == EventType.MouseDown && e.button == 0 && e.clickCount == 2 && rect.Contains(e.mousePosition))
            {
                _largeCamera = !_largeCamera;
                e.Use();
                Repaint();
            }
            if (e.type != EventType.Repaint) return;
            EditorGUI.DrawRect(rect, Color.black);
            if (_recorder.RecordedCamera == null)
            {
                GUI.Label(rect, "请给 RewindRecorder 指定相机", EditorStyles.centeredGreyMiniLabel);
                return;
            }
            if (_preview != null)
                GUI.DrawTexture(rect, _preview, ScaleMode.ScaleToFit, false);
            var caption = new Rect(rect.x + 6, rect.y + 6, 164, 20);
            EditorGUI.DrawRect(caption, new Color(0, 0, 0, 0.65f));
            string time = _previewIsReplay && _previewFrame != null ? $"{_previewFrame.Time:0.000} 秒" : "当前镜头";
            GUI.Label(caption, $"  {time}    双击{(_largeCamera ? "还原" : "放大")}", EditorStyles.whiteMiniLabel);
        }

        // ---------------- 内部：录制组件 ----------------

        private IReadOnlyList<Frame> Frames => _recorder.Frames;

        private float LastTime => Frames[Frames.Count - 1].Time;

        // 现在看的是第几帧，没在回看就是最新的
        private int Current => _recorder.Cursor >= 0 ? _recorder.Cursor : Frames.Count - 1;

        private float SelectionStart => Mathf.Min(_selectionFrom, _selectionTo);

        private float SelectionEnd => Mathf.Max(_selectionFrom, _selectionTo);

        private bool FindRecorder()
        {
            if (!EditorApplication.isPlaying)
                return false;
            if (_recorder != null)
                return true;
            _recorder = FindFirstObjectByType<RewindRecorder>();
            _playing = false;
            _hasSelection = false;
            _stateNames.Clear();
            if (_recorder != null && _recorder.Animator != null
                && _recorder.Animator.runtimeAnimatorController is AnimatorController controller)
                CollectNames(controller.layers[0].stateMachine);
            return _recorder != null;
        }

        // 动画状态只录了名字的哈希，从 Controller 里查回名字
        private void CollectNames(AnimatorStateMachine machine)
        {
            foreach (ChildAnimatorState child in machine.states)
                _stateNames[child.state.nameHash] = child.state.name;
            foreach (ChildAnimatorStateMachine sub in machine.stateMachines)
                CollectNames(sub.stateMachine);
        }

        private string StateName(int hash) => _stateNames.TryGetValue(hash, out string name) ? name : "?";

        private string AnimationName(Frame frame)
        {
            if (_recorder.Animator == null)
                return "—";   // 没有动画的（载具）
            return frame.NextState == 0 ? StateName(frame.State) : $"{StateName(frame.State)} → {StateName(frame.NextState)}";
        }

        private static string CameraName(Frame frame)
        {
            if (frame.Rig == null)
                return "—";
            return frame.PreviousRig == null ? frame.Rig.name : $"{frame.PreviousRig.name} → {frame.Rig.name}";
        }

        private static string EventName(string transition) => transition.Replace("Transition", "");

        private static float HorizontalSpeed(Frame frame) => new Vector2(frame.Velocity.x, frame.Velocity.z).magnitude;

        // 最后一个不晚于 time 的帧
        private int IndexAt(float time)
        {
            int low = 0, high = Frames.Count - 1;
            while (low < high)
            {
                int mid = (low + high + 1) / 2;
                if (Frames[mid].Time <= time)
                    low = mid;
                else
                    high = mid - 1;
            }
            return low;
        }

        // ---------------- 内部：一段（轨道上连着几帧一样的） ----------------

        private static bool Same(Frame a, Frame b, Track track)
        {
            switch (track)
            {
                case Track.Animation: return a.State == b.State && a.NextState == b.NextState;
                case Track.Rig: return a.Rig == b.Rig && a.PreviousRig == b.PreviousRig;
                default: return a.Mode == b.Mode;
            }
        }

        private string SegmentName(Frame frame, Track track)
        {
            switch (track)
            {
                case Track.Animation: return AnimationName(frame);
                case Track.Rig: return CameraName(frame);
                default: return frame.Mode;
            }
        }

        private static bool IsBlending(Frame frame, Track track) =>
            (track == Track.Animation && frame.NextState != 0) || (track == Track.Rig && frame.PreviousRig != null);

        // index 所在那段的第一帧
        private int SegmentStart(int index, Track track)
        {
            while (index > 0 && Same(Frames[index - 1], Frames[index], track))
                index--;
            return index;
        }

        // index 所在那段的结尾：下一段的第一帧，后面没有了就是最后一帧
        private int SegmentEnd(int index, Track track)
        {
            int end = index + 1;
            while (end < Frames.Count && Same(Frames[index], Frames[end], track))
                end++;
            return Mathf.Min(end, Frames.Count - 1);
        }

        // 纵向 y（相对时间轴的顶）在哪条轨道上
        private static bool TryGetTrack(float y, out Track track)
        {
            int row = Mathf.FloorToInt((y - RulerHeight) / RowHeight);
            track = (Track)row;
            return row >= 0 && row < TrackCount;
        }

        // ---------------- 内部：操作 ----------------

        private void Seek(int index)
        {
            EditorApplication.isPaused = true;
            _recorder.Seek(index);
            UnityEditorInternal.InternalEditorUtility.RepaintAllViews();
        }

        // 走到 index，它在时间轴外面的话把时间轴挪过去
        private void SeekAndShow(int index)
        {
            Seek(index);
            float time = Frames[Current].Time;
            if (time < _viewStart || time > _viewStart + _viewLength)
                _viewStart = time - _viewLength * 0.2f;
        }

        private void StepFrame(int delta)
        {
            _playing = false;
            SeekAndShow(Mathf.Max(0, Current + delta));
        }

        // 走到上一个 / 下一个触发了 Transition 的帧
        private void StepEvent(int direction)
        {
            for (int i = Current + direction; i >= 0 && i < Frames.Count; i += direction)
            {
                if (Frames[i].Events.Count == 0)
                    continue;
                _playing = false;
                SeekAndShow(i);
                return;
            }
        }

        // 游戏还在跑时只是暂停
        private void TogglePlay()
        {
            if (!EditorApplication.isPaused)
            {
                EditorApplication.isPaused = true;
                return;
            }
            _playing = !_playing;
            if (!_playing)
                return;
            int index = Current;
            float time = Frames[index].Time;
            if (_hasSelection && (time < SelectionStart || time >= SelectionEnd))
                index = IndexAt(SelectionStart);
            else if (!_hasSelection && index >= Frames.Count - 1)
                index = IndexAt(_viewStart);   // 已经在最后了，从看得到的最左边开始
            SeekAndShow(index);
            _playTime = Frames[Current].Time;
        }

        private void UpdatePlaying(float dt)
        {
            _playTime += dt * Speeds[_speed];
            if (_hasSelection && _playTime > SelectionEnd)
                _playTime = SelectionStart;   // 在选区里循环
            int index = IndexAt(_playTime);
            if (index != Current)
                SeekAndShow(index);
            if (!_hasSelection && _playTime >= LastTime)
                _playing = false;
        }

        private void ClearSelection() => _hasSelection = false;

        // 时间轴正好显示选区，没有选区就是全部
        private void FitView()
        {
            float start = _hasSelection ? SelectionStart : Frames[0].Time;
            float end = _hasSelection ? SelectionEnd : LastTime;
            float margin = (end - start) * 0.1f;
            _viewLength = Mathf.Clamp(end - start + margin * 2f, MinViewLength, MaxViewLength);
            _viewStart = (start + end - _viewLength) * 0.5f;
        }

        private void HandleKeys()
        {
            Event e = Event.current;
            if (e.type != EventType.KeyDown)
                return;
            switch (e.keyCode)
            {
                case KeyCode.Space: TogglePlay(); break;
                case KeyCode.LeftArrow: StepKey(e, -1); break;
                case KeyCode.RightArrow: StepKey(e, 1); break;
                case KeyCode.UpArrow: _speed = Mathf.Min(_speed + 1, Speeds.Length - 1); break;
                case KeyCode.DownArrow: _speed = Mathf.Max(_speed - 1, 0); break;
                case KeyCode.Home: StepFrame(-Frames.Count); break;
                case KeyCode.End: StepFrame(Frames.Count); break;
                case KeyCode.F: FitView(); break;
                case KeyCode.Escape: ClearSelection(); break;
                default: return;
            }
            e.Use();
            Repaint();
        }

        private void StepKey(Event e, int direction)
        {
            if (e.control || e.command)
                StepEvent(direction);
            else
                StepFrame(e.shift ? direction * BigStep : direction);
        }

        private void HandleMouse(Rect rect)
        {
            Event e = Event.current;
            int id = GUIUtility.GetControlID(FocusType.Passive);
            float time = _viewStart + (e.mousePosition.x - rect.x) / rect.width * _viewLength;
            switch (e.GetTypeForControl(id))
            {
                case EventType.MouseDown when rect.Contains(e.mousePosition) && (e.button == 0 || e.button == 2):
                    GUIUtility.hotControl = id;   // 拖出时间轴也接着算
                    GUIUtility.keyboardControl = 0;
                    _selecting = e.button == 0 && e.shift;
                    if (_selecting)
                        BeginSelection(time);
                    else if (e.button == 0 && e.clickCount == 2 && TryGetTrack(e.mousePosition.y - rect.y, out Track track))
                        SelectSegment(IndexAt(time), track);
                    else if (e.button == 0)
                        Scrub(time);
                    e.Use();
                    break;
                case EventType.MouseDrag when GUIUtility.hotControl == id:
                    if (_selecting)
                        DragSelection(time);
                    else if (e.button == 0)
                        Scrub(time);
                    else
                        _viewStart -= e.delta.x / rect.width * _viewLength;
                    e.Use();
                    Repaint();
                    break;
                case EventType.MouseUp when GUIUtility.hotControl == id:
                    GUIUtility.hotControl = 0;
                    _selecting = false;
                    e.Use();
                    break;
                case EventType.ScrollWheel when rect.Contains(e.mousePosition):
                    // 鼠标指着的时间不动
                    float length = Mathf.Clamp(_viewLength * Mathf.Pow(1.1f, e.delta.y), MinViewLength, MaxViewLength);
                    _viewStart = time - (time - _viewStart) * length / _viewLength;
                    _viewLength = length;
                    e.Use();
                    Repaint();
                    break;
            }
        }

        private void Scrub(float time)
        {
            _playing = false;
            Seek(IndexAt(time));
        }

        // 选区的两头都对齐到帧。只点一下没拉开就是取消选区
        private void BeginSelection(float time)
        {
            Scrub(time);
            _selectionFrom = _selectionTo = Frames[Current].Time;
            _hasSelection = false;
        }

        private void DragSelection(float time)
        {
            Scrub(time);
            _selectionTo = Frames[Current].Time;
            _hasSelection = !Mathf.Approximately(_selectionFrom, _selectionTo);
        }

        private void SelectSegment(int index, Track track)
        {
            int start = SegmentStart(index, track);
            _selectionFrom = Frames[start].Time;
            _selectionTo = Frames[SegmentEnd(index, track)].Time;
            _hasSelection = _selectionTo > _selectionFrom;
            _playing = false;
            SeekAndShow(start);
        }

        // ---------------- 内部：画 ----------------

        private void DrawToolbar()
        {
            EditorGUILayout.BeginHorizontal(EditorStyles.toolbar);
            bool paused = EditorApplication.isPaused;
            if (ToolbarButton(paused ? "继续游戏" : "暂停游戏", "游戏里按 F9 也能暂停", 70f))
                EditorApplication.isPaused = !paused;
            showCamera = GUILayout.Toggle(showCamera, new GUIContent("相机预览", "显示录制镜头，双击画面放大或还原"),
                EditorStyles.toolbarButton, GUILayout.Width(72f));
            GUILayout.Space(8f);
            if (ToolbarButton("|◀", "上一个事件（Ctrl + ←）", 30f))
                StepEvent(-1);
            if (ToolbarButton("◀", "上一帧（←）。Shift + ← 走 10 帧，Home 到开头", 28f))
                StepFrame(-1);
            if (ToolbarButton(_playing ? "停" : "播放", "空格。有选区就在选区里循环", 48f))
                TogglePlay();
            if (ToolbarButton("▶", "下一帧（→）。Shift + → 走 10 帧，End 到最后", 28f))
                StepFrame(1);
            if (ToolbarButton("▶|", "下一个事件（Ctrl + →）", 30f))
                StepEvent(1);
            _speed = EditorGUILayout.Popup(_speed, SpeedNames, EditorStyles.toolbarPopup, GUILayout.Width(60f));
            GUI.Label(GUILayoutUtility.GetLastRect(), new GUIContent("", "播放速度（↑ ↓）"));
            GUILayout.Space(8f);
            if (ToolbarButton(_hasSelection ? "看选区" : "看全部", "时间轴缩放到正好放下（F）", 54f))
                FitView();
            using (new EditorGUI.DisabledScope(!_hasSelection))
                if (ToolbarButton("取消选区", "Esc", 64f))
                    ClearSelection();
            GUILayout.FlexibleSpace();
            GUILayout.Label("Shift + 拖、双击一段：选区　滚轮：缩放　中键：平移", EditorStyles.miniLabel);
            EditorGUILayout.EndHorizontal();
        }

        private static bool ToolbarButton(string text, string tooltip, float width) =>
            GUILayout.Button(new GUIContent(text, tooltip), EditorStyles.toolbarButton, GUILayout.Width(width));

        // 左边一列：行的名字，曲线图的写上现在的值
        private void DrawLabels(Rect rect, Layout layout)
        {
            Frame frame = Frames[Current];
            var line = new Rect(rect.x + 4f, 0f, LabelWidth - 4f, RowHeight);
            for (int i = 0; i < TrackCount; i++)
                DrawLabel(line, rect.y + Layout.TrackY((Track)i), TrackNames[i], null);
            DrawLabel(line, rect.y + layout.Events, "事件", null);
            DrawLabel(line, rect.y + layout.Speed, "速度", null);
            DrawLabel(line, rect.y + layout.Speed + 17f, $"水平 {HorizontalSpeed(frame):0.0}", HorizontalColor);
            DrawLabel(line, rect.y + layout.Speed + 33f, $"竖直 {frame.Velocity.y:0.0}", VerticalColor);
            DrawLabel(line, rect.y + layout.Camera, "镜头偏离", null);
            DrawLabel(line, rect.y + layout.Camera + 17f, frame.FaceAngle.HasValue ? $"{frame.FaceAngle.Value:0}°" : "—", AngleColor);
        }

        private static void DrawLabel(Rect line, float y, string text, Color? color)
        {
            line.y = y;
            Color old = GUI.contentColor;
            GUI.contentColor = color ?? old;
            GUI.Label(line, text, color.HasValue ? EditorStyles.whiteMiniLabel : EditorStyles.label);
            GUI.contentColor = old;
        }

        private void DrawTimeline(Layout layout)
        {
            EditorGUI.DrawRect(new Rect(0f, 0f, layout.Width, layout.Height), new Color(0.15f, 0.15f, 0.15f));
            int first = IndexAt(_viewStart);
            int last = Mathf.Min(IndexAt(_viewStart + _viewLength) + 1, Frames.Count - 1);

            DrawRuler(layout);
            for (int i = 0; i < TrackCount; i++)
                DrawSegments(layout, (Track)i, first, last);
            DrawEvents(layout, first, last);
            DrawSpeedGraph(layout.SpeedRect, first, last);
            DrawAngleGraph(layout.CameraRect, first, last);
            DrawSelection(layout);
            EditorGUI.DrawRect(new Rect(X(Frames[Current].Time, layout.Width) - 1f, 0f, 2f, layout.Height), Color.white);
            DrawHover(layout);
        }

        private float X(float time, float width) => (time - _viewStart) / _viewLength * width;

        private void DrawRuler(Layout layout)
        {
            float step = _viewLength > 20f ? 5f : _viewLength > 5f ? 1f : _viewLength > 1f ? 0.2f : 0.05f;
            for (float t = Mathf.Ceil(_viewStart / step) * step; t < _viewStart + _viewLength; t += step)
            {
                float x = X(t, layout.Width);
                EditorGUI.DrawRect(new Rect(x, 0f, 1f, layout.Height), new Color(1f, 1f, 1f, 0.08f));
                GUI.Label(new Rect(x + 2f, 2f, 60f, 16f), t.ToString("0.##"), EditorStyles.whiteMiniLabel);
            }
        }

        private void DrawSegments(Layout layout, Track track, int first, int last)
        {
            float y = Layout.TrackY(track);
            int start = SegmentStart(first, track);
            while (start < last)
            {
                int end = SegmentEnd(start, track);
                Frame frame = Frames[start];
                float x = X(frame.Time, layout.Width);
                float right = X(Frames[end].Time, layout.Width);
                string name = SegmentName(frame, track);
                var bar = new Rect(x, y + 1f, Mathf.Max(1f, right - x - 1f), RowHeight - 2f);
                EditorGUI.DrawRect(bar, IsBlending(frame, track) ? new Color(0.35f, 0.35f, 0.35f) : SegmentColor(name));
                // 开头在左边外面的，名字从左边开始写
                float left = Mathf.Max(0f, bar.x);
                var label = new Rect(left, bar.y, Mathf.Max(0f, bar.xMax - left), bar.height);
                GUI.Label(label, $"{name}  {Frames[end].Time - frame.Time:0.00}", EditorStyles.whiteMiniLabel);
                start = end;
            }
        }

        // 名字一样颜色就一样
        private static Color SegmentColor(string name) =>
            Color.HSVToRGB(Mathf.Repeat(Animator.StringToHash(name) * 0.000137f, 1f), 0.6f, 0.5f);

        // 名字写在第一个放得下的行，都放不下就写在最空的行
        private void DrawEvents(Layout layout, int first, int last)
        {
            for (int i = 0; i < EventRows; i++)
                _eventRowEnds[i] = float.MinValue;
            for (int i = first; i <= last; i++)
            {
                foreach (string transition in Frames[i].Events)
                {
                    string name = EventName(transition);
                    float x = X(Frames[i].Time, layout.Width);
                    int row = Array.FindIndex(_eventRowEnds, end => end <= x);
                    if (row < 0)
                        row = Array.IndexOf(_eventRowEnds, Mathf.Min(_eventRowEnds));
                    float width = EditorStyles.whiteMiniLabel.CalcSize(new GUIContent(name)).x + 4f;
                    _eventRowEnds[row] = x + width;
                    EditorGUI.DrawRect(new Rect(x, layout.Events, 1f, EventHeight), Color.yellow);
                    GUI.Label(new Rect(x + 2f, layout.Events + row * EventRowHeight, width, 16f), name, EditorStyles.whiteMiniLabel);
                }
            }
        }

        private void DrawSpeedGraph(Rect rect, int first, int last)
        {
            float max = 1f;
            for (int i = first; i <= last; i++)
                max = Mathf.Max(max, Mathf.Abs(Frames[i].Velocity.y), HorizontalSpeed(Frames[i]));
            DrawGraphFrame(rect, $"±{max:0.#} 米/秒");
            DrawCurve(rect, first, last, max, HorizontalColor, f => HorizontalSpeed(f));
            DrawCurve(rect, first, last, max, VerticalColor, f => f.Velocity.y);
        }

        private void DrawAngleGraph(Rect rect, int first, int last)
        {
            float max = MinAngleRange;
            for (int i = first; i <= last; i++)
                max = Mathf.Max(max, Mathf.Abs(Frames[i].FaceAngle ?? 0f));
            DrawGraphFrame(rect, $"±{max:0}°");
            DrawCurve(rect, first, last, max, AngleColor, f => f.FaceAngle);
        }

        // 曲线图的底：上边线、0 的线、上下到多少
        private static void DrawGraphFrame(Rect rect, string range)
        {
            EditorGUI.DrawRect(new Rect(0f, rect.y, rect.width, 1f), new Color(0f, 0f, 0f, 0.5f));
            EditorGUI.DrawRect(new Rect(0f, rect.center.y, rect.width, 1f), new Color(1f, 1f, 1f, 0.2f));
            GUI.Label(new Rect(2f, rect.y + 1f, 100f, 16f), range, EditorStyles.whiteMiniLabel);
        }

        // 值是空的地方断开
        private void DrawCurve(Rect rect, int first, int last, float max, Color color, Func<Frame, float?> valueOf)
        {
            float scale = (rect.height * 0.5f - 2f) / max;
            Handles.color = color;
            _points.Clear();
            for (int i = first; i <= last; i++)
            {
                float? value = valueOf(Frames[i]);
                if (value.HasValue)
                    _points.Add(new Vector3(X(Frames[i].Time, rect.width), rect.center.y - value.Value * scale));
                if (value.HasValue && i < last)
                    continue;
                if (_points.Count > 1)
                    Handles.DrawAAPolyLine(2f, _points.ToArray());
                _points.Clear();
            }
        }

        private void DrawSelection(Layout layout)
        {
            if (!_hasSelection)
                return;
            float x = X(SelectionStart, layout.Width);
            float end = X(SelectionEnd, layout.Width);
            Color fill = SelectionColor;
            fill.a = 0.15f;
            EditorGUI.DrawRect(new Rect(x, 0f, end - x, layout.Height), fill);
            EditorGUI.DrawRect(new Rect(x, 0f, end - x, 3f), SelectionColor);
            EditorGUI.DrawRect(new Rect(x, 0f, 1f, layout.Height), SelectionColor);
            EditorGUI.DrawRect(new Rect(end, 0f, 1f, layout.Height), SelectionColor);
        }

        // 鼠标指着的地方：一条细线和一个提示框
        private void DrawHover(Layout layout)
        {
            Vector2 mouse = Event.current.mousePosition;
            if (GUIUtility.hotControl != 0 || !new Rect(0f, 0f, layout.Width, layout.Height).Contains(mouse))
                return;
            EditorGUI.DrawRect(new Rect(mouse.x, 0f, 1f, layout.Height), new Color(1f, 1f, 1f, 0.35f));

            int index = IndexAt(_viewStart + mouse.x / layout.Width * _viewLength);
            var content = new GUIContent(HoverText(index, mouse.y, layout));
            GUIStyle style = EditorStyles.whiteMiniLabel;
            Vector2 size = style.CalcSize(content) + new Vector2(8f, 4f);
            float x = mouse.x + 14f + size.x > layout.Width ? mouse.x - size.x - 6f : mouse.x + 14f;   // 右边放不下就放左边
            float y = Mathf.Clamp(mouse.y + 14f, 0f, Mathf.Max(0f, layout.Height - size.y));
            var box = new Rect(x, y, size.x, size.y);
            EditorGUI.DrawRect(box, new Color(0.05f, 0.05f, 0.05f, 0.95f));
            GUI.Label(new Rect(box.x + 4f, box.y + 2f, box.width - 4f, box.height - 2f), content, style);
        }

        private string HoverText(int index, float y, Layout layout)
        {
            Frame frame = Frames[index];
            string text = $"{frame.Time:0.000} 秒";
            if (TryGetTrack(y, out Track track))
            {
                int start = SegmentStart(index, track);
                int end = SegmentEnd(index, track);
                return $"{text}\n{SegmentName(frame, track)}\n长 {Frames[end].Time - Frames[start].Time:0.000} 秒，{end - start} 帧";
            }
            if (y >= layout.Camera)
                return frame.FaceAngle.HasValue ? $"{text}\n偏离 {frame.FaceAngle.Value:0.0}°" : text;
            if (y >= layout.Speed)
                return $"{text}\n水平 {HorizontalSpeed(frame):0.00}\n竖直 {frame.Velocity.y:0.00}";
            return text;
        }

        // 下面：现在这一帧的详情，分四栏
        private void DrawDetails()
        {
            Frame frame = Frames[Current];
            _detailsScroll = EditorGUILayout.BeginScrollView(_detailsScroll, GUILayout.Height(96f));
            EditorGUILayout.BeginHorizontal();
            string selection = _hasSelection
                ? $"选区 {SelectionEnd - SelectionStart:0.000} 秒，{IndexAt(SelectionEnd) - IndexAt(SelectionStart)} 帧"
                : "没有选区";
            string events = frame.Events.Count > 0 ? EventName(string.Join("、", frame.Events)) : "—";
            DrawColumn("时间", $"{frame.Time:0.000} 秒（{Current + 1} / {Frames.Count} 帧）\n{selection}\n触发 {events}");
            DrawColumn("移动", frame.Mode + (frame.Grounded ? "（在地上）" : "")
                + (frame.AttachTime >= 0f ? $"，还有 {frame.AttachTime:0.000} 秒到" : "")
                + $"\n水平 {HorizontalSpeed(frame):0.00}　竖直 {frame.Velocity.y:0.00} 米/秒\n位置 {frame.Position.ToString("0.00")}");
            DrawColumn("动画", AnimationName(frame) + (_recorder.Animator != null ? $"\n播到 {frame.StateTime:0.00}" : "")
                + (frame.NextState != 0 ? $"\n过渡 {frame.TransitionProgress:P0}" : ""));
            DrawColumn("镜头", CameraName(frame) + (frame.PreviousRig != null ? $"，过渡 {frame.RigBlend:P0}" : "")
                + $"\n左右 {frame.Yaw:0.0}°　上下 {frame.Pitch:0.0}°　视野 {frame.FieldOfView:0.0}°"
                + (frame.FaceAngle.HasValue ? $"\n离要求的朝向 {frame.FaceAngle.Value:0.0}°" : ""));
            EditorGUILayout.EndHorizontal();
            EditorGUILayout.EndScrollView();
        }

        private void DrawColumn(string title, string text)
        {
            float width = Mathf.Max(170f, position.width / 4f - 7f);
            EditorGUILayout.BeginVertical(EditorStyles.helpBox, GUILayout.Width(width), GUILayout.ExpandHeight(true));
            GUILayout.Label(title, EditorStyles.miniBoldLabel);
            GUILayout.Label(text, EditorStyles.wordWrappedMiniLabel);
            EditorGUILayout.EndVertical();
        }
    }
}
