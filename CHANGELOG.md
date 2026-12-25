# Changelog

All notable changes to this package are documented here. The format follows [Keep a Changelog](https://keepachangelog.com/en/1.1.0/), and versions follow [Semantic Versioning](https://semver.org/).

## [Unreleased]

### Added

- **Vehicles**:
  - Horizontal (Z-axis) capsules. In vehicle modes the capsule pitches with the slope.
  - Turning in place is checked first and cancelled if it would push the capsule into an obstacle.
  - Leaving the ground keeps the vertical speed of the slope. With `Gravity` ground follow, gravity already reduces that speed while the vehicle follows a crest, so a slow vehicle does not hop at the edge.
  - **Ground Follow** on the vehicle modes. `FixedDistance` (default) snaps to any ground within reach. `Gravity` lets go when the ground drops away faster than free fall, so a fast vehicle takes off from a ramp.
  - **Air Level Speed** on `FallingMode` levels a pitched capsule in the air. Upright capsules are not affected.

### Changed

- **Breaking**: `Mover` no longer uses a `CapsuleCollider` on its own object. Put the collider on a direct child and assign it to **Capsule**.
- **Breaking**: gravity moved from `FallingMode` to `Mover`. Values other than the default 20 must be set again on the Mover. `FallingMode.Gravity` is removed; modes and transitions read `ctx.Gravity`.
- **Breaking**: `Mover.ManualUpdate` is no longer shown in the Inspector. Set it from code in `Awake`.
- The rewind window shows "—" on the animation track when no Animator is assigned.

## [0.1.0-preview.1] - 2026-12-15

First public preview for Unity 2022.3.

### Added

- **Movement**:
  - `Mover`, which runs a state machine of movement modes and transitions on capsule-sweep collision.
  - Modes: Locomotion, Falling, Zipline, Bar, Lerp, Vehicle and VehicleAim.
  - Transitions: jump, land, leave ground, hit and predicted attach, attach, attach cancel, zipline end and bar release.
- **Input**: `InputSource` and `InputFrame` abstractions; `DeviceInputSource` for the legacy Input Manager, with optional gamepad sprint and look axes; and the `GameplayInput` switch, which turns gameplay input and cursor lock on or off.
- **Camera**: `CameraDirector` and `CameraRig`, which blend rigs through a blend stack, and modules for all five stages:
  - Pivot: `TargetPivot`, `PivotLag`
  - Orbit: `OrbitInput`, `AutoRecenter`, `SteerTurn`, `YawLimit`
  - Framing: `BoomDistance`, `PitchDistance`, `ScrollZoom`, `ShoulderOffset`, `SpeedFov`
  - Collision: `CameraCollision`, `CollisionSettings`
  - Effects: `CameraShake`
- **Animation**: distance matching, stride warping, foot locking and foot-phase sync, with a `DistanceCurves` asset and an editor baker that generates it.
- **Debugging**: `RewindRecorder` and the rewind window. Press F9 to pause, then scrub through recorded frames.
- **Editor**: movement and camera graph windows under **Window → 3C**.
- **World**: zipline and bar attachables, and resizable greybox shapes (Block, Ramp, Stairs, Corner and LeaningWall) that can show measurement labels through `GreyboxLabel` / `GreyboxTextLabel`.
- **Greybox sample**:
  - five labelled prefabs
  - a world-space grid shader for URP and the Built-in Render Pipeline
  - grid materials

  It contains no characters, animations or scenes.

[0.1.0-preview.1]: https://github.com/zong4/Universal3C/commits/main
