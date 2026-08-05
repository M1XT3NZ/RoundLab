using System.Numerics;
using DomainV3 = RoundLab.Domain.Models.Vector3;

namespace RoundLab.Desktop.Controls.Pov;

/// <summary>
/// Source-engine eye camera matching the proven 2D <c>PovViewControl.TryProject</c> basis.
/// Projection is done in camera space (no System.Numerics LookAt/Perspective).
/// </summary>
public static class PovCamera
{
    public const float EyeHeight = 64f;
    public const float HorizontalFovDegrees = 90f;
    public const float NearPlane = 24f;

    public readonly record struct BasisVectors(Vector3 Forward, Vector3 Right, Vector3 Up, Vector3 Eye);

    public static Vector3 EyePosition(DomainV3 feet) =>
        new(feet.X, feet.Y, feet.Z + EyeHeight);

    public static BasisVectors CreateBasis(DomainV3 feet, float pitchDeg, float yawDeg)
    {
        var yaw = yawDeg * (MathF.PI / 180f);
        var pitch = pitchDeg * (MathF.PI / 180f);
        var cosYaw = MathF.Cos(yaw);
        var sinYaw = MathF.Sin(yaw);
        var cosPitch = MathF.Cos(pitch);
        var sinPitch = MathF.Sin(pitch);

        // Same yaw/pitch as PovViewControl, but up = forward × right so +Z is camera-up.
        // (The 2D path used right × forward; that never mattered there because stick figures
        // were drawn as fixed screen-space rectangles, not true 3D height.)
        var forward = new Vector3(cosYaw * cosPitch, sinYaw * cosPitch, -sinPitch);
        var right = new Vector3(-sinYaw, cosYaw, 0f);
        var up = Vector3.Cross(forward, right);
        var upLen = up.Length();
        if (upLen > 1e-5f)
            up /= upLen;

        return new BasisVectors(forward, right, up, EyePosition(feet));
    }

    /// <summary>World → camera space (X right, Y up, Z forward).</summary>
    public static Vector3 ToCamera(BasisVectors b, Vector3 world)
    {
        var d = world - b.Eye;
        return new Vector3(
            Vector3.Dot(d, b.Right),
            Vector3.Dot(d, b.Up),
            Vector3.Dot(d, b.Forward));
    }

    public static Vector3 ToCamera(BasisVectors b, DomainV3 world) =>
        ToCamera(b, new Vector3(world.X, world.Y, world.Z));

    /// <summary>
    /// Camera → screen pixels. Y is top-down (Avalonia). Matches TryProject:
    /// sx = cx + camX/camZ*focal, sy = cy - camY/camZ*focal.
    /// </summary>
    public static bool ToScreen(
        Vector3 cam,
        float width,
        float height,
        out Vector3 screenDepth)
    {
        screenDepth = default;
        if (cam.Z < NearPlane)
            return false;

        var focal = (width * 0.5f) / MathF.Tan(HorizontalFovDegrees * (MathF.PI / 360f));
        var sx = width * 0.5f + cam.X / cam.Z * focal;
        var sy = height * 0.5f - cam.Y / cam.Z * focal;
        screenDepth = new Vector3(sx, sy, cam.Z);
        return true;
    }

    public static Matrix4x4 CreateYawTranslation(DomainV3 feet, float yawDeg, float scaleZ = 1f)
    {
        var yaw = yawDeg * (MathF.PI / 180f);
        return Matrix4x4.CreateScale(1f, 1f, scaleZ)
             * Matrix4x4.CreateRotationZ(yaw)
             * Matrix4x4.CreateTranslation(feet.X, feet.Y, feet.Z);
    }

    // --- Legacy helpers kept for GL path / older tests ---

    public static (Vector3 Forward, Vector3 Right, Vector3 Up) Basis(float pitchDeg, float yawDeg)
    {
        var b = CreateBasis(new DomainV3(0, 0, 0), pitchDeg, yawDeg);
        return (b.Forward, b.Right, b.Up);
    }

    public static Matrix4x4 CreateView(DomainV3 feet, float pitchDeg, float yawDeg)
    {
        var b = CreateBasis(feet, pitchDeg, yawDeg);
        return Matrix4x4.CreateLookAt(b.Eye, b.Eye + b.Forward, b.Up);
    }

    public static Matrix4x4 CreateProjection(float aspect, bool flipY = false)
    {
        aspect = Math.Clamp(aspect, 0.2f, 5f);
        var halfHFov = HorizontalFovDegrees * (MathF.PI / 360f);
        var fovY = 2f * MathF.Atan(MathF.Tan(halfHFov) / aspect);
        var proj = Matrix4x4.CreatePerspectiveFieldOfView(fovY, aspect, NearPlane, 4000f);
        if (flipY)
            proj = Matrix4x4.CreateScale(1f, -1f, 1f) * proj;
        return proj;
    }

    public static Matrix4x4 ForGlUniform(Matrix4x4 m) => m;

    public static Vector3 ProjectToNdc(Vector3 world, Matrix4x4 view, Matrix4x4 proj)
    {
        var clip = Vector4.Transform(new Vector4(world, 1f), view * proj);
        if (MathF.Abs(clip.W) < 1e-6f)
            return new Vector3(float.NaN);
        return new Vector3(clip.X / clip.W, clip.Y / clip.W, clip.Z / clip.W);
    }
}
