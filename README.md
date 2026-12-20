# RiseOn Paint

Unity developers use `com.riseon.paint` to paint colors or masks and to erase or reveal artwork at runtime.

## Contents

- [Overview](#overview)
- [Installation](#installation)
- [Components](#components)
- [Quick start](#quick-start)
  - [Progress and recovery](#progress-and-recovery)
  - [Using the Wipe preset from Wipe2D](#using-the-wipe-preset-from-wipe2d)
- [Requirements](#requirements)
- [Change log](#change-log)
- [License](#license)

## Overview

Each surface owns a GPU texture and a target binding. Paint processes strokes independently of the camera, so SpriteRenderer, uGUI and mesh atlases share one API. The Wipe preset preserves Wipe2D capsule semantics. Generic color uses linear premultiplied RGBA.

## Installation

Install Odin Inspector and add the RiseOn scoped registry with scope `com.riseon`.

```json
{
  "scopedRegistries": [{"name": "RiseOn", "url": "https://upm.riseongamestudio.com", "scopes": ["com.riseon"]}],
  "dependencies": {"com.riseon.paint": "file:../LocalPackages/Paint"}
}
```

Registry dependency:

<!-- riseon:self-install -->
```json
{"com.riseon.paint": "2.0.3"}
```
<!-- /riseon:self-install -->

For direct Git installation, use `https://github.com/riseongamestudio/Paint.git`. For local source installation, place the checkout in `LocalPackages/Paint` at the project root and use the `file:` path above.

For existing projects, see [Upgrading from Paint 1 or Wipe2D](MIGRATION.md).

## Components

| Component | Target |
| --- | --- |
| `PaintSurfaceSprite` | Simple SpriteRenderer, Mask, RGBA or Wipe |
| `PaintSurfaceImage` | Simple uGUI Image, Mask, RGBA or Wipe |
| `PaintSurfaceMesh` | Static mesh, one material slot, UV0 or UV1, Mask or RGBA |
| `PaintDrag` | EventSystem pointer strokes |
| `Wiper`, `WiperDrag` | Wipe brush and 2D brush dragging |

## Quick start

Attach a surface, click **Setup Editor** and assign its target. Attach `PaintDrag` for EventSystem input. A sprite pointer source needs a Graphic or Collider2D; a mesh needs a PhysicsRaycaster and a non-convex MeshCollider matching its mesh and transform. Include occluders in the raycast layer mask. Mesh UVs must not overlap; leave at least two texels around atlas edges and five texels between charts at the selected resolution.

For custom input, open a stroke with `BeginStroke`, submit points with `PaintUV`, `PaintWorld` or `PaintScreen`, then call `EndStroke`. Use one coordinate space per stroke. Radius is measured in texels, Unity units or pixels respectively. Brush colors are straight linear colors. Read `Texture` and rebind through `OnTextureChanged`. `ResetPaint` reapplies the seed and clears stroke continuity.

### Progress and recovery

`BeginStroke` and point submissions accept data when they return `Ready` or `ProgressUnavailable`. Retry the same point after `BudgetExceeded`. The surface Inspector shows the actual texture size and status.

Generic masks measure coverage or erasure through `MaskCoverage`. RGBA uses `ColorMatch` with a goal color or texture. An optional region controls weights and auto-completion. After GPU texture loss, the pack recovers from a RAM checkpoint and session commands when enough history remains. If GPU capabilities or the memory budget disable checkpoints, RT loss restores the seed.

Reset starts a separate recovery session without waiting for GPU readback. Pending requests from the previous session keep their buffers and memory reservation until they finish. If those resources temporarily fill the checkpoint budget, the new session returns `Pending` and accepts input after `OnStatusChanged` reports `Ready` (or `ProgressUnavailable` for an actual capability or budget failure).

The Core AI CLI action `paint.limits.apply` accepts `{"textureMiB":48,"checkpointMiB":24}`. Supply both budgets as positive whole numbers. Preview lists the project asset and any new metadata. Apply refuses occupied destinations, unsaved edits and stale plans. Repeating the same values leaves the asset unchanged.

In **Project Settings > RiseOn > Paint > Advanced**, create and save project-wide limits. Defaults are 48 MiB for textures and 24 MiB for checkpoints, journals and readback data. The page also reports R8 and RGBA8 capabilities, including `ReadPixels`.

### Using the Wipe preset from Wipe2D

Attach `PaintSurfaceSprite` or `PaintSurfaceImage` from `RiseOn.Paint`, enable **Wipe Preset** and select **Visible** or **Hidden**. Assign SpriteMask or uGUI Mask when clipping contributes to progress. Attach `Wiper`, choose **Erase** or **Reveal**, then assign a provider or target list. Call `IWiper.Move(world)` on press/move and `EndMove()` on release, or use `WiperDrag` on the pointer receiver.

`ConfigureWipe(WipeSetup.Default, mask)` configures Wipe at runtime. Editor tools use `PaintAuthoring.ConfigureWipe(surface, renderer, mask, setup)` to assign the target, clip and preset in scenes or prefabs. `PaintAuthoring.SetProvider`, `SetTargets` and `SetWiper` record references with Undo. Defaults are threshold .85, fade .25 scaled seconds, native resolution, readback interval .1 scaled seconds and mip offset 3.

Through `IWipeTarget`, wait for `Status is PaintStatus.Ready` and `HasProgress` before opening a minigame that requires progress. `Pending` means baseline measurement is in progress. `ProgressUnavailable` allows painting while the RT is valid, but the game must handle its exit condition. Subscribe to `OnStatusChanged`, `OnProgressChanged` and `OnProgressThresholdReached`. The threshold callback runs before fade; `Completed` appears after the final fade step is submitted. `ResetPaint` restarts a surface automatically disabled after fade. Recreate Wipe2D prefabs with Paint components and references.

`Wiper.InputStatus` reports congestion or invalid configuration. Wiper preserves mapped points while waiting for the queue, retries refused points as independent dabs and retains the tail after `EndMove()`. Its adapter buffer is bounded; overflow coalesces the tail and breaks continuity. Custom input must retain and retry points refused with `BudgetExceeded`.

Strokes faster than the per-frame budget queue up and finish late, in order.

## Requirements

- Unity 6000.7 or newer.
- On Unity 6000.7 or newer, install the built-in `com.unity.modules.spritemask` 1.0.0 to use SpriteMask clipping. The Core package installer adds this requirement for Paint, including transitive installs. Direct UPM/Git installs must add it to their project manifest when they need SpriteMask.
- Without that module on Unity 6000.7, sprite painting and unclipped Wipe, uGUI Mask and mesh painting remain available. The typed SpriteMask overloads are available when the module is installed. The serialized `clip` reference is retained while it is absent; an authored clip or non-None SpriteRenderer mask interaction returns `Unsupported` with an install diagnostic instead of painting without its mask.
- The declared Tilemap module preserves native SpriteMask in Unity 6000.7 IL2CPP players with Strip Engine Code enabled ([UUM-138419](https://issuetracker.unity3d.com/issues/19213)). No Tilemap scene object or stripping change is required.
- Use Universal Renderer to display meshes. Canvas and SpriteRenderer also work on Renderer2D. The GPU needs renderable, sampleable, filterable UNorm formats; progress and checkpoints use Async GPU Readback.
- Meshes need Read/Write. Source sprites use normal texture imports. uGUI atlas sprites must not be rotated.

| System | Version | Installation | Purpose |
| --- | --- | --- | --- |
| `com.riseon.core` | 8.0.13 | RiseOn scoped registry | Setup Editor and Project Settings UI |
| `com.riseon.serialization` | 5.0.0 | RiseOn scoped registry | Scene/prefab provider, wiper and target references |
| `com.unity.render-pipelines.universal` | 17.7.0 | Unity Registry | URP sprite, UI and mesh rendering |
| `com.unity.ugui` | 2.7.0 | Unity Package Manager | Image, Mask and EventSystem |
| `com.unity.modules.ui` | 1.0.0 | Unity built-in | Canvas display API |
| `com.unity.modules.physics` | 1.0.0 | Unity built-in | Mesh raycasts, colliders and occluders |
| `com.unity.modules.physics2d` | 1.0.0 | Unity built-in | Sprite pointer raycasts through Collider2D |
| `com.unity.modules.tilemap` | 1.0.0 | Unity built-in | Native SpriteMask retention with Unity 6000.7 IL2CPP stripping |
| Odin Inspector | 4.1, define `ODIN_INSPECTOR_4_1` | Sirenix or Unity Asset Store import | Pack inspectors and assemblies |

## Change log

See [CHANGELOG](CHANGELOG.md). Reviewers should read [Tests](Tests/README.md) and [CONTRIBUTING](https://github.com/riseongamestudio/Paint/blob/main/CONTRIBUTING.md).

## License

[MIT](LICENSE.md).
