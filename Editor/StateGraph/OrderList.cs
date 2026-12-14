using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditorInternal;

namespace Universal3C.EditorTools
{
    /// <summary>
    /// 参数面板里"会互相影响的几条线"的列表（现在只有移动状态机用：同一个起点出发的 Transition；相机状态机的线不分先后）：
    /// 从上往下是检查顺序（第一个对上的生效），可以拖动排序。
    /// 只排序：点、拖都不切换选中的线。数据不在这里改：拖完一次，Draw 返回"在 transitions 里从第几条挪到第几条"，由窗口去挪。
    /// ReorderableList 要跨事件保留拖动状态，所以窗口持有一个、跨帧复用，这组线（下标）变了才重建
    /// </summary>
    public class OrderList
    {
        // ---------------- 运行时状态 ----------------

        private ReorderableList _list;
        private List<int> _slots = new List<int>();    // 列表显示的下标（在 transitions 里的），拖动时 ReorderableList 会直接改它
        private List<int> _before = new List<int>();   // 拖之前的，用来算从哪挪到哪
        private Func<int, string> _label;              // 第 i 条（在 transitions 里的下标）显示什么
        private (int from, int to)? _move;              // 这一次拖完了：从第 from 条挪到第 to 条
        private int _selected = -1;                     // 加粗的那条（现在选中的线）

        // ---------------- 对外的方法 ----------------

        /// <summary>
        /// 画列表。siblings：要列出的线在 transitions 里的下标（按现在的顺序）；selected：现在选中的那条；label：第 i 条显示什么（前面会加序号）。
        /// 这一次拖完了就返回 (from, to)：要在 transitions 里把第 from 条挪到第 to 条（MoveArrayElement）；没拖返回 null
        /// </summary>
        public (int from, int to)? Draw(List<int> siblings, int selected, Func<int, string> label)
        {
            _label = label;
            bool rebuilt = false;
            if (_list == null || !_before.SequenceEqual(siblings))
            {
                rebuilt = true;
                _before = new List<int>(siblings);
                _slots = new List<int>(siblings);
                _list = new ReorderableList(_slots, typeof(int), true, false, false, false)
                {
                    drawElementCallback = (rect, i, active, focused) =>
                    {
                        int gi = _slots[i];
                        EditorGUI.LabelField(rect, $"{i + 1}.  {_label(gi)}", gi == _selected ? EditorStyles.boldLabel : EditorStyles.label);
                    },
                    onReorderCallbackWithDetails = (l, oldIndex, newIndex) => _move = (_before[oldIndex], _before[newIndex]),
                };
            }
            // 高亮选中的那行：只在列表新建、或者选中的 Transition 换了时设。
            // 不能每帧设：拖动时 ReorderableList 靠 index 记着正在拖哪一行，每帧改回去的话拖动就不起作用
            if (rebuilt || selected != _selected)
                _list.index = _slots.IndexOf(selected);
            _selected = selected;
            _list.DoLayoutList();

            (int from, int to)? move = _move;
            _move = null;
            // 拖完以后下次重建：ReorderableList 已经把 _slots 改成了拖完的顺序，可这组线还是占着原来那几个下标
            // （只是每个位置上是哪条换了），按下标比较看不出变化，不重建的话每行显示的和实际的错开
            if (move.HasValue)
                _list = null;
            return move;
        }

        /// <summary>MoveArrayElement(from, to) 以后，原来第 i 条到了第几条：挪的那条到 to，中间的往回或往前错一位</summary>
        public static int IndexAfterMove(int i, int from, int to)
        {
            if (i == from)
                return to;
            if (from < to && i > from && i <= to)
                return i - 1;
            if (to < from && i >= to && i < from)
                return i + 1;
            return i;
        }
    }
}
