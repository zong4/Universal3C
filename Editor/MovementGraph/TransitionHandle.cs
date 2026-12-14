using Universal3C.Controller;

namespace Universal3C.EditorTools
{
    /// <summary>
    /// 移动状态机的线：一条 Transition。旁边写着 Transition 的名字（去掉 Transition 后缀），Validate 不通过时显示红色。
    /// 形状、拖动、选中都在 EdgeHandle 里
    /// </summary>
    public class TransitionHandle : EdgeHandle
    {
        public MovementTransition Transition { get; }

        public TransitionHandle(int index, MovementTransition transition, ModeNode from, ModeNode to, int stack, UnityEngine.Vector2 bend)
            : base(index, from, to, stack, bend, StateNode.ShortName(transition.GetType().Name, "Transition"))
        {
            Transition = transition;
            tooltip = transition.GetType().Name;
            RefreshLabel();   // 基类构造时 Transition 还没赋值，颜色重新算一次
        }

        // 基类的构造函数里也会调到，那时 Transition 还是 null
        public override bool Invalid => Transition != null && Transition.Validate() != null;
    }
}
