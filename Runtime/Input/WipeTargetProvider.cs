using System.Collections.Generic;
using UnityEngine;

namespace RiseOn.Paint {
    public abstract class WipeTargetProvider : MonoBehaviour, IWipeTargetProvider {
        public abstract IReadOnlyList<IWipeTarget> WipeTargets { get; }
    }
}