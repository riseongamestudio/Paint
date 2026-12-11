# Testing Paint

Reviewers install Paint in a test project and add `com.riseon.paint` to the manifest's `testables`. Run EditMode for resources and Brush configuration. Run PlayMode through Unity batchmode with an active GPU. Wipe comparisons additionally require `com.riseon.wipe2d` 2.0.2; independent Paint cases use Paint's dependencies.

PNG capture tests also require test module `com.unity.modules.imageconversion` 1.0.0. Set the output directory with `RISEON_PAINT_ARTIFACTS`. The Level 2 case uses two external sprites at `Resources/PaintWashArt/plate` and `Resources/PaintWashArt/dirt`.
