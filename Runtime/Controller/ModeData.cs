namespace Universal3C.Controller
{
    /// <summary>
    /// 一个模式自己的状态：每个需要的模式定义一个子类，实例存在上下文里，不存在模式组件上
    /// （轨迹预测拷贝上下文往后模拟，存在组件上的话会改到真实的角色）。
    /// 默认浅拷贝。派生类持有可变集合时必须重写 Clone，复制自己拥有的数据。场景引用在预测时只读。
    /// </summary>
    public abstract class ModeData
    {
        public virtual ModeData Clone() => (ModeData)MemberwiseClone();
    }
}
