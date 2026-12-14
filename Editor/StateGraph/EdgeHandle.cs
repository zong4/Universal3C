using UnityEditor.Experimental.GraphView;
using UnityEngine;
using UnityEngine.UIElements;

namespace Universal3C.EditorTools
{
    /// <summary>
    /// 线中间的箭头：代表一条线（数据里的第 Index 条），可以选中（右边编辑参数）、拖动（线跟着弯曲）、删除。
    /// 箭头本身由 EdgeLayer 画，这里只是一个透明的点击区域，旁边写着线的名字。
    ///
    /// 线的形状：Bend 是 (0, 0) 时自动摆放 —— 直线，往线的一侧平移（反方向的线自然在另一侧，同方向的第 n 条移得更远）；
    /// 拖过箭头以后，Bend = 箭头位置 − 两个节点中心的中点，线变成经过箭头的曲线
    /// </summary>
    public class EdgeHandle : GraphElement
    {
        // ---------------- 类型和常量 ----------------

        private static readonly Vector2 Size = new Vector2(22, 22);

        // ---------------- 对外（属性、事件） ----------------

        /// <summary>在数据（transitions 列表）里是第几条</summary>
        public int Index { get; }
        public GraphElement From { get; }
        public GraphElement To { get; }
        public Vector2 Bend { get; set; }

        /// <summary>这条线有没有问题（红色显示）。默认没有</summary>
        public virtual bool Invalid => false;

        public bool IsAuto => Bend == Vector2.zero;

        public Vector2 FromCenter => From.GetPosition().center;
        public Vector2 ToCenter => To.GetPosition().center;
        public Vector2 Midpoint => (FromCenter + ToCenter) * 0.5f;

        /// <summary>自动摆放时线往一侧平移的量（垂直于 起点 → 终点）</summary>
        public Vector2 AutoOffset
        {
            get
            {
                Vector2 dir = ToCenter - FromCenter;
                if (dir.sqrMagnitude < 1e-4f)
                    return new Vector2(0, -20);
                dir.Normalize();
                return new Vector2(-dir.y, dir.x) * (8f + 16f * _stack);
            }
        }

        /// <summary>箭头的位置</summary>
        public Vector2 BendPoint => Midpoint + (IsAuto ? AutoOffset : Bend);

        // ---------------- 运行时状态 ----------------

        private readonly int _stack;
        private readonly Label _label;

        // ---------------- 对外的方法 ----------------

        public EdgeHandle(int index, GraphElement from, GraphElement to, int stack, Vector2 bend, string label)
        {
            Index = index;
            From = from;
            To = to;
            _stack = stack;
            Bend = bend;
            capabilities = Capabilities.Selectable | Capabilities.Movable | Capabilities.Deletable;
            style.position = Position.Absolute;

            _label = new Label { pickingMode = PickingMode.Ignore };
            _label.style.position = Position.Absolute;
            _label.style.left = Size.x;
            _label.style.top = 2;
            _label.style.fontSize = 10;
            _label.style.whiteSpace = WhiteSpace.NoWrap;
            // 底色和网格背景一样：线从名字下面穿过时，字不会被线挡住
            _label.style.backgroundColor = new Color(0.165f, 0.165f, 0.165f, 0.9f);
            _label.style.paddingLeft = _label.style.paddingRight = 3;
            _label.style.borderTopLeftRadius = _label.style.borderTopRightRadius =
                _label.style.borderBottomLeftRadius = _label.style.borderBottomRightRadius = 3;
            Add(_label);
            SetLabel(label);
        }

        /// <summary>改旁边显示的名字</summary>
        public void SetLabel(string text)
        {
            _label.text = text;
            _label.style.display = string.IsNullOrEmpty(text) ? DisplayStyle.None : DisplayStyle.Flex;
            RefreshLabel();
        }

        public void PlaceAtBend() => SetPosition(new Rect(BendPoint - Size * 0.5f, Size));

        /// <summary>
        /// 箭头的位置变了（GeometryChangedEvent）：自动摆放的线被拖离了自动的位置，就是开始拖了，马上换成经过箭头的曲线。
        /// 不这样的话，恢复自动摆放后第一次拖，Bend 要到松手才写进去，拖的过程中线一直按自动位置画、不跟着箭头动。
        /// PlaceAtBend 自己挪过去时位置和自动的一样，不会触发
        /// </summary>
        public void OnMoved()
        {
            if (!IsAuto)
                return;
            Vector2 center = GetPosition().center;
            if ((center - BendPoint).sqrMagnitude > 0.25f)
                Bend = center - Midpoint;
        }

        /// <summary>线上的点（t 从 0 到 1）。自动摆放是平移后的直线，拖过的是经过箭头的二次曲线</summary>
        public Vector2 PointAt(float t)
        {
            Vector2 a = FromCenter, b = ToCenter;
            if (IsAuto)
            {
                Vector2 off = AutoOffset;
                return Vector2.Lerp(a + off, b + off, t);
            }
            Vector2 c = GetPosition().center;
            Vector2 q = 2f * c - (a + b) * 0.5f;   // 让曲线在 t = 0.5 时正好经过箭头
            float u = 1f - t;
            return u * u * a + 2f * u * t * q + t * t * b;
        }

        /// <summary>点到这条线的最近距离（采样近似）</summary>
        public float DistanceToLine(Vector2 p)
        {
            float best = float.MaxValue;
            Vector2 prev = PointAt(0f);
            for (int i = 1; i <= 24; i++)
            {
                Vector2 cur = PointAt(i / 24f);
                best = Mathf.Min(best, DistanceToSegment(p, prev, cur));
                prev = cur;
            }
            return best;
        }

        public override void OnSelected()
        {
            base.OnSelected();
            RefreshLabel();
        }

        public override void OnUnselected()
        {
            base.OnUnselected();
            RefreshLabel();
        }

        /// <summary>名字的颜色：选中蓝色，有问题红色，否则灰色</summary>
        protected void RefreshLabel()
        {
            _label.style.color = selected ? new Color(0.45f, 0.72f, 1f)
                : Invalid ? new Color(0.95f, 0.4f, 0.4f)
                : new Color(0.7f, 0.7f, 0.7f);
        }

        // ---------------- 内部 ----------------

        private static float DistanceToSegment(Vector2 p, Vector2 a, Vector2 b)
        {
            Vector2 ab = b - a;
            float t = ab.sqrMagnitude > 1e-6f ? Mathf.Clamp01(Vector2.Dot(p - a, ab) / ab.sqrMagnitude) : 0f;
            return Vector2.Distance(p, a + ab * t);
        }
    }
}
