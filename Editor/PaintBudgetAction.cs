using System;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using RiseOn.Core.Editor;
using UnityEditor;
using UnityEngine;

namespace RiseOn.Paint.Editor {
    [Serializable]
    internal sealed class PaintBudgetInput {
        public int textureMiB = 0;
        public int checkpointMiB = 0;
    }

    internal sealed class PaintBudgetAction : ICoreAction {
        internal const string Id = "paint.limits.apply";
        const string Path = PaintSettings.LimitsPath;
        public ActionDescriptor Descriptor { get; } = new() {
            id = Id, kind = ActionKind.Mutation, requiresRequestId = true, headless = true,
            description = "Set the GPU texture and CPU checkpoint budgets in MiB. Supply both positive integers.",
            sideEffects = "Creates or updates the project PaintLimits asset and required Unity metadata."
        };

        public ActionPlan Preview(string inputJson) {
            var input = ActionInput.Parse<PaintBudgetInput>(inputJson);
            ActionInput.Require(input.textureMiB > 0 && input.checkpointMiB > 0, "Both Paint budgets must be positive integers in MiB.");
            var plan = new ActionPlan { actionId = Id, inputJson = inputJson ?? "{}", revision = Revision.Current() };
            var asset = AssetDatabase.LoadAssetAtPath<PaintLimits>(Path);
            PaintSettings.CheckDestination(asset);
            plan.preparationJson = Digest(Encoding.UTF8.GetBytes((asset ? EditorJsonUtility.ToJson(asset) : "missing") + "\n" + FileHash(Path) + "\n" + FileHash(Path + ".meta")));
            if (asset) {
                using var data = new SerializedObject(asset);
                if (Matches(data, input)) return plan;
            }
            plan.changes.Add(new FileChange(Path, FileHash(Path), "", asset ? "update" : "create"));
            if (!asset) {
                for (var p = Path; p.StartsWith("Assets/", StringComparison.Ordinal); p = p.Substring(0, p.LastIndexOf('/')))
                    if (!File.Exists(p + ".meta")) plan.changes.Add(new FileChange(p + ".meta", "", "", "create"));
            }
            plan.warnings = new[] { "Unity writes the asset and metadata hashes during Apply." };
            return plan;
        }

        public ActionResult Apply(ActionPlan plan, string expectedRevision) {
            if (plan == null || plan.actionId != Id || string.IsNullOrEmpty(expectedRevision) || expectedRevision != plan.revision || expectedRevision != Revision.Current())
                return Error("stalePlan", "Preview Paint limits again.");
            try {
                var current = Preview(plan.inputJson);
                if (current.preparationJson != plan.preparationJson || plan.changes == null ||
                    !current.changes.Select(Describe).SequenceEqual(plan.changes.Select(Describe)))
                    return Error("stalePlan", "Paint settings or outputs changed. Preview again.");
                if (current.changes.Count == 0) return new ActionResult { status = "noOp" };
                if (EditorApplication.isPlayingOrWillChangePlaymode) return Error("unsupportedMode", "Edit Paint limits outside Play mode.");
                IssueService.RequireMutation();
                var input = ActionInput.Parse<PaintBudgetInput>(plan.inputJson);
                var asset = PaintSettings.LoadOrCreate();
                using var data = new SerializedObject(asset);
                data.FindProperty("textureMiB").intValue = input.textureMiB;
                data.FindProperty("checkpointMiB").intValue = input.checkpointMiB;
                data.ApplyModifiedPropertiesWithoutUndo();
                AssetDatabase.SaveAssetIfDirty(asset);
                PaintLimits.Reload();
                data.Update();
                if (!Matches(data, input) || current.changes.Any(c => !File.Exists(c.path))) return Error("writeFailed", "Paint limits were not saved as reviewed.");
                foreach (var change in current.changes) change.afterHash = FileHash(change.path);
                return new ActionResult { status = "applied", changed = true, changes = current.changes };
            } catch (ArgumentException) {
                return Error("invalidInput", "Check the Paint budgets and preview again.");
            } catch (InvalidOperationException) {
                return Error("needsInput", "Resolve the Paint settings conflict before continuing.");
            } catch (Exception error) when (error is IOException or UnauthorizedAccessException) {
                return Error("writeFailed", "Check write access to Paint settings.");
            }
        }

        static string Describe(FileChange c) => c == null ? "" : string.Join("\n", c.path, c.operation, c.beforeHash, c.afterHash);
        static bool Matches(SerializedObject data, PaintBudgetInput input) =>
            data.FindProperty("textureMiB").intValue == input.textureMiB && data.FindProperty("checkpointMiB").intValue == input.checkpointMiB;
        static ActionResult Error(string code, string message) => new() { status = code, errorCode = code, message = message };
        static string FileHash(string path) => File.Exists(path) ? Digest(File.ReadAllBytes(path)) : "";
        static string Digest(byte[] data) {
            using var sha = SHA256.Create();
            return BitConverter.ToString(sha.ComputeHash(data)).Replace("-", "").ToLowerInvariant();
        }
    }
}