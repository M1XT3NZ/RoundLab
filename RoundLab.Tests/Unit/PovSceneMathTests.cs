using System.Numerics;
using RoundLab.Desktop.Controls.Pov;
using RoundLab.Domain.Models;
using DomainV3 = RoundLab.Domain.Models.Vector3;

namespace RoundLab.Tests.Unit;

public class PovSceneMathTests
{
    [Fact]
    public void Camera_eye_is_above_feet()
    {
        var eye = PovCamera.EyePosition(new DomainV3(10, 20, 30));
        Assert.Equal(10, eye.X);
        Assert.Equal(20, eye.Y);
        Assert.Equal(30 + PovCamera.EyeHeight, eye.Z);
    }

    [Fact]
    public void Camera_basis_yaw0_looks_plus_x()
    {
        var (forward, right, _) = PovCamera.Basis(pitchDeg: 0, yawDeg: 0);
        Assert.True(forward.X > 0.99f);
        Assert.True(MathF.Abs(forward.Y) < 0.01f);
        Assert.True(MathF.Abs(forward.Z) < 0.01f);
        Assert.True(right.Y > 0.99f);
    }

    [Fact]
    public void Camera_basis_pitch_down_has_negative_z_forward()
    {
        var (forward, _, _) = PovCamera.Basis(pitchDeg: 45, yawDeg: 0);
        Assert.True(forward.Z < -0.5f);
        Assert.True(forward.X > 0.5f);
    }

    [Fact]
    public void View_matrix_is_invertible()
    {
        var view = PovCamera.CreateView(new DomainV3(0, 0, 0), pitchDeg: 10, yawDeg: 90);
        Assert.True(Matrix4x4.Invert(view, out _));
    }

    [Fact]
    public void TryProject_style_places_ahead_point_at_screen_center()
    {
        var feet = new DomainV3(0, 0, 0);
        var basis = PovCamera.CreateBasis(feet, pitchDeg: 0, yawDeg: 0);
        var ahead = new System.Numerics.Vector3(800, 0, PovCamera.EyeHeight);
        var cam = PovCamera.ToCamera(basis, ahead);
        Assert.True(cam.Z > 100);
        Assert.InRange(cam.X, -1f, 1f);
        Assert.InRange(cam.Y, -1f, 1f);
        Assert.True(PovCamera.ToScreen(cam, 640, 360, out var screen));
        Assert.InRange(screen.X, 310, 330);
        Assert.InRange(screen.Y, 170, 190);
    }

    [Fact]
    public void Point_above_eye_projects_toward_top_of_screen()
    {
        var basis = PovCamera.CreateBasis(new DomainV3(0, 0, 0), 0, 0);
        var upPoint = new System.Numerics.Vector3(400, 0, PovCamera.EyeHeight + 100);
        var cam = PovCamera.ToCamera(basis, upPoint);
        Assert.True(cam.Y > 0);
        Assert.True(PovCamera.ToScreen(cam, 640, 360, out var screen));
        Assert.True(screen.Y < 180); // above center (top-down Y)
    }

    [Fact]
    public void Gl_camera_projects_standing_player_upright()
    {
        var view = PovCamera.CreateView(new DomainV3(0, 0, 0), 0, 0);
        var projection = PovCamera.CreateProjection(16f / 9);
        var feet = PovCamera.ProjectToNdc(new(400, 0, 0), view, projection);
        var head = PovCamera.ProjectToNdc(new(400, 0, 72), view, projection);
        Assert.True(feet.Y < 0 && head.Y > 0);
    }

    [Fact]
    public void Gl_uniform_matrix_matches_numerics_mvp()
    {
        // Sanity: helper is identity (upload path relies on memory-layout transpose).
        var m = Matrix4x4.CreateTranslation(1, 2, 3) * Matrix4x4.CreateScale(2);
        Assert.Equal(m, PovCamera.ForGlUniform(m));
    }

    [Fact]
    public void Mannequin_mesh_has_triangles_and_standing_height()
    {
        var mesh = PovMannequinMesh.CreateMannequin(terrorist: false, alive: true);
        Assert.True(mesh.VertexCount >= 24);
        Assert.True(mesh.IndexCount >= 36);
        Assert.Equal(0, mesh.IndexCount % 3);

        var (min, max) = mesh.ComputeBounds();
        Assert.True(max.Z > 60f);
        Assert.True(min.Z < 5f);
    }

    [Fact]
    public void Dead_mannequin_uses_muted_vertex_colors()
    {
        var alive = PovMannequinMesh.CreateMannequin(terrorist: true, alive: true);
        var dead = PovMannequinMesh.CreateMannequin(terrorist: true, alive: false);
        Assert.NotEqual(alive.Vertices[6], dead.Vertices[6]); // R channel of first vertex color
    }

    [Fact]
    public void Radar_classify_marks_transparent_as_void_and_borders_as_walls()
    {
        // 32x32 image with a large opaque center so interior floor cells exist.
        const int w = 32, h = 32;
        var rgba = new byte[w * h * 4];
        for (var y = 0; y < h; y++)
        for (var x = 0; x < w; x++)
        {
            var i = (y * w + x) * 4;
            var inside = x is >= 6 and < 26 && y is >= 6 and < 26;
            rgba[i] = 120;
            rgba[i + 1] = 120;
            rgba[i + 2] = 120;
            rgba[i + 3] = inside ? (byte)255 : (byte)0;
        }

        var cells = PovWorldMesh.Classify(rgba, w, h, grid: 16);
        var voids = 0;
        var walls = 0;
        var floors = 0;
        var dim = cells.GetLength(0);
        for (var y = 0; y < dim; y++)
        for (var x = 0; x < dim; x++)
        {
            switch (cells[y, x])
            {
                case PovWorldMesh.CellKind.Void: voids++; break;
                case PovWorldMesh.CellKind.Wall: walls++; break;
                case PovWorldMesh.CellKind.Floor: floors++; break;
            }
        }

        Assert.Equal(PovWorldMesh.CellKind.Void, cells[0, 0]);
        Assert.True(voids > 0);
        Assert.True(walls > 0);
        Assert.True(floors > 0);
    }

    [Fact]
    public void Raycast_builds_from_radar_pixels()
    {
        var def = new RoundLab.Domain.Maps.MapDefinition
        {
            Id = "test",
            OriginX = 0,
            OriginY = 1000,
            Scale = 10,
            ImageWidth = 64,
            ImageHeight = 64
        };
        const int w = 64, h = 64;
        var rgba = new byte[w * h * 4];
        for (var y = 0; y < h; y++)
        for (var x = 0; x < w; x++)
        {
            var i = (y * w + x) * 4;
            var inside = x is >= 8 and < 56 && y is >= 8 and < 56;
            rgba[i] = 100;
            rgba[i + 1] = 110;
            rgba[i + 2] = 120;
            rgba[i + 3] = inside ? (byte)255 : (byte)0;
        }

        var rc = PovRadarRaycast.TryCreate(def, rgba, w, h);
        Assert.NotNull(rc);
    }
}
