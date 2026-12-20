using System.Collections.Generic;
using RiseOn.Core.Editor;
using UnityEditor;
using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;

namespace RiseOn.Paint.Editor {
    internal static class PaintSettings {
        private const string PackageId = "com.riseon.paint";
        internal const string LimitsPath = "Assets/RiseOn/Paint/Resources/PaintLimits.asset";

        [SettingsProvider]
        private static SettingsProvider Create() => new("Project/RiseOn/Paint", SettingsScope.Project) {
            label = "Paint",
            keywords = new HashSet<string> { "Paint", "Wipe", "GPU", "Mask", "RGBA", "memory" },
            guiHandler = _ => Draw()
        };

        private static void Draw() {
            using var page = SettingsPage.Begin();
            DrawIssues(PaintResources.Load());
            using (new Section("Setup"))
                if (GUILayout.Button("Select Paint surfaces in open scenes")) {
                    var surfaces = Object.FindObjectsByType<PaintSurface>(FindObjectsInactive.Include, FindObjectsSortMode.None);
                    var selected = new Object[surfaces.Length];
                    for (var i = 0; i < surfaces.Length; i++) selected[i] = surfaces[i].gameObject;
                    Selection.objects = selected;
                }
            using (new Section("Editor GPU")) {
                EditorGUILayout.LabelField("Graphics API", SystemInfo.graphicsDeviceType.ToString());
                EditorGUILayout.LabelField("Async readback", SystemInfo.supportsAsyncGPUReadback ? "Available" : "Unavailable");
                DrawFormat(GraphicsFormat.R8_UNorm);
                DrawFormat(GraphicsFormat.R8G8B8A8_UNorm);
            }
            using (new Section("Memory")) {
                EditorGUILayout.LabelField("GPU textures", Meter(PaintGpu.AllocatedTextureBytes, PaintLimits.TextureBytes));
                EditorGUILayout.LabelField("CPU history", Meter(PaintSurface.ReservedCheckpointBytes, PaintLimits.CheckpointBytes));
                EditorGUILayout.LabelField("Max texture size", SystemInfo.maxTextureSize.ToString());
            }
            using (new Section("Advanced"))
                DrawLimits();
        }

        private static void DrawIssues(PaintResources resources) => SettingsIssue.Draw(Issues(resources));

        internal static IEnumerable<SettingsIssue> Issues(PaintResources resources) {
            if (resources == null) {
                yield return new SettingsIssue(BuildTarget.NoTarget, false,
                    "DefaultResources is missing. Check or reinstall Paint in Package Manager.",
                    "Open Package Manager", OpenPackage).WithIdentity("resources-missing", "resources",
                        "DefaultResources is missing. Check or reinstall Paint in Package Manager.");
                yield break;
            }
            var missing = new List<string>();
            AddIssue(resources.wipe, "Wipe stamp");
            AddIssue(resources.writer, "Paint writer");
            AddIssue(resources.sprite, "Sprite display");
            AddIssue(resources.image, "Image display");
            AddIssue(resources.mesh, "Mesh display");
            if (missing.Count == 0) yield break;
            var issue = "Missing or unsupported shaders: " + string.Join(", ", missing) + ".";
            var editable = AssetDatabase.IsOpenForEdit(resources);
            yield return new SettingsIssue(BuildTarget.NoTarget, false, issue,
                editable ? "Inspect resources" : "Open Package Manager",
                editable ? () => { Selection.activeObject = resources; EditorGUIUtility.PingObject(resources); } : OpenPackage).WithIdentity("shaders-unavailable", "resources", issue);

            void AddIssue(Shader shader, string label) {
                if (shader == null || !shader.isSupported) missing.Add(label);
            }
        }

        private static void OpenPackage() {
            UnityEditor.PackageManager.UI.Window.Open(PackageId);
        }

        private static string Meter(long current, long limit) =>
            $"{current / (float)PaintLimits.MiB:F2} / {limit / PaintLimits.MiB} MiB";

        private static void DrawFormat(GraphicsFormat format) {
            EditorGUILayout.LabelField(format.ToString(), EditorStyles.boldLabel);
            Capability("Render", GraphicsFormatUsage.Render);
            Capability("Sample", GraphicsFormatUsage.Sample);
            Capability("Linear filtering", GraphicsFormatUsage.Linear);
            Capability("Blend", GraphicsFormatUsage.Blend);
            Capability("ReadPixels", GraphicsFormatUsage.ReadPixels);

            void Capability(string label, GraphicsFormatUsage usage) {
                EditorGUILayout.LabelField(label, SystemInfo.IsFormatSupported(format, usage) ? "Yes" : "No");
            }
        }

        internal static void CheckDestination(PaintLimits asset) {
            if (asset) {
                if (EditorUtility.IsDirty(asset) || !System.IO.File.Exists(LimitsPath) || !System.IO.File.Exists(LimitsPath + ".meta"))
                    throw new System.InvalidOperationException("Save the Paint limits asset before editing it from the CLI.");
                return;
            }
            if (System.IO.File.Exists(LimitsPath) || System.IO.Directory.Exists(LimitsPath) || System.IO.File.Exists(LimitsPath + ".meta") ||
                AssetDatabase.LoadMainAssetAtPath(LimitsPath) || Resources.Load<PaintLimits>(PaintLimits.ResourcePath))
                throw new System.InvalidOperationException("Resolve the existing PaintLimits asset or metadata before creating a new one.");
            for (var path = System.IO.Path.GetDirectoryName(LimitsPath).Replace('\\', '/'); path != "Assets"; path = path.Substring(0, path.LastIndexOf('/'))) {
                if (!AssetDatabase.IsValidFolder(path) && (System.IO.Directory.Exists(path) || System.IO.File.Exists(path) || System.IO.File.Exists(path + ".meta")))
                    throw new System.InvalidOperationException("Resolve the occupied Paint folder before creating memory limits.");
            }
        }

        internal static PaintLimits LoadOrCreate() {
            var limits = AssetDatabase.LoadAssetAtPath<PaintLimits>(LimitsPath);
            CheckDestination(limits);
            if (limits) return limits;
            var folder = "Assets";
            foreach (var name in new[] { "RiseOn", "Paint", "Resources" }) {
                if (!AssetDatabase.IsValidFolder(folder + "/" + name) && string.IsNullOrEmpty(AssetDatabase.CreateFolder(folder, name)))
                    throw new System.InvalidOperationException("Could not create the Paint settings folder.");
                folder += "/" + name;
            }
            limits = ScriptableObject.CreateInstance<PaintLimits>();
            AssetDatabase.CreateAsset(limits, LimitsPath);
            AssetDatabase.SaveAssetIfDirty(limits);
            PaintLimits.Reload();
            return limits;
        }

        private static void DrawLimits() {
            using var disabled = new EditorGUI.DisabledScope(EditorApplication.isPlayingOrWillChangePlaymode);
            var limits = AssetDatabase.LoadAssetAtPath<PaintLimits>(LimitsPath);
            if (limits == null) {
                if (GUILayout.Button("Create memory limits")) {
                    try { LoadOrCreate(); }
                    catch (System.InvalidOperationException error) { Debug.LogError(error.Message); }
                }
                return;
            }
            using var data = new SerializedObject(limits);
            EditorGUILayout.PropertyField(data.FindProperty("textureMiB"), new GUIContent("GPU budget (MiB)"));
            EditorGUILayout.PropertyField(data.FindProperty("checkpointMiB"), new GUIContent("CPU budget (MiB)"));
            data.ApplyModifiedProperties();
            DeferredSave.Request(limits);
        }
    }
}