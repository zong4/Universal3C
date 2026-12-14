using System.Linq;
using Universal3C.Cameras;
using UnityEngine;
using UnityEngine.UIElements;

namespace Universal3C.EditorTools
{
    /// <summary>
    /// 相机状态机的节点：一个 Rig（Director 下面的子物体）。名字居中，下面小字是对应的移动模式；默认 Rig 是橙色。
    /// 样式、选中、当前状态、存位置在 StateNode 里
    /// </summary>
    public class RigNode : StateNode
    {
        private static readonly Vector2 Size = new Vector2(180, 52);

        public CameraRig Rig { get; }
        private readonly Label _modeLabel;

        public RigNode(CameraRig rig, bool isDefault)
            : base(rig, "graphPosition", Size, isDefault ? HighlightColor : NormalColor, deletable: false)
        {
            Rig = rig;
            tooltip = rig.name + (isDefault ? "（默认 Rig）" : "");
            AddLabel(rig.name, 13, FontStyle.Bold, TextColor).style.marginTop = 6;
            _modeLabel = AddLabel("", 10, FontStyle.Normal, new Color(0.85f, 0.85f, 0.85f, 0.8f));
            RefreshModes();
        }

        /// <summary>重新显示对应的模式（去掉 Mode 后缀，逗号隔开）</summary>
        public void RefreshModes()
        {
            _modeLabel.text = Rig.Modes.Count == 0
                ? "（没有对应的模式）"
                : string.Join(", ", Rig.Modes.Select(m => ShortName(m.Substring(m.LastIndexOf(':') + 1), "Mode")));
        }
    }
}
