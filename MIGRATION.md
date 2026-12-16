# Upgrading to Paint 2

## From Paint 1

1. Update `com.riseon.paint` to `2.0.0`. Package Manager resolves `com.riseon.core` 7.0.0 and `com.riseon.serialization` 4.0.0.
2. In assemblies that used the old dependencies directly, change references and corresponding using directives from `RiseOn.Utils` to `RiseOn.Core` and from `RiseOn.Serializables` to `RiseOn.Serialization`. For editor code, use `RiseOn.Core.Editor` where applicable.
3. Keep existing Paint assets and their metadata. The package ID, `RiseOn.Paint` namespace and existing component GUIDs are unchanged. Verify target renderers, mask links and sorting on your prefabs.

## Sprite masks on Unity 6.7

For direct Package Manager or Git installations that use SpriteMask clipping, include `com.unity.modules.spritemask` 1.0.0 in the project. Unity 6.3 supplies the API directly. Keep the Tilemap dependency for native SpriteMask retention in Unity 6.3 IL2CPP players with Strip Engine Code enabled.

Use `surface.ConfigureWipe(WipeSetup.Default)` for an unclipped sprite. With SpriteMask available, pass the mask as the second argument for clipping. If the module is absent, a surface configured for clipping returns `PaintStatus.Unsupported`. Reinstall the module to use the saved reference again. Unclipped surfaces and uGUI masks remain available.

## From Wipe2D

Replace each old surface with `PaintSurfaceSprite` or `PaintSurfaceImage`, enable the Wipe preset and assign its renderer or image. Reconnect the Wiper and target provider. The old component references are not converted automatically.

Before enabling input, wait for `IWipeTarget.Status` to reach `PaintStatus.Ready` and check `HasProgress`. Check the initial state, partial stroke, completion callback and reset on a representative level. Include flipped sprites and clipped regions in this check.

See [Using the Wipe preset](README.md#using-the-wipe-preset-from-wipe2d) for the setup sequence.
