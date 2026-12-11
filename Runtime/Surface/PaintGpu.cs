using System;
using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;
using Unity.Collections;
using Object = UnityEngine.Object;

namespace RiseOn.Paint {
    internal readonly struct PaintDab {
        internal readonly Brush brush;
        internal readonly float opacity, radius;
        internal readonly Vector2 uv;
        internal readonly Vector2 x, y;
        internal readonly Vector3 center, normal;
        internal readonly Matrix4x4 matrix;
        internal readonly bool project;

        internal PaintDab(in Brush brush, float opacity, Vector2 uv, Vector2 x, Vector2 y) {
            this.brush = brush;
            this.opacity = opacity;
            this.uv = uv;
            this.x = x;
            this.y = y;
            radius = 0;
            center = normal = default;
            matrix = default;
            project = false;
        }

        internal PaintDab(in Brush brush, float opacity, Vector3 center, Vector3 normal, float radius, Matrix4x4 matrix) {
            this.brush = brush;
            this.opacity = opacity;
            this.center = center;
            this.normal = normal;
            this.radius = radius;
            this.matrix = matrix;
            uv = x = y = default;
            project = true;
        }
    }

    internal readonly struct WipeClip {
        internal readonly Sprite sprite;
        internal readonly Matrix4x4 matrix;
        internal readonly float cutoff;
        internal readonly bool inside;

        internal WipeClip(Sprite sprite, Matrix4x4 matrix, float cutoff, bool inside) {
            this.sprite = sprite;
            this.matrix = matrix;
            this.cutoff = cutoff;
            this.inside = inside;
        }

        internal static WipeClip None => new(null, Matrix4x4.identity, 0, true);
    }

    internal sealed partial class PaintGpu : IDisposable {
        internal static readonly Matrix4x4 projection = Matrix4x4.Ortho(0, 1, 0, 1, -1, 1);
        private static readonly Matrix4x4 centerQuad = Matrix4x4.Translate(new Vector3(-.5f, -.5f, 0));
        private static Mesh quad;
        private static long allocated;
        internal static long AllocatedTextureBytes => allocated;
        private static long TextureBudget => PaintLimits.TextureBytes;
        internal long SurfaceArea => (long)Texture.width * Texture.height;
        private long DilationCost => mesh == null ? 0 : SurfaceArea * 2;
        internal long FadeCost => Wipe ? SurfaceArea : SurfaceArea * 2 + DilationCost;
        internal long RestoreCost => SurfaceArea * 2 + DilationCost;
        internal long MipCost { get; }
        internal long RecreateCost { get; }

        internal long DabCost(RectInt bounds) {
            var area = (long)bounds.width * bounds.height;
            return area > 0 ? area * 2 + (meshDirty ? 0 : DilationCost) : 0;
        }

        internal long CapsuleCost(Vector2 from, Vector2 to, float radius) =>
            (long)Mathf.Ceil(Mathf.Min((Vector2.Distance(from, to) + 2 * radius) * 2 * radius, SurfaceArea));

        internal static void ReserveStaging(long bytes) {
            if (allocated + bytes > TextureBudget) throw new PaintBudgetException();
            allocated += bytes;
        }

        internal static void ReleaseStaging(long bytes) {
            allocated -= bytes;
        }

        private static readonly CommandBuffer frameCommands = new() { name = "RiseOn Paint Frame" };
        private static bool recordingFrame;
        private readonly CommandBuffer localCommands = new() { name = "RiseOn Paint" };
        private CommandBuffer cmd => recordingFrame ? frameCommands : localCommands;

        internal static void BeginFrame() => recordingFrame = true;

        internal static void EndFrame() {
            try { SubmitFrame(); }
            finally { recordingFrame = false; }
        }

        private static void SubmitFrame() {
            if (frameCommands.sizeInBytes == 0) return;
            try { Graphics.ExecuteCommandBuffer(frameCommands); }
            finally { frameCommands.Clear(); }
        }

        internal void GenerateMips(RenderTexture texture) {
            if (recordingFrame) frameCommands.GenerateMips(texture);
            else texture.GenerateMips();
        }

        internal void Readback(RenderTexture texture, int mip, Action<AsyncGPUReadbackRequest> callback) {
            if (recordingFrame) frameCommands.RequestAsyncReadback(texture, mip, callback);
            else AsyncGPUReadback.Request(texture, mip, callback);
        }

        // The destination is owned by the surface for the complete lifetime of the
        // request.  Keeping the request in the frame command buffer preserves the
        // ordering with the writes recorded earlier in this frame.
        internal void ReadbackInto(NativeArray<byte> destination, RenderTexture texture, int mip,
            Action<AsyncGPUReadbackRequest> callback) {
            if (recordingFrame)
                frameCommands.RequestAsyncReadbackIntoNativeArray(ref destination, texture, mip, callback);
            else
                AsyncGPUReadback.RequestIntoNativeArray(ref destination, texture, mip, callback);
        }
        private const int BatchLimit = 32;
        private readonly MaterialPropertyBlock props = new();
        private readonly Vector4[] batchQx = new Vector4[BatchLimit];
        private readonly Vector4[] batchQy = new Vector4[BatchLimit];
        private readonly Vector4[] batchParams = new Vector4[BatchLimit];
        private readonly Vector4[] batchColor = new Vector4[BatchLimit];
        private readonly Vector4[] batchBounds = new Vector4[BatchLimit];
        private readonly Vector4[] batchTip = new Vector4[BatchLimit];
        private readonly Vector4[] capsuleSegments = new Vector4[BatchLimit];
        private readonly Vector4[] capsuleParams = new Vector4[BatchLimit];
        private int batchCount, capsuleCount;
        private int capsuleMode = -1;
        private readonly Material stamp, writer;
        private readonly bool color;
        private readonly PaintSpriteGeometry spriteData, clipData;
        private readonly RenderTexture shape, scratch, donor;
        private readonly Scratch scratchLease;
        private readonly Mesh mesh;
        private readonly int slot, channel;
        private readonly long bytesReserved;
        private int leases;
        private bool disposing;
        private bool meshDirty;
        private readonly Vector4 sizeVector;
        private readonly Matrix4x4 texelToUV;
        private readonly Texture2D initial;
        internal RenderTexture Texture { get; private set; }
        internal RenderTexture Shape => shape;
        internal int Mip { get; }
        internal bool Wipe { get; }
        internal int Stride => Texture.graphicsFormat is GraphicsFormat.R8_UNorm ? 1 : 4;
        internal bool CanRead => SystemInfo.supportsAsyncGPUReadback &&
            SystemInfo.IsFormatSupported(Texture.graphicsFormat, GraphicsFormatUsage.ReadPixels);
        internal Matrix4x4 UVMap => spriteData == null ? Matrix4x4.identity : spriteData.Map;
        internal bool IsValid => Texture != null && Texture.IsCreated() && shape != null && shape.IsCreated() &&
            (scratch == null || scratch.IsCreated()) && (donor == null || donor.IsCreated()) &&
            (spriteData == null || spriteData.Alpha.IsCreated()) && (clipData == null || clipData.Alpha.IsCreated()) && ReductionValid();

        internal PaintGpu(PaintResources resources, PaintFormat format, Vector2Int size, Sprite sprite,
            bool wipe, in WipeSetup setup, in WipeClip clip, Texture2D initial, Mesh mesh, int slot, int channel) {
            Wipe = wipe;
            this.initial = initial;
            this.mesh = mesh;
            this.slot = slot;
            this.channel = channel;
            color = format is PaintFormat.Color && !wipe;
            sizeVector = new Vector4(size.x, size.y, 1f / size.x, 1f / size.y);
            texelToUV = Matrix4x4.Scale(new Vector3(sizeVector.z, sizeVector.w, 1));
            try {
                CheckShader(resources.wipe);
                if (!wipe || mesh != null) CheckShader(resources.writer);
                var physical = PickFormat(color, wipe);
                var bpp = physical is GraphicsFormat.R8_UNorm ? 1 : 4;
                var shapeBytes = (long)size.x * size.y * bpp;
                var clipSize = clip.sprite == null ? Vector2Int.zero : Fit(clip.sprite.rect.size, setup.MaxMaskSize);
                var bytes = shapeBytes * (wipe ? 3 : 2) + (long)clipSize.x * clipSize.y * bpp;
                long mipCost = 0;
                if (wipe) {
                    var mip = size;
                    while (mip.x > 1 || mip.y > 1) {
                        mip.x = Mathf.Max(1, mip.x / 2);
                        mip.y = Mathf.Max(1, mip.y / 2);
                        mipCost += (long)mip.x * mip.y;
                        bytes += (long)mip.x * mip.y * bpp * 2;
                    }
                }
                MipCost = mipCost;
                RecreateCost = (long)size.x * size.y * (mesh != null ? 5 : wipe || sprite != null ? 3 : 1) +
                    (long)clipSize.x * clipSize.y + mipCost;
                if (mesh != null) bytes += (long)size.x * size.y * 4;
                if (bytes + allocated > TextureBudget || clipSize.x > SystemInfo.maxTextureSize || clipSize.y > SystemInfo.maxTextureSize)
                    throw new PaintBudgetException();
                allocated += bytes;
                bytesReserved = bytes;

                stamp = Material(resources.wipe);
                if (!wipe || mesh != null) writer = Material(resources.writer);
                Texture = Make(size, physical, wipe, "Paint Texture");
                Mip = wipe ? Mathf.Max(0, Texture.mipmapCount - 1 - setup.ReadbackMipOffset) : 0;
                spriteData = sprite != null ? new PaintSpriteGeometry(sprite, stamp, physical, size) : null;
                if (clip.sprite != null) clipData = new PaintSpriteGeometry(clip.sprite, stamp, physical, clipSize);
                shape = wipe || spriteData == null ? Make(size, physical, wipe, "Paint Shape") : spriteData.Alpha;
                if (!wipe) {
                    scratchLease = Scratch.Acquire(size, physical, shapeBytes);
                    scratch = scratchLease.texture;
                }
                stamp.SetVector(texSizeId, sizeVector);
                stamp.SetTexture(spriteTexId, spriteData?.Alpha ?? Texture2D.whiteTexture as Texture);
                stamp.SetTexture(clipTexId, clipData?.Alpha ?? Texture2D.whiteTexture as Texture);
                stamp.SetVector(clipParamsId, new Vector4(clip.cutoff, clip.inside ? 1 : 0));
                stamp.SetMatrix(clipMatrixId, clip.matrix);
                if (wipe) {
                    Target(shape, false);
                    Draw(stamp, 2, Matrix4x4.identity);
                }
                if (mesh != null) {
                    donor = Make(size, GraphicsFormat.R8G8B8A8_UNorm, false, "Paint Donor", FilterMode.Point);
                    Target(shape, false);
                    cmd.ClearRenderTarget(false, true, Color.clear);
                    props.Clear();
                    props.SetFloat(uvChannelId, channel);
                    cmd.DrawMesh(mesh, Matrix4x4.identity, writer, slot, 4, props);
                    Target(donor, false);
                    props.Clear();
                    props.SetTexture(shapeId, shape);
                    props.SetVector(paintSizeId, sizeVector);
                    Draw(writer, 5, Matrix4x4.identity);
                }
                Seed(setup.InitState);
                Execute();
                if (wipe) GenerateMips(shape);
            } catch {
                Dispose();
                throw;
            }
        }

        internal static Vector2Int Fit(Vector2 size, int cap, bool resize = false) {
            var scale = cap > 0 ? cap / Mathf.Max(size.x, size.y) : 1;
            if (!resize) scale = Mathf.Min(1, scale);
            return new Vector2Int(Mathf.Max(1, Mathf.RoundToInt(size.x * scale)), Mathf.Max(1, Mathf.RoundToInt(size.y * scale)));
        }

        internal static GraphicsFormat PickFormat(bool color, bool wipe) {
            const GraphicsFormat R8 = GraphicsFormat.R8_UNorm;
            const GraphicsFormat Rgba8 = GraphicsFormat.R8G8B8A8_UNorm;
            var mask = !color && Supports(R8, wipe);
            var colorTarget = Supports(Rgba8, wipe);
            if (mask && (!SystemInfo.supportsAsyncGPUReadback ||
                SystemInfo.IsFormatSupported(R8, GraphicsFormatUsage.ReadPixels))) return R8;
            if (colorTarget && (!mask || SystemInfo.IsFormatSupported(Rgba8, GraphicsFormatUsage.ReadPixels))) return Rgba8;
            if (mask) return R8;
            throw new NotSupportedException("No renderable linear Paint format.");
        }

        private static bool Supports(GraphicsFormat format, bool blend) =>
            SystemInfo.IsFormatSupported(format, GraphicsFormatUsage.Render) &&
            SystemInfo.IsFormatSupported(format, GraphicsFormatUsage.Sample) &&
            SystemInfo.IsFormatSupported(format, GraphicsFormatUsage.Linear) &&
            (!blend || SystemInfo.IsFormatSupported(format, GraphicsFormatUsage.Blend));

        internal static void CheckShader(Shader shader) {
            if (shader == null) throw new InvalidOperationException("A Paint shader is missing.");
            if (!shader.isSupported) throw new NotSupportedException(shader.name + " is unsupported.");
        }

        internal static RenderTexture Make(Vector2Int size, GraphicsFormat format, bool mips, string name, FilterMode filter = FilterMode.Bilinear) {
            var rt = new RenderTexture(size.x, size.y, 0, format) {
                name = name, useMipMap = mips, autoGenerateMips = false, filterMode = filter,
                wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.HideAndDontSave
            };
            if (rt.Create()) return rt;
            Destroy(rt);
            throw new InvalidOperationException("Could not create " + name + ".");
        }

        internal static Material Material(Shader shader) => new(shader) { hideFlags = HideFlags.HideAndDontSave };

        internal void Seed(WipeInitState init) {
            Target(Texture, false);
            props.Clear();
            if (Wipe) {
                if (init is WipeInitState.Visible) Draw(stamp, 2, Matrix4x4.identity);
                else cmd.ClearRenderTarget(false, true, Color.clear);
            } else {
                props.SetTexture(initialId, initial != null ? initial : Texture2D.blackTexture);
                props.SetTexture(shapeId, shape != null ? shape : Texture2D.whiteTexture as Texture);
                props.SetFloat(modeId, color ? 1 : 0);
                if (initial == null) cmd.ClearRenderTarget(false, true, Color.clear);
                else Draw(writer, 0, Matrix4x4.identity);
                meshDirty = mesh != null;
            }
        }

        internal void Capsule(Vector2 a, Vector2 b, float r, float hardness, WipeMode mode) {
            if (Wipe && SystemInfo.graphicsDeviceType != GraphicsDeviceType.OpenGLES3 &&
                (capsuleCount == 0 || capsuleMode == (int)mode)) {
                if (batchCount > 0) FlushDabs();
                if (capsuleCount >= BatchLimit) FlushCapsules();
                if (capsuleCount == 0) capsuleMode = (int)mode;
                capsuleSegments[capsuleCount] = new Vector4(a.x, a.y, b.x, b.y);
                capsuleParams[capsuleCount++] = new Vector4(r, hardness, 0, 0);
                return;
            }
            FlushCapsules();
            var delta = b - a;
            var length = delta.magnitude;
            var angle = length > 1e-4f ? Mathf.Atan2(delta.y, delta.x) * Mathf.Rad2Deg : 0f;
            var matrix = texelToUV * Matrix4x4.TRS((a + b) * .5f, Quaternion.Euler(0, 0, angle),
                new Vector3(length + 2 * r, 2 * r, 1)) * centerQuad;
            props.Clear();
            props.SetVector(segmentId, new Vector4(a.x, a.y, b.x, b.y));
            props.SetFloat(radiusId, r);
            props.SetFloat(hardnessId, hardness);
            Target(Texture);
            Draw(stamp, mode is WipeMode.Erase ? 0 : 1, matrix);
        }

        private void FlushCapsules() {
            if (capsuleCount == 0) return;
            props.Clear();
            props.SetVector(texSizeId, sizeVector);
            props.SetInt(capsuleCountId, capsuleCount);
            props.SetInt(capsuleModeId, capsuleMode);
            props.SetVectorArray(capsuleSegmentsId, capsuleSegments);
            props.SetVectorArray(capsuleParamsId, capsuleParams);
            Target(Texture, false);
            Draw(stamp, capsuleMode == 0 ? 6 : 7, Matrix4x4.identity);
            capsuleCount = 0;
            capsuleMode = -1;
        }

        internal void FadeWipe(bool visible, float fraction) {
            props.Clear();
            props.SetVector(fadeId, new Vector4(visible ? 1 : 0, fraction, 0, 0));
            Target(Texture);
            Draw(stamp, 3, Matrix4x4.identity);
        }

        internal RectInt Bounds(in PaintDab dab) {
            if (dab.project) return new RectInt(0, 0, Texture.width, Texture.height);
            var x = new Vector2(dab.x.x, dab.y.x);
            var y = new Vector2(dab.x.y, dab.y.y);
            var determinant = x.x * y.y - x.y * y.x;
            if (Mathf.Abs(determinant) < 1e-18f) return default;
            var xInv = new Vector2(y.y, -y.x) / determinant;
            var yInv = new Vector2(-x.y, x.x) / determinant;
            var square = dab.brush.Stamp != null;
            var extent = new Vector2(square ? Mathf.Abs(xInv.x) + Mathf.Abs(xInv.y) : xInv.magnitude,
                square ? Mathf.Abs(yInv.x) + Mathf.Abs(yInv.y) : yInv.magnitude);
            var min = Vector2.Scale(dab.uv - extent, new Vector2(sizeVector.x, sizeVector.y));
            var max = Vector2.Scale(dab.uv + extent, new Vector2(sizeVector.x, sizeVector.y));
            return new RectInt {
                xMin = Mathf.FloorToInt(Mathf.Clamp(min.x, 0, Texture.width)),
                yMin = Mathf.FloorToInt(Mathf.Clamp(min.y, 0, Texture.height)),
                xMax = Mathf.CeilToInt(Mathf.Clamp(max.x, 0, Texture.width)),
                yMax = Mathf.CeilToInt(Mathf.Clamp(max.y, 0, Texture.height))
            };
        }

        internal void Dab(in PaintDab dab, RectInt bounds) {
            if (!dab.project && CanBatch(dab)) {
                if (capsuleCount > 0) FlushCapsules();
                QueueDab(dab, bounds);
                return;
            }
            FlushDabs();
            FlushCapsules();
            DrawDab(dab, bounds);
        }

        private bool CanBatch(in PaintDab dab) => SystemInfo.graphicsDeviceType != GraphicsDeviceType.OpenGLES3 && !dab.project &&
            (batchCount == 0 || ReferenceEquals(dab.brush.Stamp, batchStamp));

        private Texture2D batchStamp;

        private void QueueDab(in PaintDab dab, RectInt bounds) {
            if (batchCount >= BatchLimit) FlushDabs();
            if (batchCount == 0) batchStamp = dab.brush.Stamp;
            var i = batchCount++;
            batchQx[i] = new Vector4(dab.x.x, dab.x.y, -Vector2.Dot(dab.x, dab.uv), 0);
            batchQy[i] = new Vector4(dab.y.x, dab.y.y, -Vector2.Dot(dab.y, dab.uv), 0);
            batchParams[i] = new Vector4(dab.brush.Hardness, dab.opacity, (int)dab.brush.Blend, .25f * dab.radius);
            batchColor[i] = dab.brush.Color;
            batchBounds[i] = new Vector4(bounds.xMin, bounds.yMin, bounds.xMax, bounds.yMax);
            batchTip[i] = new Vector4(dab.brush.Stamp != null ? 1 : 0, 0, 0, 0);
        }

        private void DrawDab(in PaintDab dab, RectInt bounds) {
            var roi = Matrix4x4.TRS(new Vector3(bounds.x * sizeVector.z, bounds.y * sizeVector.w, 0),
                Quaternion.identity, new Vector3(bounds.width * sizeVector.z, bounds.height * sizeVector.w, 1));
            CopyToScratch(roi);
            props.Clear();
            props.SetTexture(previousId, scratch);
            props.SetTexture(shapeId, shape);
            props.SetFloat(modeId, color ? 1 : 0);
            props.SetVector(brushColorId, dab.brush.Color);
            props.SetVector(brushParamsId, new Vector4(dab.brush.Hardness, dab.opacity, (int)dab.brush.Blend, .25f * dab.radius));
            props.SetFloat(useTipId, dab.brush.Stamp != null ? 1 : 0);
            props.SetTexture(tipId, dab.brush.Stamp != null ? dab.brush.Stamp : Texture2D.whiteTexture);
            Target(Texture);
            if (dab.project) {
                var n = dab.normal;
                var axis = Mathf.Abs(n.x) < .99f ? Vector3.right : Vector3.up;
                var x = Vector3.ProjectOnPlane(axis, n).normalized / dab.radius;
                var y = Vector3.Cross(n, x);
                Rotate(dab.brush.AngleDegrees, ref x, ref y);
                props.SetVector(worldCenterId, dab.center);
                props.SetVector(worldNormalId, n);
                props.SetVector(worldXId, x);
                props.SetVector(worldYId, y);
                props.SetMatrix(paintObjectId, dab.matrix);
                props.SetMatrix(paintNormalId, dab.matrix.inverse.transpose);
                props.SetFloat(uvChannelId, channel);
                cmd.DrawMesh(mesh, Matrix4x4.identity, writer, slot, 3, props);
            } else {
                props.SetVector(qxId, new Vector4(dab.x.x, dab.x.y, -Vector2.Dot(dab.x, dab.uv), 0));
                props.SetVector(qyId, new Vector4(dab.y.x, dab.y.y, -Vector2.Dot(dab.y, dab.uv), 0));
                Draw(writer, 2, roi);
            }
            meshDirty |= mesh != null;
        }

        private void FlushDabs() {
            if (batchCount == 0) return;
            CopyToScratch(Matrix4x4.identity);
            props.Clear();
            props.SetTexture(previousId, scratch);
            props.SetTexture(shapeId, shape);
            props.SetFloat(modeId, color ? 1 : 0);
            props.SetVector(paintSizeId, sizeVector);
            props.SetTexture(tipId, batchStamp != null ? batchStamp : Texture2D.whiteTexture);
            props.SetInt(dabCountId, batchCount);
            props.SetVectorArray(dabQxId, batchQx);
            props.SetVectorArray(dabQyId, batchQy);
            props.SetVectorArray(dabParamsId, batchParams);
            props.SetVectorArray(dabColorId, batchColor);
            props.SetVectorArray(dabBoundsId, batchBounds);
            props.SetVectorArray(dabTipId, batchTip);
            Target(Texture, false);
            Draw(writer, 10, Matrix4x4.identity);
            batchCount = 0;
            batchStamp = null;
            meshDirty |= mesh != null;
        }

        internal static void Rotate(float degrees, ref Vector3 x, ref Vector3 y) {
            var a = degrees * Mathf.Deg2Rad;
            var c = Mathf.Cos(a);
            var s = Mathf.Sin(a);
            (x, y) = (c * x + s * y, -s * x + c * y);
        }

        private void CopyToScratch(Matrix4x4 roi) {
            Target(scratch);
            props.Clear();
            props.SetTexture(previousId, Texture);
            Draw(writer, 1, roi);
        }

        internal void Execute() {
            FlushDabs();
            FlushCapsules();
            if (meshDirty) {
                CopyToScratch(Matrix4x4.identity);
                props.Clear();
                props.SetTexture(previousId, scratch);
                props.SetTexture(shapeId, donor);
                props.SetVector(paintSizeId, sizeVector);
                Target(Texture, false);
                Draw(writer, 6, Matrix4x4.identity);
                meshDirty = false;
            }
            if (!recordingFrame) {
                Graphics.ExecuteCommandBuffer(localCommands);
                localCommands.Clear();
            }
        }

        private void Target(RenderTexture rt, bool preserve = true) {
            cmd.SetRenderTarget(rt, preserve ? RenderBufferLoadAction.Load : RenderBufferLoadAction.DontCare, RenderBufferStoreAction.Store);
            cmd.SetViewport(new Rect(0, 0, rt.width, rt.height));
            cmd.SetViewProjectionMatrices(Matrix4x4.identity, projection);
        }

        private void Draw(Material material, int pass, Matrix4x4 transform) =>
            cmd.DrawMesh(Quad, transform, material, 0, pass, props);

        private static Mesh Quad {
            get {
                if (quad != null) return quad;
                quad = new Mesh { name = "Paint Quad", hideFlags = HideFlags.HideAndDontSave };
                quad.SetVertices(new[] { Vector3.zero, Vector3.right, new Vector3(1, 1), Vector3.up });
                quad.SetUVs(0, new[] { Vector2.zero, Vector2.right, Vector2.one, Vector2.up });
                quad.SetTriangles(new[] { 0, 1, 2, 0, 2, 3 }, 0);
                quad.UploadMeshData(true);
                return quad;
            }
        }

        internal void Acquire() => leases++;
        internal void Release() {
            leases--;
            if (leases == 0 && disposing) Free();
        }

        public void Dispose() {
            if (disposing) return;
            disposing = true;
            if (leases == 0) Free();
        }

        private void Free() {
            allocated -= bytesReserved;
            // Reentrant listeners may destroy a surface while a peer still records.
            if (recordingFrame) SubmitFrame();
            localCommands.Dispose();
            Destroy(Texture);
            if (shape != spriteData?.Alpha) Destroy(shape);
            scratchLease?.Dispose();
            Destroy(donor);
            Destroy(spriteData?.Alpha);
            Destroy(clipData?.Alpha);
            Destroy(stamp);
            Destroy(writer);
            FreeReduction();
        }

        internal static void Destroy(Object obj) {
            if (obj == null) return;
            if (Application.isPlaying) Object.Destroy(obj);
            else Object.DestroyImmediate(obj);
        }
    }

    internal sealed class PaintBudgetException : Exception { }
}