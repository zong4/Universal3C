# Universal3C

[中文说明](README_CN.md)

Universal3C is a Unity package for third-person character movement, controls and cameras. Attach movement modes to a character, connect them with transitions, and select camera rigs by mode. The controller also works without a camera.

## Try the sample

1. In Unity 2022.3, set Active Input Handling to **Input Manager (Old)** or **Both**. The sample uses the Built-in Render Pipeline by default.
2. In **Window → Package Manager**, choose **+ → Add package from git URL** and enter `https://github.com/zong4/Universal3C.git`. For a local checkout, use **Add package from disk** and select `package.json`. For a `.tgz` archive, use **Add package from tarball**.
3. Select **Universal3C → Samples → Third Person → Import**. In the Project window, search for `t:Scene ThirdPerson` and double-click `ThirdPerson.unity` under `Assets/Samples`. If already imported, open the scene directly.
4. Enter Play mode and click the Game view. Use **WASD** to move, **Left Shift** to sprint, **Space** to jump, the mouse to orbit and the wheel to zoom.

Climb the center steps and jump across the gap. The left lane has hurdles of increasing height. Orbit near the walls on the right to see how the camera handles obstacles.

**Using the source under Assets** — Skip package installation. Unity ignores `Samples~`. Copy its `ThirdPerson` folder, including the `.meta` files inside, to `Assets/Samples/Universal3C/`. Double-click the scene after import. Keep only one visible copy of the sample per project.

**URP and HDRP** — Convert the four Standard materials in the imported sample's `Materials` folder. For URP, use Lit with the original colors as Base Color and a Smoothness of 0.15. Keep the project's render pipeline unchanged.

## Build a course

The sample's **Greybox** folder contains Block, Ramp, Stairs, Corner and LeaningWall prefabs. Drag them into a scene and edit the dimensions on the root component. Stairs reuse up to 64 existing steps. The shapes work without a text package. To display measurements, subclass `Universal3C.World.GreyboxLabel`, implement `SetText(string text, float fontSize)`, and assign the child component to the shape's **Label** field.

## Inspect the setup

The editor menus are currently in Chinese.

| Select | Open under Window → 3C | What to inspect |
|---|---|---|
| Player | 移动状态机 | The jump, walk-off and landing transitions between two modes |
| Main Camera | 相机状态机 | The default follow rig and its camera modules |
| Rewind | 回放 | Press F9 during play, then scrub recorded poses while paused |

Keep the player root unrotated and at unit scale. Rotate the visual child independently.

## Extend the controller

Implement `Universal3C.Inputs.InputSource.Read()` to supply an `InputFrame` and assign the component to the Mover. Projects using only the new Input System need their own adapter. The built-in F9 shortcut uses the legacy Input Manager.

For manual simulation, enable `Mover.ManualUpdate` and call `Step(frame, dt)` before the camera's LateUpdate. If several steps share a render frame, submit each jump press once and include accumulated mouse and wheel deltas in the last step. The camera reads empty input on frames without a step.

| Extension | How to connect it |
|---|---|
| Movement mode | Derive from `MovementMode`, implement `Tick` and attach the component alongside Mover. Access mode state with `ctx.GetData<T>(this)`. Override `ModeData.Clone()` to copy owned mutable collections. Use a stable `[ModeId("mygame:glide")]` to preserve camera bindings |
| Transition | Derive from `MovementTransition<TFrom, TTo>` with `[System.Serializable]` and a public parameterless constructor. Test conditions in `Evaluate` and initialize target state in `OnTrigger`. Connect modes in the movement graph. In `TransitionTriggered` handlers, read `FromMode` and `ToMode` from the event argument |
| Camera module | Derive from `OptionalCameraModule` and implement `Stage` and `Process`. Attach Pivot, Orbit and Framing modules to CameraRig. Attach Collision and Effects modules to CameraDirector |

If you use an asmdef, reference `Universal3C.Core` for types in the `Universal3C.Inputs` namespace. Reference `Universal3C.Controller` for movement and `Universal3C.Cameras` for cameras.

The package uses Unity's built-in physics, animation and UI Elements modules. Do not install a second copy alongside the same framework under `Assets`. Preserve the original script metadata when migrating scenes.

## License

[MIT License](LICENSE.md) · Copyright (c) 2026 Zong
