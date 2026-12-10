using System.Collections.Generic;

namespace RiseOn.Paint {
    /// <summary>
    /// Decides which targets a <see cref="Wiper"/> strokes, kept apart from the wiper so a new way of choosing them does not touch the brush.
    /// </summary>
    public interface IWipeTargetProvider {
        IReadOnlyList<IWipeTarget> WipeTargets { get; }
    }
}