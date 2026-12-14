using UnityEngine;

namespace Universal3C.World
{
    /// <summary>灰盒上的可选标注。形状负责摆放，项目按自己的文字组件实现内容和字号</summary>
    public abstract class GreyboxLabel : MonoBehaviour
    {
        /// <summary>更新标注内容和字号，编辑器里只在值变化时记录修改</summary>
        public abstract void SetText(string text, float fontSize);

        /// <summary>记录文字组件的修改和预制体覆盖</summary>
        protected static void MarkChanged(Object target) => GreyboxShape.MarkChanged(target);
    }
}
