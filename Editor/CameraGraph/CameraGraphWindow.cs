using System.Collections.Generic;
using System.Linq;
using Universal3C.Cameras;
using Universal3C.Controller;
using UnityEditor;
using UnityEditor.Experimental.GraphView;
using UnityEngine;

namespace Universal3C.EditorTools
{
    /// <summary>
    /// 相机状态机面板（菜单 Window → 3C → 相机状态机），和移动状态机面板长得一样。
    /// - 选中带调度者的物体或它下面的 Rig，列出所有 Rig（节点）、「任何 Rig」节点和 Rig 之间的过渡（线）
    /// - 选中 Rig 节点：右边勾选这个 Rig 对应哪些移动模式（列的是跟随的目标上挂的移动模式）。
    ///   一个模式只能对应一个 Rig：已经在别的 Rig 上的灰掉、不能勾，要先去那个 Rig 上取消（Director 按模式找 Rig 时只取第一个，重复了后面的没用）
    /// - 连线（Shift + 拖，或者右键节点「连线」）：在 Director 的 transitions 表里加一条（一对 from → to 只有一条）。
    ///   选中线：右边改过渡时长、震动。线不分先后：对上好几条时 Director 取最具体的（A → B ＞ 任何 → B ＞ A → 任何）
    /// - 什么都不选：右边是总览（没对上时的过渡时长，画不出来的条目）
    /// - 数据还是 Rig 的 modes 和 Director 的 transitions，Director 的规则不变；这里只是换一种方式编辑
    /// - 运行时当前 Rig 亮青色边框
    /// 所有修改都走 Unity 的 Undo。
    /// 分工：找 Director、重建这些窗口的通用部分在窗口基类；这里管右边的参数面板；图在单独的类里
    /// </summary>
    public class CameraGraphWindow : StateGraphWindow<CameraDirector>
    {
        // ---------------- 运行时状态 ----------------

        private CameraGraphView _graph;

        // ---------------- 对外的方法 ----------------

        [MenuItem("Window/3C/相机状态机")]
        public static void Open() => GetWindow<CameraGraphWindow>("相机状态机");

        // ---------------- 窗口的通用部分（StateGraphWindow） ----------------

        protected override string HelpText => "右键空白：新建 Rig　·　右键节点 / Shift + 拖：连线　·　拖箭头：弯曲　·　选中节点：配移动模式　·　Delete：删线";

        protected override string EmptyHint => "选中一个带 CameraDirector 的物体（比如 Main Camera）";

        protected override StateGraphView CreateGraph() => _graph = new CameraGraphView(this);

        protected override void LoadGraph(CameraDirector target) => _graph.Load(target);

        // 选中 Director 或它下面的 Rig 都算
        protected override CameraDirector FromSelection(GameObject go) => go.GetComponentInParent<CameraDirector>();

        // Rig 加了、删了、改名了，或者 transitions 表变了（两头是哪个 Rig、线旁边写的字）
        protected override int ComputeSignature(CameraDirector target)
        {
            int hash = 17;
            foreach (CameraRig rig in target.GetComponentsInChildren<CameraRig>(true))
                hash = hash * 31 + rig.GetInstanceID() * 7 + rig.name.GetHashCode();
            SerializedObject so = TargetObject();
            so.Update();
            SerializedProperty list = so.FindProperty("transitions");
            hash = hash * 31 + list.arraySize;
            for (int i = 0; i < list.arraySize; i++)
            {
                SerializedProperty e = list.GetArrayElementAtIndex(i);
                hash = hash * 31 + e.FindPropertyRelative("from").objectReferenceInstanceIDValue;
                hash = hash * 31 + e.FindPropertyRelative("to").objectReferenceInstanceIDValue;
                hash = hash * 31 + CameraGraphView.EdgeLabel(e).GetHashCode();
            }
            return hash;
        }

        protected override void UpdatePlaying(CameraDirector target) => _graph.HighlightCurrent(target.CurrentRig);

        // ---------------- 右边的参数面板 ----------------

        protected override void DrawDetails(GraphElement selected)
        {
            if (selected is EdgeHandle handle)
                DrawTransition(handle.Index);
            else if (selected is RigNode node && node.Rig != null)
                DrawRig(node.Rig);
            else if (selected is AnyNode)
                EditorGUILayout.HelpBox("「任何 Rig」：从它连出去的线，从任何 Rig 切过来都用；连到它的线，切到任何 Rig 都用。" +
                                        "（就是 transitions 表里 from / to 为空）", MessageType.Info);
            else
                DrawOverview();
        }

        // ---------------- 右边：Rig（选中 Rig 节点） ----------------

        private void DrawRig(CameraRig rig)
        {
            EditorGUILayout.LabelField(rig.name, EditorStyles.boldLabel);
            if (GUILayout.Button("在 Hierarchy 里选中（编辑模块）"))
                Selection.activeGameObject = rig.gameObject;

            EditorGUILayout.Space();
            EditorGUILayout.LabelField("对应的移动模式", EditorStyles.miniBoldLabel);
            Mover mover = Target.Target != null ? Target.Target.GetComponent<Mover>() : null;
            if (mover == null)
            {
                EditorGUILayout.HelpBox("Director 的 target 上没有 Mover，列不出模式。", MessageType.Warning);
                return;
            }

            List<CameraRig> rigs = Target.GetComponentsInChildren<CameraRig>(true).ToList();
            var bindings = new ModeBindings(mover.GetComponents<MovementMode>());
            foreach (var type in bindings.Types)
            {
                string id = bindings.Id(type);
                if (bindings.Ambiguous(id))
                {
                    EditorGUILayout.HelpBox($"模式 ID 冲突：{id}。请用 ModeId 指定唯一标识。", MessageType.Error);
                    continue;
                }
                string key = bindings.Binding(rig, type);
                bool on = key != null;
                CameraRig other = on ? null : rigs.FirstOrDefault(r => r != rig && bindings.Binding(r, type) != null);
                string name = bindings.Ambiguous(type.Name) ? $"{type.FullName} ({type.Assembly.GetName().Name})" : type.Name;
                string label = other != null ? $"{name}（已在 {other.name}）" : name;
                bool now;
                using (new EditorGUI.DisabledScope(other != null))
                    now = EditorGUILayout.ToggleLeft(label, on);
                if (now == on)
                    continue;
                SetMode(rig, key ?? id, now);
                _graph.RefreshModes();   // 节点上的小字跟着变（不重建，选中的节点不丢）
            }

            // 写着、但目标上没有的模式（比如模式组件删掉了、类改名了）：永远匹配不上，给个删除按钮
            foreach (string mode in rig.Modes.Where(m => bindings.Resolve(m) == null).ToList())
            {
                EditorGUILayout.BeginHorizontal();
                EditorGUILayout.LabelField(bindings.Ambiguous(mode) ? $"{mode}（重名，请重新绑定）" : $"{mode}（Mover 上没有）", EditorStyles.miniLabel);
                if (GUILayout.Button("去掉", GUILayout.Width(50)))
                {
                    SetMode(rig, mode, false);
                    _graph.RefreshModes();
                }
                EditorGUILayout.EndHorizontal();
            }
        }

        // ---------------- 右边：过渡（选中线） ----------------

        private void DrawTransition(int index)
        {
            SerializedObject so = TargetObject();
            so.Update();
            SerializedProperty list = so.FindProperty("transitions");
            if (index >= list.arraySize)
                return;
            SerializedProperty element = list.GetArrayElementAtIndex(index);

            EditorGUILayout.LabelField($"{EndName(element, "from")} → {EndName(element, "to")}", EditorStyles.boldLabel);
            EditorGUILayout.Space();
            EditorGUI.BeginChangeCheck();
            EditorGUILayout.PropertyField(element.FindPropertyRelative("blendTime"), new GUIContent("过渡时长（秒）"));
            EditorGUILayout.PropertyField(element.FindPropertyRelative("shakeAmplitude"), new GUIContent("震动角度（度，0 = 不震）"));
            EditorGUILayout.PropertyField(element.FindPropertyRelative("shakeDuration"), new GUIContent("震动时长（秒）"));
            bool changed = EditorGUI.EndChangeCheck();
            if (element.FindPropertyRelative("shakeAmplitude").floatValue > 0f)
                DrawShakeCheck();

            // 不分先后，对上好几条时用最具体的：这条在哪些切换时会被更具体的线盖过
            EditorGUILayout.Space();
            EditorGUILayout.HelpBox(PriorityHint(element), MessageType.None);
            EditorGUILayout.Space();
            bool resetShape = GUILayout.Button("线条恢复自动摆放");

            if (resetShape)
            {
                element.FindPropertyRelative("graphBend").vector2Value = Vector2.zero;
                so.ApplyModifiedProperties();
                SelectAfterRebuild = index;
                EditorApplication.delayCall += Rebuild;
                return;
            }
            so.ApplyModifiedProperties();
            if (changed)
            {
                _graph.RefreshLabels();   // 线旁边的字跟着变（不重建，选中的线不丢）
                RefreshSignature();
            }
        }

        // 线上配了震动，但 Director 上没有开着的震动模块：切换时只会叫开着的震动模块去震，这条的震动会被跳过
        private void DrawShakeCheck()
        {
            CameraShake[] shakes = Target.GetComponents<CameraShake>();
            if (shakes.Any(s => s.enabled))
                return;
            if (shakes.Length == 0)
            {
                EditorGUILayout.HelpBox("Director 上没有 CameraShake 组件，这条线的震动不会生效。", MessageType.Warning);
                if (GUILayout.Button("添加 CameraShake"))
                    Undo.AddComponent<CameraShake>(Target.gameObject);
            }
            else
            {
                EditorGUILayout.HelpBox("Director 上的 CameraShake 关着，这条线的震动不会生效。", MessageType.Warning);
                if (GUILayout.Button("打开 CameraShake"))
                {
                    Undo.RecordObject(shakes[0], "打开 CameraShake");
                    shakes[0].enabled = true;
                }
            }
        }

        // ---------------- 右边：总览（什么都没选） ----------------

        private void DrawOverview()
        {
            EditorGUILayout.HelpBox("点一条线，改这个过渡的时长和震动；点一个 Rig 节点，配它对应的移动模式。" +
                                    "Rig 的模块在 Inspector 里改（右键节点「在 Hierarchy 里选中」）。\n" +
                                    "线不分先后：一次切换对上好几条时，用最具体的（A → B ＞ 任何 → B ＞ A → 任何 ＞ 任何 → 任何），都对不上用下面的时长。",
                                    MessageType.Info);
            SerializedObject so = TargetObject();
            so.Update();
            EditorGUILayout.Space();
            EditorGUILayout.PropertyField(so.FindProperty("defaultBlendTime"), new GUIContent("没对上时的过渡时长（秒）"));

            // 画不出来的条目：在图里看不到，但 Director 照样会用，列出来
            SerializedProperty list = so.FindProperty("transitions");
            int remove = -1;
            bool header = false;
            for (int i = 0; i < list.arraySize; i++)
            {
                if (_graph.IsDrawn(i))
                    continue;
                if (!header)
                {
                    EditorGUILayout.Space();
                    EditorGUILayout.LabelField("图里画不出来的条目（Director 照样会用）", EditorStyles.miniBoldLabel);
                    header = true;
                }
                SerializedProperty e = list.GetArrayElementAtIndex(i);
                EditorGUILayout.BeginHorizontal();
                string why = IsDuplicate(list, i) ? "重复：同一对前面已经有一条，Director 只用前面那条" : WhyHidden(e);
                EditorGUILayout.LabelField($"{i + 1}. {Describe(e)}（{why}）", EditorStyles.wordWrappedMiniLabel);
                if (GUILayout.Button("删除", GUILayout.Width(50)))
                    remove = i;
                EditorGUILayout.EndHorizontal();
            }
            if (remove >= 0)
            {
                list.DeleteArrayElementAtIndex(remove);
                EditorApplication.delayCall += Rebuild;
            }
            so.ApplyModifiedProperties();
        }

        // ---------------- 内部：表的条目 ----------------

        // 线的一端是哪个 Rig（空 = 任何）。引用丢了的（Rig 被删了），Director 运行时也当成空，这里一样
        private static Object End(SerializedProperty element, string side) => element.FindPropertyRelative(side).objectReferenceValue;

        private static bool Lost(SerializedProperty element, string side)
        {
            SerializedProperty p = element.FindPropertyRelative(side);
            return p.objectReferenceValue == null && p.objectReferenceInstanceIDValue != 0;
        }

        private static string EndName(SerializedProperty element, string side)
        {
            if (Lost(element, side))
                return "（丢了的 Rig）";
            Object rig = End(element, side);
            return rig != null ? rig.name : "任何 Rig";
        }

        private static string Describe(SerializedProperty element) =>
            $"{EndName(element, "from")} → {EndName(element, "to")}，{CameraGraphView.EdgeLabel(element)}";

        // 选中线下面的提示：这条什么时候用、什么时候被更具体的盖过
        private static string PriorityHint(SerializedProperty element)
        {
            bool anyFrom = End(element, "from") == null, anyTo = End(element, "to") == null;
            string from = EndName(element, "from"), to = EndName(element, "to");
            if (!anyFrom && !anyTo)
                return $"从 {from} 切到 {to} 时用这条（两头都指定了，最优先）。";
            if (anyFrom && !anyTo)
                return $"切到 {to} 时用这条；另外有从某个 Rig 连到 {to} 的线（A → {to}）的话，从 A 切过来时用那条。";
            if (!anyFrom)
                return $"从 {from} 切走时用这条；另外有连到 B 的线（{from} → B，或者 任何 → B）的话，切到 B 时用那条。";
            return "每次切换都对得上，优先级最低：有任何更具体的线都用那条。";
        }

        // 前面有没有同一对 from → to 的（重复的只用第一条）
        private static bool IsDuplicate(SerializedProperty list, int index)
        {
            SerializedProperty e = list.GetArrayElementAtIndex(index);
            for (int j = 0; j < index; j++)
            {
                SerializedProperty o = list.GetArrayElementAtIndex(j);
                if (End(o, "from") == End(e, "from") && End(o, "to") == End(e, "to"))
                    return true;
            }
            return false;
        }

        private static string WhyHidden(SerializedProperty element)
        {
            if (Lost(element, "from") || Lost(element, "to"))
                return "引用的 Rig 不在了，运行时被当成「任何 Rig」";
            Object from = End(element, "from"), to = End(element, "to");
            if (from == to)
                return from == null ? "两头都是任何 Rig：每次切换都对得上，优先级最低" : "两头是同一个 Rig：Director 不会切到自己，用不到";
            return "引用的 Rig 不在这个 Director 下面";
        }

        // 往 Rig 的 modes 里加、删一个标识（走 SerializedObject，可以撤销）
        private static void SetMode(CameraRig rig, string mode, bool on)
        {
            var so = new SerializedObject(rig);
            SerializedProperty list = so.FindProperty("modes");
            int index = -1;
            for (int i = 0; i < list.arraySize; i++)
                if (list.GetArrayElementAtIndex(i).stringValue == mode)
                    index = i;
            if (on && index < 0)
            {
                list.arraySize++;
                list.GetArrayElementAtIndex(list.arraySize - 1).stringValue = mode;
            }
            else if (!on && index >= 0)
            {
                list.DeleteArrayElementAtIndex(index);
            }
            so.ApplyModifiedProperties();
        }
    }
}
