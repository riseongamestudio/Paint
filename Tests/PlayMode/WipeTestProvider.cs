using System.Collections.Generic;

namespace RiseOn.Paint.Tests {
    internal sealed class WipeTestProvider : WipeTargetProvider {
        internal PaintSurfaceSprite surface;
        private IWipeTarget[] targets;
        public override IReadOnlyList<IWipeTarget> WipeTargets => targets ??= new IWipeTarget[] { surface };
    }
}