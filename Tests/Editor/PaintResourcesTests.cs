using NUnit.Framework;
using UnityEngine;

namespace RiseOn.Paint.Editor.Tests {
    public sealed class PaintResourcesTests {
        [Test]
        public void ResourcesResolveThePaintShaders() {
            var resources = PaintResources.Load();
            Assert.That(resources, Is.Not.Null);
            Assert.That(resources.sprite.name, Is.EqualTo("RiseOn/Paint/Sprite"));
            Assert.That(resources.image.name, Is.EqualTo("RiseOn/Paint/Image"));
            Assert.That(resources.mesh.name, Is.EqualTo("RiseOn/Paint/Mesh"));
            Assert.That(resources.wipe.name, Is.EqualTo("Hidden/RiseOn/Paint/Stamp"));
            Assert.That(resources.writer.name, Is.EqualTo("Hidden/RiseOn/Paint/Writer"));
        }

        [TestCase("Hidden/RiseOn/Paint/Tests/SpriteCompatibility")]
        [TestCase("RiseOn/Paint/Sprite")]
        public void SpritePassCompilesOnTheActiveGraphicsDevice(string shaderName) {
            if (SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null)
                Assert.Ignore("Requires a graphics device to compile the sprite pass.");
            var shader = Shader.Find(shaderName);
            Assert.That(shader, Is.Not.Null, shaderName);
            var material = new Material(shader);
            try {
                UnityEditor.ShaderUtil.CompilePass(material, 0, true);
                Assert.That(UnityEditor.ShaderUtil.ShaderHasError(shader), Is.False,
                    string.Join("\n", System.Array.ConvertAll(UnityEditor.ShaderUtil.GetShaderMessages(shader), message => message.message)));
            } finally {
                Object.DestroyImmediate(material);
            }
        }

        [Test]
        public void BrushDefaultsClampAndRejectInvalidInput() {
            var brush = new Brush();
            Assert.That(brush.IsValid, Is.True);
            Assert.That(brush.Radius, Is.EqualTo(1));
            Assert.That(brush.Spacing, Is.EqualTo(.5f));
            Assert.That(brush.Hardness, Is.EqualTo(.8f));
            Assert.That(brush.Opacity, Is.EqualTo(1));
            Assert.That(new Brush(0).IsValid, Is.False);
            Assert.That(new Brush(1, opacity: float.PositiveInfinity).IsValid, Is.False);
            Assert.That(new Brush(1, spacing: .09f).IsValid, Is.False);
            Assert.That(new Brush(1, -1, opacity: 2).Hardness, Is.Zero);
            Assert.That(new Brush(1, -1, opacity: 2).Opacity, Is.EqualTo(1));
            Assert.That(new PaintSample2D().Pressure, Is.EqualTo(1));
            Assert.That(new PaintSample3D(Vector3.zero, Vector3.up, 0).Pressure, Is.Zero);
        }
    }
}