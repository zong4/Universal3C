using UnityEditor.Experimental.GraphView;
using UnityEngine;
using UnityEngine.UIElements;

namespace Universal3C.EditorTools
{
    /// <summary>
    /// 画所有的线和箭头（参考 Animator：白色的线，箭头在线中间）。移动状态机、相机状态机共用。
    /// 正在连线时，再画一条从起点节点到鼠标的线
    /// </summary>
    public class EdgeLayer : VisualElement
    {
        private static readonly Color LineColor = new Color(0.85f, 0.85f, 0.85f, 0.9f);
        private static readonly Color SelectedColor = new Color(0.35f, 0.65f, 1f);
        private static readonly Color InvalidColor = new Color(0.95f, 0.35f, 0.35f);
        private static readonly Color FlowColor = new Color(1f, 0.8f, 0.25f);

        private readonly StateGraphView _graph;

        public EdgeLayer(StateGraphView graph)
        {
            _graph = graph;
            pickingMode = PickingMode.Ignore;
            style.position = Position.Absolute;
            style.left = 0;
            style.top = 0;
            generateVisualContent += Draw;
        }

        private void Draw(MeshGenerationContext ctx)
        {
            Painter2D p = ctx.painter2D;
            foreach (EdgeHandle handle in _graph.Handles)
            {
                Color color = handle.selected ? SelectedColor : handle.Invalid ? InvalidColor : LineColor;
                // 只画两个节点外面的部分：从离开起点节点的地方，画到进入终点节点的地方
                Rect fromRect = handle.From.GetPosition();
                Rect toRect = handle.To.GetPosition();
                const int samples = 48;
                int first = 0, last = samples;
                while (first < samples && fromRect.Contains(handle.PointAt(first / (float)samples)))
                    first++;
                while (last > first && toRect.Contains(handle.PointAt(last / (float)samples)))
                    last--;
                float flowAge = _graph.FlowAge(handle);
                if (flowAge >= 0f)
                    color = Color.Lerp(FlowColor, color, flowAge / StateGraphView.FlowDuration);
                if (last > first)
                {
                    p.strokeColor = color;
                    p.lineWidth = handle.selected ? 3f : 2f;
                    p.BeginPath();
                    p.MoveTo(handle.PointAt(first / (float)samples));
                    for (int i = first + 1; i <= last; i++)
                        p.LineTo(handle.PointAt(i / (float)samples));
                    p.Stroke();
                    if (flowAge >= 0f)
                        DrawFlow(p, handle, first / (float)samples, last / (float)samples, flowAge);
                }

                // 箭头在线中间，指向终点（二次曲线在 t = 0.5 处的切线方向就是 起点 → 终点）
                Vector2 dir = (handle.ToCenter - handle.FromCenter).normalized;
                DrawArrow(p, handle.PointAt(0.5f) + dir * 6f, dir, color, handle.selected ? 8f : 7f);
            }

            GraphElement from = _graph.ConnectFrom;
            if (from != null)
            {
                Rect fromRect = from.GetPosition();
                Vector2 b = _graph.ConnectMouse;
                Vector2 a = fromRect.center;
                // 从起点节点的边开始画
                for (int i = 0; i < 32 && fromRect.Contains(a); i++)
                    a = Vector2.Lerp(fromRect.center, b, (i + 1) / 32f);
                p.strokeColor = SelectedColor;
                p.lineWidth = 2f;
                p.BeginPath();
                p.MoveTo(a);
                p.LineTo(b);
                p.Stroke();
                if ((b - a).sqrMagnitude > 1f)
                    DrawArrow(p, b, (b - a).normalized, SelectedColor, 7f);
            }
        }

        // 流动效果（参考 UE 调试时线上的流动）：一串亮色的短划沿箭头方向往前跑，随时间淡出。
        // 按弧长等距摆放短划，整体随时间往前移动
        private static void DrawFlow(Painter2D p, EdgeHandle handle, float t0, float t1, float age)
        {
            const int steps = 64;
            const float dash = 10f, gap = 14f, speed = 160f;   // 像素、像素、像素/秒
            float alpha = 1f - age / StateGraphView.FlowDuration;
            float offset = (age * speed) % (dash + gap);

            p.strokeColor = new Color(FlowColor.r, FlowColor.g, FlowColor.b, alpha);
            p.lineWidth = 4f;
            float travelled = 0f;
            Vector2 prev = handle.PointAt(t0);
            for (int i = 1; i <= steps; i++)
            {
                Vector2 cur = handle.PointAt(Mathf.Lerp(t0, t1, i / (float)steps));
                float len = Vector2.Distance(prev, cur);
                // 这一小段里落在"短划"上的部分画出来
                float s = travelled;
                while (s < travelled + len)
                {
                    float phase = ((s - offset) % (dash + gap) + (dash + gap)) % (dash + gap);
                    float next = phase < dash ? s + (dash - phase) : s + (dash + gap - phase);
                    next = Mathf.Min(next, travelled + len);
                    if (phase < dash && len > 1e-4f)
                    {
                        p.BeginPath();
                        p.MoveTo(Vector2.Lerp(prev, cur, (s - travelled) / len));
                        p.LineTo(Vector2.Lerp(prev, cur, (next - travelled) / len));
                        p.Stroke();
                    }
                    s = next + 1e-3f;
                }
                travelled += len;
                prev = cur;
            }
        }

        private static void DrawArrow(Painter2D p, Vector2 tip, Vector2 dir, Color color, float size)
        {
            Vector2 side = new Vector2(-dir.y, dir.x);
            p.fillColor = color;
            p.BeginPath();
            p.MoveTo(tip);
            p.LineTo(tip - dir * size * 1.6f + side * size);
            p.LineTo(tip - dir * size * 1.6f - side * size);
            p.ClosePath();
            p.Fill();
        }
    }
}
