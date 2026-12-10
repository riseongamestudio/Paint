using System.Collections.Generic;
using RiseOn.Utils;
using Sirenix.OdinInspector;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace RiseOn.Paint {
    [AddComponentMenu("RiseOn/Paint/Paint Surface Mesh")]
    public class PaintSurfaceMesh : PaintSurface {
        [SerializeField, Required] private MeshRenderer target;
        [SerializeField, Min(0)] private int materialSlot;
        [SerializeField, Range(0, 1)] private int uvChannel;
        [SerializeField] private MeshCollider hitCollider;
        [SerializeField] private LayerMask hitLayers = Physics.DefaultRaycastLayers;
        [SerializeField] private bool useTargetShader;

        private readonly List<Material> materials = new();
        private MeshFilter filter;
        private MeshRenderer bound;
        private Mesh mesh;
        private Material original;
        private int firstTriangle, endTriangle, boundSlot, boundUV, vertexCount, subMeshCount;
        private SubMeshDescriptor descriptor;

        protected override Object Target => target;
        protected override Transform PaintTransform => target.transform;
        internal override Mesh SourceMesh => mesh;
        internal override int MaterialSlot => materialSlot;
        internal override int UVChannel => uvChannel;

        protected override PaintStatus ValidateTarget() {
            if (target == null) target = GetComponent<MeshRenderer>();
            if (target == null) return GetComponent<SkinnedMeshRenderer>() == null ? PaintStatus.InvalidSetup : PaintStatus.Unsupported;
            filter = target.GetComponent<MeshFilter>();
            var previousMesh = mesh;
            mesh = filter != null ? filter.sharedMesh : null;
            if (mesh == null || !mesh.isReadable || materialSlot < 0 || materialSlot >= mesh.subMeshCount || uvChannel is < 0 or > 1)
                return PaintStatus.InvalidSetup;
            target.GetSharedMaterials(materials);
            if (materials.Count != mesh.subMeshCount || materials[materialSlot] == null) return PaintStatus.InvalidSetup;
            if (useTargetShader && (!materials[materialSlot].HasProperty("_PaintTex") ||
                !materials[materialSlot].HasProperty("_PaintUV") || !materials[materialSlot].HasProperty("_PaintMode")))
                return PaintStatus.InvalidSetup;
            if (hitCollider != null && !ValidCollider()) return PaintStatus.InvalidSetup;
            firstTriangle = 0;
            for (var slot = 0; slot < mesh.subMeshCount; slot++) {
                if (mesh.GetTopology(slot) != MeshTopology.Triangles) return PaintStatus.Unsupported;
                if (slot < materialSlot) firstTriangle += (int)mesh.GetIndexCount(slot) / 3;
            }
            endTriangle = firstTriangle + (int)mesh.GetIndexCount(materialSlot) / 3;
            if (!PaintMeshLayout.ValidateCached(mesh, materialSlot, uvChannel, GetSize(), previousMesh == mesh, out var error)) {
                Debug.LogWarning("Paint: " + error, this);
                return PaintStatus.InvalidSetup;
            }
            return PaintStatus.Ready;
        }

        private bool ValidCollider() => hitCollider != null && !hitCollider.convex && !hitCollider.isTrigger &&
            hitCollider.sharedMesh == mesh && hitCollider.transform == target.transform;

        internal override Shader DisplayShader(PaintResources resources) =>
            useTargetShader ? materials[materialSlot].shader : resources.mesh;

        protected override Material MakeBinding(Shader shader) {
            original = materials[materialSlot];
            var material = useTargetShader ? new Material(original) { hideFlags = HideFlags.HideAndDontSave } : PaintGpu.Material(shader);
            if (!useTargetShader) {
                var key = original.HasProperty("_BaseMap") ? "_BaseMap" : "_MainTex";
                if (original.HasProperty(key)) {
                    material.SetTexture("_BaseMap", original.GetTexture(key));
                    material.SetTextureScale("_BaseMap", original.GetTextureScale(key));
                    material.SetTextureOffset("_BaseMap", original.GetTextureOffset(key));
                }
                var colorKey = original.HasProperty("_BaseColor") ? "_BaseColor" : "_Color";
                if (original.HasProperty(colorKey)) material.SetColor("_BaseColor", original.GetColor(colorKey));
            }
            material.SetFloat("_PaintUV", uvChannel);
            return material;
        }

        protected override bool Bind(Texture texture, Material material) {
            bound = target;
            boundSlot = materialSlot;
            boundUV = uvChannel;
            vertexCount = mesh.vertexCount;
            subMeshCount = mesh.subMeshCount;
            descriptor = mesh.GetSubMesh(boundSlot);
            materials[boundSlot] = material;
            bound.SetSharedMaterials(materials);
            return true;
        }

        protected override bool OwnsBinding(Material material) {
            if (bound == null) return false;
            bound.GetSharedMaterials(materials);
            return boundSlot < materials.Count && materials[boundSlot] == material;
        }

        protected override void Unbind(Material material) {
            if (OwnsBinding(material)) {
                materials[boundSlot] = original;
                bound.SetSharedMaterials(materials);
            }
            bound = null;
        }

        protected override bool MappingValid() => base.MappingValid() && filter != null && filter.sharedMesh == mesh &&
            mesh != null && mesh.vertexCount == vertexCount && mesh.subMeshCount == subMeshCount &&
            Matches(mesh.GetSubMesh(boundSlot), descriptor) && materialSlot == boundSlot && uvChannel == boundUV &&
            Mathf.Abs(PaintTransform.localToWorldMatrix.determinant) > 1e-12f;

        private static bool Matches(in SubMeshDescriptor a, in SubMeshDescriptor b) =>
            a.indexStart == b.indexStart && a.indexCount == b.indexCount && a.baseVertex == b.baseVertex &&
            a.firstVertex == b.firstVertex && a.vertexCount == b.vertexCount && a.topology == b.topology &&
            a.bounds.center == b.bounds.center && a.bounds.extents == b.bounds.extents;

        protected override bool CanMapScreen(Camera camera) => camera != null && ValidCollider();

        protected override bool ScreenToWorld(Vector2 screen, Camera camera, float radius, out Vector3 world,
            out Vector3 normal, out float worldRadius) {
            world = normal = default;
            worldRadius = 0;
            if (!CanMapScreen(camera)) return false;
            var ray = camera.ScreenPointToRay(screen);
            if (!Physics.Raycast(ray, out var hit, camera.farClipPlane, hitLayers, QueryTriggerInteraction.Ignore) ||
                hit.collider != hitCollider || hit.triangleIndex < firstTriangle || hit.triangleIndex >= endTriangle)
                return false;
            var offsetRay = camera.ScreenPointToRay(screen + Vector2.right * radius);
            var plane = new Plane(camera.transform.forward, hit.point);
            if (!plane.Raycast(offsetRay, out var distance)) return false;
            world = hit.point;
            normal = hit.normal;
            worldRadius = Vector3.Distance(world, offsetRay.GetPoint(distance));
            return worldRadius > 0;
        }

        [Button("Validate UV Layout"), HideInPlayMode]
        private void ValidateLayout() {
            var renderer = target != null ? target : GetComponent<MeshRenderer>();
            var meshFilter = renderer != null ? renderer.GetComponent<MeshFilter>() : null;
            var source = meshFilter != null ? meshFilter.sharedMesh : null;
            if (source == null || !source.isReadable || materialSlot < 0 || materialSlot >= source.subMeshCount || uvChannel is < 0 or > 1) {
                Debug.LogWarning("Paint: select a readable mesh, a triangle submesh and UV0 or UV1.", this);
                return;
            }
            if (PaintMeshLayout.Validate(source, materialSlot, uvChannel, GetSize(), out var error))
                Debug.Log("Paint: UV layout is valid for the selected slot and resolution.", this);
            else Debug.LogWarning("Paint: " + error, this);
        }

        protected override void SetupEditor() {
            base.SetupEditor();
            this.RecordForUndo();
            if (target == null) target = GetComponent<MeshRenderer>();
            if (hitCollider == null) hitCollider = GetComponent<MeshCollider>();
            this.MarkDirty();
        }
    }
}