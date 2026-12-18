# Testing Paint

Reviewers install Paint in a test project and add `com.riseon.paint` to the manifest's `testables`. Run EditMode for resources and Brush configuration. Run PlayMode through Unity batchmode with an active GPU. Legacy Wipe comparisons optionally use an archived Wipe2D 2.x fixture via reflection and skip when it is absent. Wipe2D is retired; do not add it to current dependencies. Independent Paint cases use Paint's dependencies.

`PaintRecoveryTests` submits real asynchronous checkpoints and tests reset, destruction, texture loss and transient budget pressure without a global GPU wait. It verifies reservations through retirement and compares every recovered texel. Run it alongside `PaintGenericTests` and the surface lifecycle tests in `PaintReviewTests`.

PNG capture tests also require test module `com.unity.modules.imageconversion` 1.0.0. Set the output directory with `RISEON_PAINT_ARTIFACTS`. The Level 2 case uses two external sprites at `Resources/PaintWashArt/plate` and `Resources/PaintWashArt/dirt`.
