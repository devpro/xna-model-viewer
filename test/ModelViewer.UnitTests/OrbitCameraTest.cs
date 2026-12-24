using AwesomeAssertions;
using Microsoft.Xna.Framework;
using ModelViewer.Drawing;
using Xunit;

namespace ModelViewer.UnitTests;

public class OrbitCameraTest
{
    [Theory]
    [InlineData(0.001f, 1.78f)]
    [InlineData(1, 0.5f)]
    [InlineData(100000, 1.78f)]
    public void Frame_ShowsTheWholeModel_WhateverItsSize(float size, float aspectRatio)
    {
        var bounds = new BoundingBox(new Vector3(size, 0, 0), new Vector3(size * 2, size * 3, size));
        var camera = new OrbitCamera();

        camera.Frame(bounds, aspectRatio);

        var frustum = new BoundingFrustum(camera.View * camera.CreateProjection(aspectRatio));
        bounds.GetCorners().Should().OnlyContain(corner => frustum.Contains(corner) != ContainmentType.Disjoint);
    }

    [Fact]
    public void Turn_StopsBeforeThePole()
    {
        var camera = new OrbitCamera();
        camera.Frame(new BoundingBox(-Vector3.One, Vector3.One), 1);

        camera.Turn(0, -100);

        camera.Position.Y.Should().BePositive();
        Vector3.TransformNormal(Vector3.Up, camera.View).Y.Should().BePositive("the model stays upright");
    }
}
