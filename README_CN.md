# Universal3C

Universal3C 提供角色移动、输入和第三人称镜头。角色上的移动模式决定怎么移动，过渡决定什么时候切换。镜头按移动模式选择 Rig。只需要移动时，可以单独用 Mover。

## 运行示例

1. 在 Unity 2022.3 工程中将 Active Input Handling 设为 **Input Manager (Old)** 或 **Both**。示例默认使用内置渲染管线。
2. 在 **Window → Package Manager** 选择 **+ → Add package from git URL**，输入 `https://github.com/zong4/Universal3C.git`。本地开发时，选 **Add package from disk** 并打开包根目录的 `package.json`。如果已有 `.tgz` 压缩包，选 **Add package from tarball**。
3. 在 **Universal3C → Samples → Third Person** 选择 **Import**。在 Project 窗口搜索 `t:Scene ThirdPerson`，双击 `Assets/Samples` 下的 `ThirdPerson.unity`。已导入过的示例可以直接打开。
4. 进入 Play 模式，点击 Game 视图锁定鼠标。用 **WASD** 移动，**左 Shift** 冲刺，**空格** 跳跃，移动鼠标转动视角，滚轮缩放。

往前走上台阶，跳过平台间隙。左边的跨栏逐个升高，右边的墙可以用来观察镜头避障。

**直接使用源码**时，如果框架已经放在 `Assets` 下，跳过包安装。Unity 会忽略 `Samples~`。把其中的 `ThirdPerson` 文件夹连同内部的 `.meta` 文件复制到 `Assets/Samples/Universal3C/`，等导入完成后双击场景。同一工程只保留一份可见的示例。

**URP 或 HDRP 工程**需要转换导入副本中 `Materials` 下的四个 Standard 材质。URP 可使用 Lit，保留原颜色作为 Base Color，Smoothness 设为 0.15。无需修改项目渲染管线。

## 搭建灰盒

示例的 **Greybox** 文件夹提供方块、斜坡、台阶、墙角和前倾墙五个预制体。拖入场景后，在根组件上改尺寸即可调整模型和碰撞体。台阶复用预先摆好的 64 级。默认不依赖文字包。需要显示数值时，继承 `Universal3C.World.GreyboxLabel` 并实现 `SetText(string text, float fontSize)`，把子物体上的组件拖到形状的 **Label** 字段。

## 查看组件如何配合

| 选中对象 | Window → 3C 下的窗口 | 查看内容 |
|---|---|---|
| Player | 移动状态机 | 地面和下落模式之间的起跳、走出平台和落地过渡 |
| Main Camera | 相机状态机 | 默认跟随 Rig 及其镜头模块 |
| Rewind | 回放 | 运行中按 F9 暂停，拖动时间轴查看已录制的姿势 |

## 接入自己的角色

保持角色根物体无旋转、缩放为 1，模型作为子物体独立转向。自动驱动时每帧读取一次输入。仅启用新输入系统的工程需要继承 `Universal3C.Inputs.InputSource`，实现 `Read()` 返回 `InputFrame`，把该组件接到 Mover。内置 F9 快捷键依赖旧输入系统。

手动驱动时先开启 `Mover.ManualUpdate`，在镜头 LateUpdate 前调用 `Step(frame, dt)`。同一渲染帧推进多步时，跳跃按下事件只提交一次，把累计鼠标和滚轮增量放在最后一步。未推进时镜头读到空输入。

| 扩展点 | 接入方式 |
|---|---|
| 移动模式 | 继承 `MovementMode`，实现 `Tick`，挂到 Mover 所在物体。用 `ctx.GetData<T>(this)` 取得模式状态。若 `ModeData` 持有可变集合，重写 `Clone()` 复制集合。用稳定的 `[ModeId("mygame:glide")]` 保留镜头绑定 |
| 模式过渡 | 继承 `MovementTransition<TFrom, TTo>`，标注 `[System.Serializable]` 并提供公共无参构造。用 `Evaluate` 判断，在 `OnTrigger` 初始化目标状态。通过移动状态机窗口连线。监听 `TransitionTriggered` 时读取事件参数的 `FromMode` 和 `ToMode` |
| 镜头模块 | 继承 `OptionalCameraModule`，实现 `Stage` 和 `Process`。Pivot、Orbit、Framing 挂到 CameraRig，Collision、Effects 挂到 CameraDirector |

使用自定义 asmdef 时，输入类型位于 `Universal3C.Inputs` 命名空间，程序集引用填 `Universal3C.Core`。移动和镜头分别引用 `Universal3C.Controller` 和 `Universal3C.Cameras`。

包依赖 Unity 内置的物理、动画和 UI Elements 模块。迁移已有工程时保留原脚本的元数据，避免同时安装包并保留 Assets 下的同一份框架。

## 许可证

[MIT 许可证](LICENSE.md) · Copyright (c) 2026 Zong
