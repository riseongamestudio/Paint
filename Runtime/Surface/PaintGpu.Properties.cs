using UnityEngine;

namespace RiseOn.Paint {
    internal sealed partial class PaintGpu {
        private static readonly int brushColorId = Shader.PropertyToID("_BrushColor");
        private static readonly int brushParamsId = Shader.PropertyToID("_BrushParams");
        private static readonly int clipMatrixId = Shader.PropertyToID("_ClipMatrix");
        private static readonly int clipParamsId = Shader.PropertyToID("_ClipParams");
        private static readonly int clipTexId = Shader.PropertyToID("_ClipTex");
        private static readonly int deltaId = Shader.PropertyToID("_Delta");
        private static readonly int fadeId = Shader.PropertyToID("_Fade");
        private static readonly int goalColorId = Shader.PropertyToID("_GoalColor");
        private static readonly int goalId = Shader.PropertyToID("_Goal");
        private static readonly int goalIntId = Shader.PropertyToID("_GoalInt");
        private static readonly int hardnessId = Shader.PropertyToID("_Hardness");
        private static readonly int initialId = Shader.PropertyToID("_Initial");
        private static readonly int modeId = Shader.PropertyToID("_Mode");
        private static readonly int paintNormalId = Shader.PropertyToID("_PaintNormal");
        private static readonly int paintObjectId = Shader.PropertyToID("_PaintObject");
        private static readonly int paintSizeId = Shader.PropertyToID("_PaintSize");
        private static readonly int previousId = Shader.PropertyToID("_Previous");
        private static readonly int previousIntId = Shader.PropertyToID("_PreviousInt");
        private static readonly int progressParamsId = Shader.PropertyToID("_ProgressParams");
        private static readonly int qxId = Shader.PropertyToID("_Qx");
        private static readonly int qyId = Shader.PropertyToID("_Qy");
        private static readonly int dabCountId = Shader.PropertyToID("_DabCount");
        private static readonly int dabQxId = Shader.PropertyToID("_DabQx");
        private static readonly int dabQyId = Shader.PropertyToID("_DabQy");
        private static readonly int dabParamsId = Shader.PropertyToID("_DabParams");
        private static readonly int dabColorId = Shader.PropertyToID("_DabColor");
        private static readonly int dabBoundsId = Shader.PropertyToID("_DabBounds");
        private static readonly int dabTipId = Shader.PropertyToID("_DabTip");
        private static readonly int radiusId = Shader.PropertyToID("_Radius");
        private static readonly int reduceSizeId = Shader.PropertyToID("_ReduceSize");
        private static readonly int regionId = Shader.PropertyToID("_Region");
        private static readonly int regionIntId = Shader.PropertyToID("_RegionInt");
        private static readonly int segmentId = Shader.PropertyToID("_Segment");
        private static readonly int shapeId = Shader.PropertyToID("_Shape");
        private static readonly int shapeIntId = Shader.PropertyToID("_ShapeInt");
        private static readonly int spriteTexId = Shader.PropertyToID("_SpriteTex");
        private static readonly int texSizeId = Shader.PropertyToID("_TexSize");
        private static readonly int tipId = Shader.PropertyToID("_Tip");
        private static readonly int useGoalId = Shader.PropertyToID("_UseGoal");
        private static readonly int useRegionId = Shader.PropertyToID("_UseRegion");
        private static readonly int useTipId = Shader.PropertyToID("_UseTip");
        private static readonly int uvChannelId = Shader.PropertyToID("_UvChannel");
        private static readonly int worldCenterId = Shader.PropertyToID("_WorldCenter");
        private static readonly int worldNormalId = Shader.PropertyToID("_WorldNormal");
        private static readonly int worldXId = Shader.PropertyToID("_WorldX");
        private static readonly int worldYId = Shader.PropertyToID("_WorldY");
        private static readonly int capsuleCountId = Shader.PropertyToID("_CapsuleCount");
        private static readonly int capsuleModeId = Shader.PropertyToID("_CapsuleMode");
        private static readonly int capsuleSegmentsId = Shader.PropertyToID("_CapsuleSegments");
        private static readonly int capsuleParamsId = Shader.PropertyToID("_CapsuleParams");
    }
}