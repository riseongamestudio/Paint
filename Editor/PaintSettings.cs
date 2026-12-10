using System.Collections.Generic;
using RiseOn.Utils.Editor;
using UnityEditor;
using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;

namespace RiseOn.Paint.Editor {
    internal static class PaintSettings {
        [SettingsProvider]
        private static SettingsProvider Create() => new("Project/RiseOn/Paint", SettingsScope.Project) {
            label = "Paint",
            keywords = new HashSet<string> { "Paint", "Wipe", "GPU", "Mask", "RGBA" },
            guiHandler = _ => Draw()
        };

        private static void Draw() {
            using var page = SettingsPage.Begin();
            using (new Section("Setup")) {
                var resources = PaintResources.Load();
                if (resources == null || resources.wipe == null || resources.writer == null ||
                    resources.sprite == null || resources.image == null || resources.mesh == null) {
                    SettingsIssue.Draw(new[] {
                        new SettingsIssue(BuildTarget.NoTarget, false, "Missing Paint resources or shader references.",
                            "Select resources", () => Selection.activeObject = resources)
                    });
                }
                EditorGUILayout.LabelField("Paint surfaces own their target material and texture.", EditorStyles.wordWrappedLabel);
                if (GUILayout.Button("Select Paint surfaces in open scenes")) {
                    var surfaces = Object.FindObjectsByType<PaintSurface>(FindObjectsInactive.Include, FindObjectsSortMode.None);
                    var selected = new Object[surfaces.Length];
                    for (var i = 0; i < surfaces.Length; i++) selected[i] = surfaces[i].gameObject;
                    Selection.objects = selected;
                }
            }
            using (new Section("Editor GPU")) {
                EditorGUILayout.LabelField("Graphics API", SystemInfo.graphicsDeviceType.ToString());
                EditorGUILayout.LabelField("Async readback", SystemInfo.supportsAsyncGPUReadback ? "Available" : "Unavailable");
                DrawFormat(GraphicsFormat.R8_UNorm);
                DrawFormat(GraphicsFormat.R8G8B8A8_UNorm);
            }
            using (new Section("Memory")) {
                EditorGUILayout.LabelField("Owned textures", $"{PaintGpu.AllocatedTextureBytes / 1048576f:F2} / 48 MiB");
                EditorGUILayout.LabelField("CPU checkpoints and journals", $"{PaintSurface.ReservedCheckpointBytes / 1048576f:F2} / 24 MiB");
                EditorGUILayout.LabelField("Texture size", SystemInfo.maxTextureSize.ToString());
            }
        }

        private static void DrawFormat(GraphicsFormat format) {
            var render = SystemInfo.IsFormatSupported(format, GraphicsFormatUsage.Render);
            var sample = SystemInfo.IsFormatSupported(format, GraphicsFormatUsage.Sample);
            var linear = SystemInfo.IsFormatSupported(format, GraphicsFormatUsage.Linear);
            var blend = SystemInfo.IsFormatSupported(format, GraphicsFormatUsage.Blend);
            EditorGUILayout.LabelField(format.ToString(), $"Render {render} · Sample {sample} · Linear {linear} · Blend {blend}");
        }
    }
}