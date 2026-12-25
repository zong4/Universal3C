# Universal3C

[中文说明](README_CN.md)

Third-person **character movement, controls and camera** for Unity, inspired by Unreal Engine's Mover and Gameplay Cameras.

![Running, ziplining and swinging on a bar](Documentation~/images/demo.webp)

<sub>The character and animations come from the author's test project. The package contains the code and the greybox prefabs only.</sub>

> **Preview** (0.1.0-preview.1): the API may still change. Editor menus, tooltips and log messages are in Chinese.

## How it fits together

![Movement drives; animation listens to transitions; the camera picks a rig per mode](Documentation~/images/architecture.en.png)

- **Movement leads.** `Mover` switches between modes and does not know that animation or the camera exist.
- **Animation listens to transitions.** Subscribe to `Mover.TransitionTriggered` and set Animator parameters. `CharacterAnimator` in the picture is project code; the package does not include it.
- **The camera watches the mode.** `CameraDirector` uses the rig bound to the current mode and blends to it.

## Movement

![Movement state machine](Documentation~/images/movement.en.png)

Besides the modes above, the package has two vehicle modes: `VehicleMode` (tank controls) and `VehicleAimMode` (camera-relative). Collision uses capsule sweeps instead of a Rigidbody: the character slides along walls, steps up ledges, snaps to the ground and stands in V-shaped ditches.

## Camera

![Camera rigs per mode and the blend stack](Documentation~/images/camera.en.png)

| Stage | Where | Modules |
|---|---|---|
| Pivot | `CameraRig` | `TargetPivot`, `PivotLag` |
| Orbit | `CameraRig` | `OrbitInput`, `AutoRecenter`, `SteerTurn`, `YawLimit` |
| Framing | `CameraRig` | `BoomDistance`, `PitchDistance`, `ScrollZoom`, `ShoulderOffset`, `SpeedFov` |
| Collision | `CameraDirector` | `CameraCollision` (per-rig overrides: `CollisionSettings`) |
| Effects | `CameraDirector` | `CameraShake` |

## Editor tools

All three windows are under **Window → 3C**.

**移动状态机 (movement graph).** Select the object with `Mover` to see its modes and transitions. You can connect modes, set the start mode, and reorder the transitions that leave a mode.

![Movement graph window](Documentation~/images/editor-movement-graph.png)

**相机状态机 (camera graph).** Select the camera with `CameraDirector` to bind rigs to modes and set the blend time and shake of each rig transition.

![Camera graph window](Documentation~/images/editor-camera-graph.png)

**回放 (rewind).** Add `RewindRecorder` to an object, press **F9** during play, and scrub through the recording. The tracks show the movement mode, animation state, camera rig, transition events, velocity and camera angle.

![Rewind window](Documentation~/images/editor-rewind.png)

## Install

You need Unity 2022.3 or later. In **Window → Package Manager**, choose **+ → Add package from git URL** and enter:

```
https://github.com/zong4/Universal3C.git
```

The built-in `DeviceInputSource` reads the legacy Input Manager. To use it, set **Project Settings → Player → Active Input Handling** to **Input Manager (Old)** or **Both**.

## Quick start

1. **Character.** Create an empty object with no rotation and a scale of 1. Add `Mover`, `DeviceInputSource`, `LocomotionMode` and `FallingMode`, then drag `DeviceInputSource` into the Mover's **Input Source**.
   - Create a direct child named `Collision` with zero local position and unit scale. Add a `CapsuleCollider` and assign it to the Mover's **Capsule**. For an upright character, use Y-Axis and set Center Y to half the height. For a horizontal vehicle capsule, use Z-Axis and set Center Y to the radius.
   - Put the model on a separate child. The root only translates. The capsule follows the movement state's heading, and the model turns independently. In vehicle modes, a Z-axis capsule also pitches around its center to follow the slope.
2. **Transitions.** In the movement graph, connect Locomotion → Falling with `LeaveGroundTransition` and `JumpTransition`, and Falling → Locomotion with `LandTransition`.
3. **Camera.**
   1. Add `CameraDirector` to the camera and set **Target** to the character.
   2. From the component's context menu, choose **新建 Rig** (new rig).
   3. Add an empty child to the camera and assign it to the Director's **View** and the Mover's **Camera Transform**.
4. **Play.** Click the Game view, then move with **WASD**, sprint with **Shift**, jump with **Space** and look around with the mouse.

To use a gamepad for sprint and look, add those axes in the Input Manager and type their names into the `DeviceInputSource` fields.

## Extend

| Add | How |
|---|---|
| Input source | Derive from `InputSource` and return an `InputFrame` from `Read()`. Use this for the new Input System, AI or replays |
| Movement mode | Derive from `MovementMode` and implement `Tick`. Keep per-mode state in a `ModeData` subclass and read it with `ctx.GetData<T>(this)`. Add `[ModeId("mygame:glide")]` so camera bindings survive renames |
| Transition | Derive from `MovementTransition<TFrom, TTo>` and mark it `[Serializable]`. Implement `Evaluate` and `OnTrigger` |
| Camera module | Derive from `OptionalCameraModule` and implement `Stage` and `Process` |

To step the simulation yourself, set `Mover.ManualUpdate = true` in `Awake` and call `Step(frame, dt)` before the camera's LateUpdate.

If your scripts use an asmdef, reference `Universal3C.Core` for input types, plus `Universal3C.Controller`, `Universal3C.Cameras`, `Universal3C.Animation`, `Universal3C.World` or `Universal3C.Rewind` as needed.

## Samples

**Greybox.** To import it, select **Universal3C → Samples → Greybox → Import** in the Package Manager. It contains resizable Block, Ramp, Stairs, Corner and LeaningWall prefabs with measurement labels. It also contains a world-space grid shader that works in URP and the Built-in Render Pipeline.

The package also includes animation helpers for Humanoid rigs: distance matching, stride warping, foot locking and foot-phase sync.

## License

[MIT](LICENSE.md) © 2026 Zong
