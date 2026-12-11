using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Experimental.Rendering;

namespace RiseOn.Paint {
    internal sealed partial class PaintGpu {
        private readonly List<RenderTexture> reductions = new();
        private RenderTexture progressResult;
        private long reductionBytes;
        internal long ReductionCost => reductionBytes / 4;
        internal RenderTexture ProgressResult => progressResult;

        internal void PrepareReduction() {
            var w = Texture.width;
            var h = Texture.height;
            long bytes = 0;
            do {
                w = (w + 1) / 2;
                h = (h + 1) / 2;
                bytes += (long)w * h * 8;
            } while (w > 1 || h > 1);
            if (allocated + bytes > TextureBudget) throw new PaintBudgetException();
            allocated += bytes;
            reductionBytes = bytes;
            w = Texture.width;
            h = Texture.height;
            const GraphicsFormat ReductionFormat = GraphicsFormat.R8G8B8A8_UNorm;
            do {
                w = (w + 1) / 2;
                h = (h + 1) / 2;
                reductions.Add(Make(new Vector2Int(w * 2, h), ReductionFormat, false, "Paint Reduction", FilterMode.Point));
            } while (w > 1 || h > 1);
            progressResult = reductions[reductions.Count - 1];
        }

        internal void Reduce(in PaintProgressSettings settings) {
            props.Clear();
            ProgressProperties(settings);
            props.SetTexture(previousIntId, Texture);
            props.SetTexture(shapeIntId, shape);
            props.SetTexture(regionIntId, settings.region != null ? settings.region : Texture2D.whiteTexture);
            props.SetTexture(goalIntId, settings.goalTexture != null ? settings.goalTexture : Texture2D.blackTexture);
            props.SetFloat(useRegionId, settings.region != null ? 1 : 0);
            props.SetVector(reduceSizeId, sizeVector);
            Target(reductions[0], false);
            Draw(writer, 8, Matrix4x4.identity);
            for (var i = 1; i < reductions.Count; i++) {
                var source = reductions[i - 1];
                props.Clear();
                props.SetTexture(previousIntId, source);
                props.SetVector(reduceSizeId, new Vector4(source.width / 2, source.height, 0, 0));
                Target(reductions[i], false);
                Draw(writer, 9, Matrix4x4.identity);
            }
            Execute();
        }

        internal void FadeGeneric(in PaintProgressSettings settings, float fraction) {
            CopyToScratch(Matrix4x4.identity);
            props.Clear();
            ProgressProperties(settings);
            props.SetTexture(previousId, scratch);
            props.SetTexture(shapeId, shape);
            props.SetTexture(regionId, settings.region != null ? settings.region : Texture2D.whiteTexture);
            props.SetVector(paintSizeId, sizeVector);
            props.SetFloat(deltaId, fraction);
            Target(Texture, false);
            Draw(writer, 7, Matrix4x4.identity);
            meshDirty = mesh != null;
        }

        private void ProgressProperties(in PaintProgressSettings settings) {
            props.SetVector(progressParamsId, settings.tests);
            props.SetVector(goalColorId, settings.goal);
            props.SetFloat(modeId, color ? 1 : 0);
            props.SetFloat(useGoalId, settings.goalTexture != null ? 1 : 0);
            props.SetTexture(goalId, settings.goalTexture != null ? settings.goalTexture : Texture2D.blackTexture);
        }

        private bool ReductionValid() {
            foreach (var rt in reductions) if (!rt.IsCreated()) return false;
            return true;
        }

        private void FreeReduction() {
            allocated -= reductionBytes;
            foreach (var rt in reductions) Destroy(rt);
        }
    }
}