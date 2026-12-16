using System.Collections.Generic;
using RiseOn.Serialization;
using Sirenix.OdinInspector;
using UnityEngine;

namespace RiseOn.Paint {
    /// <summary>The targets are exactly the ones referenced here.</summary>
    public class WipeTargetProviderRef : WipeTargetProvider {
        [SerializeField, Required]
        protected ListSerObject<IWipeTarget> targets = new();

        public override IReadOnlyList<IWipeTarget> WipeTargets => targets;
    }
}