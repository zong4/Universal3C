using UnityEngine;

namespace Universal3C.Core
{
    /// <summary>
    /// 字段在 Inspector 里显示成灰色、不能改：给"由代码决定、只是让人看一眼"的值用。画法在编辑器程序集里
    /// </summary>
    public class ReadOnlyAttribute : PropertyAttribute { }
}
