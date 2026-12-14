using System;
using UnityEngine;

[assembly: System.Runtime.CompilerServices.InternalsVisibleTo("Universal3C.Editor")]

namespace Universal3C.Controller
{
    /// <summary>
    /// 状态机里的一条单向箭头：从 FromMode 指向 ToMode。
    /// 普通的 C# 类（[Serializable]），存在驱动者的列表里（[SerializeReference]），只在面板里连线创建、选中编辑参数。
    /// 场景里存的是类名 + 命名空间 + 程序集，改了这三样要同时改场景，不然连好的线会丢。
    ///
    /// 不要直接继承这个类，继承 MovementTransition&lt;TFrom, TTo&gt;：在类上声明起点和终点的模式类型，
    /// 面板连线时按类型筛选，代码里 From / To 直接是对应的类型。
    ///
    /// 参数：Transition 可以有自己判断条件用的参数（比如移到挂点用多久），写成 [SerializeField] 字段；
    /// 和移动有关的数值从两端的模式读（比如起跳速度、落地的坡度标准）；要第三个模式的数值，加一个字段引用它。
    /// 每帧只检查当前模式出发的 Transition，按列表顺序，第一个满足条件的触发：先给 ToMode 换一份新的状态，再 OnTrigger，再切过去
    /// </summary>
    [Serializable]
    public abstract class MovementTransition
    {
        // ---------------- 参数 ----------------

        [Tooltip("箭头的起点")]
        [SerializeField] private MovementMode from;

        [Tooltip("箭头指向的模式")]
        [SerializeField] private MovementMode to;

        [Tooltip("停用：不检查这条线。运行中也能切，对比两条线时用")]
        [SerializeField, HideInInspector] private bool disabled;

        // 线条在面板里的弯曲（相对两个节点中点的偏移，(0, 0) 表示自动摆放；只给编辑器用）
        [SerializeField, HideInInspector] private Vector2 graphBend;

        // ---------------- 对外（属性、事件） ----------------

        public MovementMode FromMode => from;
        public MovementMode ToMode => to;

        /// <summary>停用了，不检查</summary>
        public bool Disabled => disabled;

        /// <summary>起点必须是哪种模式（MovementMode 表示任何模式）</summary>
        public abstract Type FromType { get; }

        /// <summary>终点必须是哪种模式</summary>
        public abstract Type ToType { get; }

        // ---------------- 对外的方法 ----------------

        /// <summary>设置箭头的两端（面板连线时用）</summary>
        internal void Connect(MovementMode fromMode, MovementMode toMode)
        {
            from = fromMode;
            to = toMode;
        }

        /// <summary>这两个模式能不能用这种 Transition 连起来（按类上声明的类型）</summary>
        public bool Accepts(MovementMode fromMode, MovementMode toMode) =>
            fromMode != null && toMode != null && FromType.IsInstanceOfType(fromMode) && ToType.IsInstanceOfType(toMode);

        /// <summary>检查两端：没问题返回 null，否则返回错误说明</summary>
        public string Validate() =>
            Accepts(from, to) ? null : $"{GetType().Name} 只能从 {TypeName(FromType)} 连到 {TypeName(ToType)}";

        /// <summary>条件满足就返回 true。这一步的输入在 ctx.Input 里</summary>
        public abstract bool Evaluate(MoverContext ctx);

        /// <summary>切换之前调用，比如起跳时给起跳速度</summary>
        public virtual void OnTrigger(MoverContext ctx) { }

        // ---------------- 内部 ----------------

        private static string TypeName(Type type) => type == typeof(MovementMode) ? "任何模式" : type.Name;
    }

    /// <summary>
    /// 在类上声明起点和终点的模式类型。
    /// TFrom 写 MovementMode 表示从任何模式出发都行。From / To 直接是对应的类型，不用转换
    /// </summary>
    [Serializable]
    public abstract class MovementTransition<TFrom, TTo> : MovementTransition
        where TFrom : MovementMode
        where TTo : MovementMode
    {
        public override Type FromType => typeof(TFrom);
        public override Type ToType => typeof(TTo);

        protected TFrom From => (TFrom)FromMode;
        protected TTo To => (TTo)ToMode;
    }
}
