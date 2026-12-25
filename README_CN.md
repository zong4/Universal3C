# Universal3C

[English](README.md)

Unity 第三人称游戏的「3C」：**角色移动、操控和镜头**。设计参考 UE 的 Mover 和 Gameplay Cameras。

![跑动、上滑索、抓单杠](Documentation~/images/demo.webp)

<sub>演示中的角色和动画来自作者的测试工程。包里只有代码和灰盒预制体。</sub>

> **预览版**（0.1.0-preview.1）：API 可能还会调整。编辑器菜单、Tooltip 和日志目前都是中文。

## 三个状态机怎么配合

![移动是主线；动画听过渡，镜头看模式](Documentation~/images/architecture.zh.png)

- **移动是主线**：`Mover` 在模式之间切换，不知道动画和镜头的存在。
- **动画听「线」**：订阅 `Mover.TransitionTriggered`，在回调里设置 Animator 参数。图中的 `CharacterAnimator` 由项目自己编写，不在包里。
- **镜头看「方框」**：`CameraDirector` 按当前模式选用对应的 Rig，并混合过去。

## 移动

![移动状态机](Documentation~/images/movement.zh.png)

除了图中的模式，包里还有两种载具模式：`VehicleMode`（坦克式操控）和 `VehicleAimMode`（相对镜头操控）。碰撞用胶囊扫描实现，不用 Rigidbody。角色能沿墙滑动、迈上台阶、贴地行走，也能站在 V 形沟里。

## 镜头

![按模式选 Rig，以及过渡栈](Documentation~/images/camera.zh.png)

| 阶段 | 挂在哪 | 模块 |
|---|---|---|
| Pivot | `CameraRig` | `TargetPivot`、`PivotLag` |
| Orbit | `CameraRig` | `OrbitInput`、`AutoRecenter`、`SteerTurn`、`YawLimit` |
| Framing | `CameraRig` | `BoomDistance`、`PitchDistance`、`ScrollZoom`、`ShoulderOffset`、`SpeedFov` |
| Collision | `CameraDirector` | `CameraCollision`（单个 Rig 的参数用 `CollisionSettings` 覆盖） |
| Effects | `CameraDirector` | `CameraShake` |

## 编辑器工具

三个窗口都在 **Window → 3C** 下。

**移动状态机**：选中挂了 `Mover` 的物体，查看它的模式和过渡。在这里可以连线、设置初始模式、拖动调整从同一模式出发的过渡的检查顺序。

![移动状态机窗口](Documentation~/images/editor-movement-graph.png)

**相机状态机**：选中挂了 `CameraDirector` 的相机。在这里给 Rig 勾选对应的模式，设置 Rig 之间的过渡时长和震动。

![相机状态机窗口](Documentation~/images/editor-camera-graph.png)

**回放**：给物体挂上 `RewindRecorder`，运行中按 **F9** 暂停，然后拖动时间轴。轨道上能看到移动模式、动画状态、镜头 Rig、触发的过渡，以及速度和镜头角度曲线。

![回放窗口](Documentation~/images/editor-rewind.png)

## 安装

需要 Unity 2022.3 或更新版本。在 **Window → Package Manager** 选择 **+ → Add package from git URL**，输入：

```
https://github.com/zong4/Universal3C.git
```

自带的 `DeviceInputSource` 通过旧 Input Manager 读输入。要用它，需要把 **Project Settings → Player → Active Input Handling** 设为 **Input Manager (Old)** 或 **Both**。

## 快速上手

1. **角色**。新建一个空物体，不旋转、缩放为 1。挂上 `Mover`、`DeviceInputSource`、`LocomotionMode` 和 `FallingMode`，再把 `DeviceInputSource` 拖到 Mover 的 **Input Source**。
   - 建一个直接子物体 `Collision`，局部位置为零、缩放为 1。挂上 `CapsuleCollider`，拖到 Mover 的 **Capsule**。角色用 Y 轴，Center Y 设为高度的一半。沿车身横放用 Z 轴，Center Y 设为半径。
   - 模型放在另一个子物体上。根物体只移动，胶囊跟随水平朝向，模型单独转向。载具模式下，Z 轴胶囊还会绕自身中心随坡面俯仰。
2. **过渡**：在移动状态机窗口里连线：Locomotion → Falling 用 `LeaveGroundTransition` 和 `JumpTransition`，Falling → Locomotion 用 `LandTransition`。
3. **镜头**：
   1. 给相机挂 `CameraDirector`，**Target** 设为角色。
   2. 在组件的右键菜单里选 **新建 Rig**。
   3. 给相机加一个空的子物体，拖到 Director 的 **View** 和 Mover 的 **Camera Transform**。
4. **运行**：点击 Game 视图，**WASD** 移动，**Shift** 冲刺，**空格** 跳跃，鼠标转视角。

要用手柄冲刺和转视角，先在 Input Manager 里加好对应的轴，再把轴名填进 `DeviceInputSource` 的字段。

## 扩展

| 想加 | 做法 |
|---|---|
| 输入源 | 继承 `InputSource`，在 `Read()` 里返回 `InputFrame`。接新 Input System、AI、回放都走这里 |
| 移动模式 | 继承 `MovementMode`，实现 `Tick`。模式自己的状态放在 `ModeData` 子类里，用 `ctx.GetData<T>(this)` 取。加上 `[ModeId("mygame:glide")]`，改类名后镜头绑定不会丢 |
| 模式过渡 | 继承 `MovementTransition<TFrom, TTo>`，标注 `[Serializable]`，实现 `Evaluate` 和 `OnTrigger` |
| 镜头模块 | 继承 `OptionalCameraModule`，实现 `Stage` 和 `Process` |

要自己推进模拟时，在 `Awake` 里把 `Mover.ManualUpdate` 设为 `true`，在镜头的 LateUpdate 之前调用 `Step(frame, dt)`。

如果你的脚本放在 asmdef 里，输入相关的类型引用 `Universal3C.Core`，其余按需引用 `Universal3C.Controller`、`Universal3C.Cameras`、`Universal3C.Animation`、`Universal3C.World` 或 `Universal3C.Rewind`。

## 示例

**Greybox**：在 Package Manager 里选 **Universal3C → Samples → Greybox → Import** 导入。示例包含 Block、Ramp、Stairs、Corner、LeaningWall 五个可调尺寸、带尺寸标注的预制体，以及一个按世界坐标画网格的着色器（URP 和内置管线都能用）。

包里还有面向 Humanoid 的动画工具：距离匹配、步幅缩放、脚锁定和脚步阶段同步。

## 许可证

[MIT](LICENSE.md) © 2026 Zong
