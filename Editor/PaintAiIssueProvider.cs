using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using RiseOn.Core.Editor;
using UnityEditor;

[assembly: InternalsVisibleTo("RiseOn.Paint.AI.Tests")]
namespace RiseOn.Paint.Editor {
    [InitializeOnLoad]
    internal static class PaintIssueProviderRegistration {
        static PaintIssueProviderRegistration() {
            ProviderRegistry.Register(new PaintIssueProvider());
            ProviderRegistry.Register<PaintBudgetInput>(new PaintBudgetAction());
        }
    }

    /// <summary>Projects setup diagnostics without exporting UI callbacks.</summary>
    internal sealed class PaintIssueProvider : IIssueProvider {
        public string Id => "paint";
        public string DisplayName => "RiseOn Paint";
        public IEnumerable<IssueDescriptor> Collect(IssueCollectContext context) {
            try { return Project(PaintSettings.Issues(PaintResources.Load())); }
            catch (Exception) { throw new InvalidOperationException("Paint setup diagnostics could not be collected."); }
        }

        // Eager enumeration prevents deferred validator errors from escaping to Core with private text.
        internal static IssueDescriptor[] Project(IEnumerable<SettingsIssue> issues) {
            try { return SettingsIssueProjection.Merge(issues.Select(issue => SettingsIssueProjection.Describe("paint", issue))); }
            catch (Exception) { throw new InvalidOperationException("Paint setup diagnostics could not be collected."); }
        }
    }
}