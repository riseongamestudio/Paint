using UnityEngine;

namespace RiseOn.Paint {
    /// <summary>
    /// The brush as its drivers see it.<br/>
    /// Whoever owns the input, a drag script, an animation, an AI, only needs to say where the brush is and when it lifts.
    /// </summary>
    public interface IWiper {
        /// <summary>Brush center moved here; call every frame while the brush is down.</summary>
        void Move(Vector2 world);

        /// <summary>Brush lifted; the next Move starts a new stroke instead of joining this one.</summary>
        void EndMove();

        /// <summary>World distance from the brush path to the outer edge of what a stroke covers.</summary>
        float Radius { get; }
    }
}