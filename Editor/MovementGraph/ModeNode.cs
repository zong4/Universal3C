using Universal3C.Controller;
using UnityEngine;

namespace Universal3C.EditorTools
{
    /// <summary>
    /// 移动状态机的节点：一个移动模式。名字居中；初始模式是橙色。样式、选中、当前状态、存位置在 StateNode 里
    /// </summary>
    public class ModeNode : StateNode
    {
        private static readonly Vector2 Size = new Vector2(160, 40);

        public MovementMode Mode { get; }

        /// <summary>显示用的名字：去掉 Mode 后缀</summary>
        public static string ShortName(MovementMode mode) => ShortName(mode.GetType().Name, "Mode");

        public ModeNode(MovementMode mode, bool isStart)
            : base(mode, "graphPosition", Size, isStart ? HighlightColor : NormalColor, deletable: true)
        {
            Mode = mode;
            tooltip = mode.GetType().Name + (isStart ? "（初始模式）" : "");
            AddLabel(ShortName(mode), 13, FontStyle.Bold, TextColor).style.flexGrow = 1;
        }
    }
}
