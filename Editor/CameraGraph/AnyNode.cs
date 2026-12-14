using Universal3C.Cameras;
using UnityEngine;

namespace Universal3C.EditorTools
{
    /// <summary>
    /// 相机状态机里的「任何 Rig」节点（参考 Animator 的 Any State）：Director 的 transitions 表里 from / to 为空的那一端。
    /// 从它连出去 = 从任何 Rig 切过来都用这条；连到它 = 切到任何 Rig 都用这条。
    /// 不是真的 Rig，不能删；位置存在 Director 上（anyGraphPosition）
    /// </summary>
    public class AnyNode : StateNode
    {
        private static readonly Vector2 Size = new Vector2(120, 36);
        private static readonly Color FillColor = new Color(0.20f, 0.42f, 0.42f);

        public AnyNode(CameraDirector director)
            : base(director, "anyGraphPosition", Size, FillColor, deletable: false)
        {
            tooltip = "任何 Rig：从它连出去的线，从任何 Rig 切过来都用；连到它的线，切到任何 Rig 都用";
            AddLabel("任何 Rig", 12, FontStyle.Bold, TextColor).style.flexGrow = 1;
        }
    }
}
