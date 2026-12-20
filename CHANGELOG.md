# Paint changelog

## [Unreleased]

## [2.0.3] - 2026-12-20

- Set texture and checkpoint memory limits through a typed Core CLI action backed by the same asset creator as Project Settings.

## [2.0.2] - 2026-12-20

### Changed

- Remove pre-Unity 6000.7 API branches while preserving typed SpriteMask support and authored-mask diagnostics when the optional module is absent.
- Keep Editor and Play Mode mask tests conditional on the SpriteMask module.

## [2.0.1] - 2026-12-19

### Changed

- Target Unity 6000.7 built-ins and require the single ODIN_INSPECTOR_4_1 define.

## [2.0.0] - 2026-12-17

### Changed

- Replace Utils and Serializables with Core 7 and Serialization 4. The package ID and the RiseOn.Paint namespace stay the same.
- Support sprite rendering in URP 17.3 and 17.7. On Unity 6.7, projects that use SpriteMask clipping need the built-in SpriteMask module.
- Keep serialized mask references when the module is missing. A surface that needs a mask reports Unsupported until clipping is available again.

### Added

- Add an unclipped Wipe overload and setup diagnostics in the RiseOn overview.

## [1.0.0] - 2026-12-12

- Update the served RiseOn Core dependency to 6.1.2 for the first public package release.
- Own checkpoint buffers, journals, callbacks and reservations per session. Reset and destruction retire pending requests independently; temporary budget pressure defers preparation without permanently disabling recovery.
- Test pending checkpoints across repeated reset, destruction, texture loss and deferred preparation, including byte-for-byte recovered artwork and reservation cleanup. Blend tests reset without a global GPU wait.

- Preserve existing render target contents for batched Wipe capsules and generic dabs, including destination blending and unoccupied texels.
- Batch surface drawing, mip generation and readbacks into one frame submission while preserving checkpoint/progress ordering and shared scratch use.
- Batch compatible dabs and capsules; use persistent double-buffered checkpoint readbacks and cache per-frame mapping validation. Keep reduction pass indices stable and bind the surface size for batched dab bounds.
- Charge mesh dilation once per flush in the raster budget, allowing two 512 world dabs in the same frame as the Sprite/UI workload.
- Declare the Tilemap module to preserve native SpriteMask in Unity 6000.3 IL2CPP players with Strip Engine Code enabled (UUM-138419).
- Document ordered queueing above the per-frame budget and provide English developer and reviewer guides.


- Add SpriteRenderer, uGUI Image and static mesh surfaces.
- Add the Wipe preset, RGBA/mask brushes, pointer input, progress measurement and auto-completion.
- Recover session textures from checkpoints and recorded commands.
- Distinguish Wipe baseline measurement, readiness, measurement failure and completed fade. Reset restarts automatically disabled surfaces.
- Preserve input order under Wiper and PaintDrag congestion. Rejected or occluded points break stroke continuity.
- Replay checkpoints and journals within per-frame budgets. Provide Project Settings memory limits and authoring APIs with Undo.
- Persist Undo/Redo for both memory limits while Project Settings remains open, and wait for numeric input to finish before saving the asset.
