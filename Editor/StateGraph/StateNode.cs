using UnityEditor;
using UnityEditor.Experimental.GraphView;
using UnityEngine;
using UnityEngine.UIElements;

namespace Universal3C.EditorTools
{
    /// <summary>
    /// 状态机面板的节点（移动状态机的模式、相机状态机的 Rig 和「任何 Rig」共用）。样式参考 Animator 的状态：
    /// 圆角矩形；特殊的节点（初始模式、默认 Rig）是橙色；选中是蓝色边框；运行时的当前状态是青色边框加底部的条。
    /// 位置存在某个对象的一个 Vector2 字段上（owner 的 positionProperty），拖动以后由 StateGraphView 调 SavePosition。
    /// 子类只管里面写什么字
    /// </summary>
    public abstract class StateNode : GraphElement
    {
        // ---------------- 类型和常量 ----------------

        protected static readonly Color NormalColor = new Color(0.33f, 0.33f, 0.33f);
        protected static readonly Color HighlightColor = new Color(0.80f, 0.45f, 0.15f);   // 初始模式、默认 Rig
        protected static readonly Color TextColor = new Color(0.95f, 0.95f, 0.95f);
        private static readonly Color SelectedBorder = new Color(0.27f, 0.55f, 0.95f);
        private static readonly Color CurrentBorder = new Color(0.25f, 0.85f, 0.95f);
        private static readonly Color IdleBorder = new Color(0f, 0f, 0f, 0.5f);

        // ---------------- 运行时状态 ----------------

        private readonly Object _owner;
        private readonly string _positionProperty;
        private readonly VisualElement _bar;
        private bool _current;

        // ---------------- 对外的方法 ----------------

        /// <summary>去掉类名的后缀，显示用</summary>
        public static string ShortName(string name, string suffix) =>
            name.EndsWith(suffix) && name.Length > suffix.Length ? name.Substring(0, name.Length - suffix.Length) : name;

        /// <param name="owner">存位置的对象</param>
        /// <param name="positionProperty">owner 上存位置的 Vector2 字段名</param>
        protected StateNode(Object owner, string positionProperty, Vector2 size, Color fill, bool deletable)
        {
            _owner = owner;
            _positionProperty = positionProperty;
            capabilities = Capabilities.Selectable | Capabilities.Movable | (deletable ? Capabilities.Deletable : (Capabilities)0);
            // 绝对定位：不然节点按布局从上往下排，按下一个节点（被提到最前面）时，别的节点会跟着挪
            style.position = Position.Absolute;
            style.backgroundColor = fill;
            style.borderTopLeftRadius = style.borderTopRightRadius = style.borderBottomLeftRadius = style.borderBottomRightRadius = 6;
            style.borderTopWidth = style.borderBottomWidth = style.borderLeftWidth = style.borderRightWidth = 2;

            // 运行时当前状态：底部一条青色的条（参考 Animator 播放中的状态）。绝对定位，不占文字的位置
            _bar = new VisualElement { pickingMode = PickingMode.Ignore };
            _bar.style.position = Position.Absolute;
            _bar.style.left = 6;
            _bar.style.right = 6;
            _bar.style.bottom = 3;
            _bar.style.height = 3;
            _bar.style.backgroundColor = CurrentBorder;
            _bar.style.display = DisplayStyle.None;
            Add(_bar);

            Vector2 position = new SerializedObject(owner).FindProperty(positionProperty).vector2Value;
            SetPosition(new Rect(position, size));
            UpdateBorder();
        }

        /// <summary>把现在的位置存回 owner（可以撤销）</summary>
        public void SavePosition()
        {
            var so = new SerializedObject(_owner);
            so.FindProperty(_positionProperty).vector2Value = GetPosition().position;
            so.ApplyModifiedProperties();
        }

        /// <summary>运行时是不是当前状态（青色边框加底部的条）</summary>
        public void SetCurrent(bool current)
        {
            if (_current == current)
                return;
            _current = current;
            _bar.style.display = current ? DisplayStyle.Flex : DisplayStyle.None;
            UpdateBorder();
        }

        public override void OnSelected()
        {
            base.OnSelected();
            UpdateBorder();
        }

        public override void OnUnselected()
        {
            base.OnUnselected();
            UpdateBorder();
        }

        // ---------------- 给子类用 ----------------

        /// <summary>加一行居中的字（不接收鼠标，点击落在节点上）</summary>
        protected Label AddLabel(string text, int fontSize, FontStyle fontStyle, Color color)
        {
            var label = new Label(text) { pickingMode = PickingMode.Ignore };
            label.style.unityTextAlign = TextAnchor.MiddleCenter;
            label.style.unityFontStyleAndWeight = fontStyle;
            label.style.fontSize = fontSize;
            label.style.color = color;
            Add(label);
            return label;
        }

        // ---------------- 内部 ----------------

        private void UpdateBorder()
        {
            Color border = selected ? SelectedBorder : _current ? CurrentBorder : IdleBorder;
            style.borderTopColor = style.borderBottomColor = style.borderLeftColor = style.borderRightColor = border;
        }
    }
}
