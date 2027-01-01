using System.Numerics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media.Imaging;
using Avalonia.OpenGL;
using Avalonia.OpenGL.Controls;
using Avalonia.Threading;
using RoundLab.Domain.Enums;
using RoundLab.Domain.Maps;
using RoundLab.Domain.Models;
using Silk.NET.OpenGL;
using DomainV3 = RoundLab.Domain.Models.Vector3;

namespace RoundLab.Desktop.Controls.Pov;

/// <summary>
/// Low-poly first-person scene via Avalonia OpenGL + Silk.NET.
/// </summary>
public sealed class PovGlControl : OpenGlControlBase
{
    public static readonly StyledProperty<InterpolatedPlayerState?> CameraPlayerProperty =
        AvaloniaProperty.Register<PovGlControl, InterpolatedPlayerState?>(nameof(CameraPlayer));

    public static readonly StyledProperty<IReadOnlyList<InterpolatedPlayerState>?> PlayersProperty =
        AvaloniaProperty.Register<PovGlControl, IReadOnlyList<InterpolatedPlayerState>?>(nameof(Players));

    public static readonly StyledProperty<DomainV3?> BombPositionProperty =
        AvaloniaProperty.Register<PovGlControl, DomainV3?>(nameof(BombPosition));

    public static readonly StyledProperty<MapDefinition?> MapDefinitionProperty =
        AvaloniaProperty.Register<PovGlControl, MapDefinition?>(nameof(MapDefinition));

    public static readonly StyledProperty<Bitmap?> MapImageProperty =
        AvaloniaProperty.Register<PovGlControl, Bitmap?>(nameof(MapImage));

    public event EventHandler? GlReady;
    internal PovMesh? Geometry { get; init; }
    public event EventHandler? GlFailed;

    private readonly object _sceneLock = new();
    private SceneSnapshot _scene = SceneSnapshot.Empty;

    private GL? _gl;
    private uint _program;
    private int _uMvp;
    private int _uModel;
    private int _uLightDir;
    private int _uUseTex;
    private int _uTex;
    private GpuMesh? _mannequinCt;
    private GpuMesh? _mannequinT;
    private GpuMesh? _mannequinDead;
    private GpuMesh? _bomb;
    private GpuMesh? _world;
    private GpuMesh? _fallbackGround;
    private uint _mapTex;
    private bool _mapTexValid;
    private string? _uploadedMapId;
    private bool _ready;
    private bool _failedRaised;
    private bool _worldDirty = true;

    static PovGlControl()
    {
        CameraPlayerProperty.Changed.AddClassHandler<PovGlControl>((c, _) => c.SyncScene());
        PlayersProperty.Changed.AddClassHandler<PovGlControl>((c, _) => c.SyncScene());
        BombPositionProperty.Changed.AddClassHandler<PovGlControl>((c, _) => c.SyncScene());
        MapDefinitionProperty.Changed.AddClassHandler<PovGlControl>((c, _) =>
        {
            c._worldDirty = true;
            c.SyncScene();
        });
        MapImageProperty.Changed.AddClassHandler<PovGlControl>((c, _) =>
        {
            c._uploadedMapId = null;
            c.SyncScene();
        });
    }

    public InterpolatedPlayerState? CameraPlayer
    {
        get => GetValue(CameraPlayerProperty);
        set => SetValue(CameraPlayerProperty, value);
    }

    public IReadOnlyList<InterpolatedPlayerState>? Players
    {
        get => GetValue(PlayersProperty);
        set => SetValue(PlayersProperty, value);
    }

    public DomainV3? BombPosition
    {
        get => GetValue(BombPositionProperty);
        set => SetValue(BombPositionProperty, value);
    }

    public MapDefinition? MapDefinition
    {
        get => GetValue(MapDefinitionProperty);
        set => SetValue(MapDefinitionProperty, value);
    }

    public Bitmap? MapImage
    {
        get => GetValue(MapImageProperty);
        set => SetValue(MapImageProperty, value);
    }

    public bool IsGlReady => _ready;

    private void SyncScene()
    {
        var players = Players;
        lock (_sceneLock)
        {
            _scene = new SceneSnapshot(
                CameraPlayer,
                players is null ? Array.Empty<InterpolatedPlayerState>() : players.ToArray(),
                BombPosition,
                MapDefinition,
                MapImage);
        }

        if (_ready)
            RequestNextFrameRendering();
    }

    protected override void OnOpenGlInit(GlInterface gl)
    {
        try
        {
            _gl = GL.GetApi(name => gl.GetProcAddress(name));
            var useEs = GlVersion.Type == GlProfileType.OpenGLES;
            try
            {
                _program = CreateProgram(
                    _gl,
                    useEs ? PovShaders.VertexEs : PovShaders.VertexGl,
                    useEs ? PovShaders.FragmentEs : PovShaders.FragmentGl);
            }
            catch
            {
                _program = CreateProgram(
                    _gl,
                    useEs ? PovShaders.VertexGl : PovShaders.VertexEs,
                    useEs ? PovShaders.FragmentGl : PovShaders.FragmentEs);
            }

            _uMvp = _gl.GetUniformLocation(_program, "uMvp");
            _uModel = _gl.GetUniformLocation(_program, "uModel");
            _uLightDir = _gl.GetUniformLocation(_program, "uLightDir");
            _uUseTex = _gl.GetUniformLocation(_program, "uUseTex");
            _uTex = _gl.GetUniformLocation(_program, "uTex");

            _mannequinCt = UploadMesh(_gl, PovMannequinMesh.CreateMannequin(false, true));
            _mannequinT = UploadMesh(_gl, PovMannequinMesh.CreateMannequin(true, true));
            _mannequinDead = UploadMesh(_gl, PovMannequinMesh.CreateMannequin(false, false));
            _bomb = UploadMesh(_gl, PovMannequinMesh.CreateBomb());
            _fallbackGround = UploadMesh(_gl, PovMannequinMesh.CreateGround(1200f, 300f));
            _mapTex = _gl.GenTexture();
            _worldDirty = true;

            _ready = true;
            Dispatcher.UIThread.Post(() => GlReady?.Invoke(this, EventArgs.Empty));
            RequestNextFrameRendering();
        }
        catch (Exception)
        {
            _ready = false;
            RaiseFailed();
        }
    }

    protected override void OnOpenGlDeinit(GlInterface gl)
    {
        if (_gl is { } g)
        {
            DeleteMesh(g, ref _mannequinCt);
            DeleteMesh(g, ref _mannequinT);
            DeleteMesh(g, ref _mannequinDead);
            DeleteMesh(g, ref _bomb);
            DeleteMesh(g, ref _world);
            DeleteMesh(g, ref _fallbackGround);
            if (_mapTex != 0)
            {
                g.DeleteTexture(_mapTex);
                _mapTex = 0;
            }
            if (_program != 0)
            {
                g.DeleteProgram(_program);
                _program = 0;
            }

            g.Dispose();
            _gl = null;
        }

        _ready = false;
        _mapTexValid = false;
    }

    protected override void OnOpenGlLost()
    {
        _ready = false;
        RaiseFailed();
        base.OnOpenGlLost();
    }

    protected override unsafe void OnOpenGlRender(GlInterface avaloniaGl, int fb)
    {
        var gl = _gl;
        if (gl is null || !_ready || _program == 0)
            return;

        SceneSnapshot scene;
        lock (_sceneLock)
            scene = _scene;

        EnsureWorld(gl, scene.Map);
        EnsureMapTexture(gl, scene.Map, scene.MapImage);

        var scaling = TopLevel.GetTopLevel(this)?.RenderScaling ?? 1.0;
        var w = Math.Max(1, (int)(Bounds.Width * scaling));
        var h = Math.Max(1, (int)(Bounds.Height * scaling));

        gl.BindFramebuffer(FramebufferTarget.Framebuffer, (uint)fb);
        gl.Viewport(0, 0, (uint)w, (uint)h);
        gl.Enable(EnableCap.DepthTest);
        gl.DepthFunc(DepthFunction.Less);
        gl.Disable(EnableCap.CullFace);
        gl.ClearColor(0.12f, 0.14f, 0.17f, 1f);
        gl.Clear(ClearBufferMask.ColorBufferBit | ClearBufferMask.DepthBufferBit);

        var cam = scene.Camera;
        if (cam is null)
            return;

        var view = PovCamera.CreateView(cam.Position, cam.View.Pitch, cam.View.Yaw);
        var proj = PovCamera.CreateProjection(
            (float)(Bounds.Width / Math.Max(Bounds.Height, 1)),
            flipY: true);
        var viewProj = view * proj;

        gl.UseProgram(_program);
        gl.Uniform3(_uLightDir, 0.35f, 0.25f, 0.9f);
        gl.Uniform1(_uTex, 0);
        gl.ActiveTexture(TextureUnit.Texture0);
        if (_mapTexValid)
            gl.BindTexture(TextureTarget.Texture2D, _mapTex);

        // World floor + walls in map XY, lifted to camera feet Z.
        if (_world is not null)
        {
            var worldModel = Geometry != null ? Matrix4x4.Identity : Matrix4x4.CreateTranslation(0, 0, cam.Position.Z);
            DrawMesh(gl, _world, worldModel, viewProj, useTex: _mapTexValid);
        }
        else if (_fallbackGround is not null)
        {
            var groundModel = Matrix4x4.CreateTranslation(cam.Position.X, cam.Position.Y, cam.Position.Z);
            DrawMesh(gl, _fallbackGround, groundModel, viewProj, useTex: false);
        }

        foreach (var p in scene.Players)
        {
            if (p.PlayerId == cam.PlayerId)
                continue;

            var scaleZ = p.IsAlive ? 1f : 0.28f;
            var model = PovCamera.CreateYawTranslation(p.Position, p.View.Yaw, scaleZ);
            var mesh = !p.IsAlive
                ? _mannequinDead
                : p.Team == TeamSide.Terrorist
                    ? _mannequinT
                    : _mannequinCt;
            DrawMesh(gl, mesh, model, viewProj, useTex: false);
        }

        if (scene.Bomb is { } bombPos)
        {
            var bombModel = Matrix4x4.CreateTranslation(bombPos.X, bombPos.Y, bombPos.Z);
            DrawMesh(gl, _bomb, bombModel, viewProj, useTex: false);
        }
    }

    private void EnsureWorld(GL gl, MapDefinition? map)
    {
        if (!_worldDirty && _world is not null)
            return;
        _worldDirty = false;
        DeleteMesh(gl, ref _world);
        if (Geometry is { } mesh)
        {
            _world = UploadMesh(gl, mesh);
            return;
        }
        if (map is null || map.ImageWidth <= 0 || map.Scale <= 0)
            return;
        _world = UploadMesh(gl, PovWorldMesh.CreateMapWorld(map));
    }

    private unsafe void EnsureMapTexture(GL gl, MapDefinition? map, Bitmap? image)
    {
        if (image is null || map is null)
        {
            _mapTexValid = false;
            return;
        }

        var id = map.Id + ":" + image.PixelSize.Width + "x" + image.PixelSize.Height;
        if (_mapTexValid && _uploadedMapId == id)
            return;

        var w = image.PixelSize.Width;
        var h = image.PixelSize.Height;
        var pixels = new byte[w * h * 4];
        using (var wb = new WriteableBitmap(
                   image.PixelSize,
                   new Avalonia.Vector(96, 96),
                   Avalonia.Platform.PixelFormat.Rgba8888,
                   Avalonia.Platform.AlphaFormat.Opaque))
        {
            using var fb = wb.Lock();
            image.CopyPixels(fb);
            var src = (byte*)fb.Address;
            var stride = fb.RowBytes;
            for (var y = 0; y < h; y++)
                System.Runtime.InteropServices.Marshal.Copy((IntPtr)(src + y * stride), pixels, y * w * 4, w * 4);
        }

        gl.BindTexture(TextureTarget.Texture2D, _mapTex);
        gl.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureMinFilter, (int)TextureMinFilter.Linear);
        gl.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureMagFilter, (int)TextureMagFilter.Linear);
        gl.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureWrapS, (int)TextureWrapMode.ClampToEdge);
        gl.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureWrapT, (int)TextureWrapMode.ClampToEdge);
        fixed (byte* p = pixels)
        {
            gl.TexImage2D(TextureTarget.Texture2D, 0, InternalFormat.Rgba, (uint)w, (uint)h, 0,
                PixelFormat.Rgba, PixelType.UnsignedByte, p);
        }
        _mapTexValid = true;
        _uploadedMapId = id;
    }

    private void DrawMesh(GL gl, GpuMesh? meshNullable, Matrix4x4 model, Matrix4x4 viewProj, bool useTex)
    {
        if (meshNullable is not { } mesh)
            return;

        var mvp = model * viewProj;
        unsafe
        {
            gl.UniformMatrix4(_uMvp, 1, false, (float*)&mvp);
            gl.UniformMatrix4(_uModel, 1, false, (float*)&model);
        }
        gl.Uniform1(_uUseTex, useTex ? 1f : 0f);
        gl.BindVertexArray(mesh.Vao);
        unsafe
        {
            gl.DrawElements(PrimitiveType.Triangles, (uint)mesh.IndexCount, DrawElementsType.UnsignedInt, null);
        }
    }

    private static unsafe GpuMesh UploadMesh(GL gl, PovMesh mesh)
    {
        var strideFloats = mesh.FloatsPerVertex;
        var vao = gl.GenVertexArray();
        gl.BindVertexArray(vao);

        var vbo = gl.GenBuffer();
        gl.BindBuffer(BufferTargetARB.ArrayBuffer, vbo);
        fixed (float* ptr = mesh.Vertices)
        {
            gl.BufferData(BufferTargetARB.ArrayBuffer, (nuint)(mesh.Vertices.Length * sizeof(float)), ptr,
                BufferUsageARB.StaticDraw);
        }

        var ebo = gl.GenBuffer();
        gl.BindBuffer(BufferTargetARB.ElementArrayBuffer, ebo);
        fixed (uint* ptr = mesh.Indices)
        {
            gl.BufferData(BufferTargetARB.ElementArrayBuffer, (nuint)(mesh.Indices.Length * sizeof(uint)), ptr,
                BufferUsageARB.StaticDraw);
        }

        var stride = (uint)(strideFloats * sizeof(float));
        gl.EnableVertexAttribArray(0);
        gl.VertexAttribPointer(0, 3, VertexAttribPointerType.Float, false, stride, (void*)0);
        gl.EnableVertexAttribArray(1);
        gl.VertexAttribPointer(1, 3, VertexAttribPointerType.Float, false, stride, (void*)(3 * sizeof(float)));
        gl.EnableVertexAttribArray(2);
        gl.VertexAttribPointer(2, 3, VertexAttribPointerType.Float, false, stride, (void*)(6 * sizeof(float)));
        gl.EnableVertexAttribArray(3);
        gl.VertexAttribPointer(3, 2, VertexAttribPointerType.Float, false, stride, (void*)(9 * sizeof(float)));

        gl.BindVertexArray(0);
        return new GpuMesh(vao, vbo, ebo, mesh.IndexCount);
    }

    private static void DeleteMesh(GL gl, ref GpuMesh? meshNullable)
    {
        if (meshNullable is not { } mesh)
            return;
        gl.DeleteVertexArray(mesh.Vao);
        gl.DeleteBuffer(mesh.Vbo);
        gl.DeleteBuffer(mesh.Ebo);
        meshNullable = null;
    }

    private static uint CreateProgram(GL gl, string vertSrc, string fragSrc)
    {
        var vs = Compile(gl, ShaderType.VertexShader, vertSrc);
        var fs = Compile(gl, ShaderType.FragmentShader, fragSrc);
        var program = gl.CreateProgram();
        gl.AttachShader(program, vs);
        gl.AttachShader(program, fs);
        gl.BindAttribLocation(program, 0, "aPos");
        gl.BindAttribLocation(program, 1, "aNormal");
        gl.BindAttribLocation(program, 2, "aColor");
        gl.BindAttribLocation(program, 3, "aUv");
        gl.LinkProgram(program);
        gl.GetProgram(program, ProgramPropertyARB.LinkStatus, out var linked);
        if (linked == 0)
        {
            var log = gl.GetProgramInfoLog(program);
            gl.DeleteProgram(program);
            gl.DeleteShader(vs);
            gl.DeleteShader(fs);
            throw new InvalidOperationException("Shader link failed: " + log);
        }

        gl.DetachShader(program, vs);
        gl.DetachShader(program, fs);
        gl.DeleteShader(vs);
        gl.DeleteShader(fs);
        return program;
    }

    private static uint Compile(GL gl, ShaderType type, string src)
    {
        var shader = gl.CreateShader(type);
        gl.ShaderSource(shader, src);
        gl.CompileShader(shader);
        gl.GetShader(shader, ShaderParameterName.CompileStatus, out var status);
        if (status == 0)
        {
            var log = gl.GetShaderInfoLog(shader);
            gl.DeleteShader(shader);
            throw new InvalidOperationException($"Shader compile failed ({type}): {log}");
        }

        return shader;
    }

    private void RaiseFailed()
    {
        if (_failedRaised)
            return;
        _failedRaised = true;
        Dispatcher.UIThread.Post(() => GlFailed?.Invoke(this, EventArgs.Empty));
    }

    private readonly record struct GpuMesh(uint Vao, uint Vbo, uint Ebo, int IndexCount);

    private sealed record SceneSnapshot(
        InterpolatedPlayerState? Camera,
        IReadOnlyList<InterpolatedPlayerState> Players,
        DomainV3? Bomb,
        MapDefinition? Map,
        Bitmap? MapImage)
    {
        public static SceneSnapshot Empty { get; } =
            new(null, Array.Empty<InterpolatedPlayerState>(), null, null, null);
    }
}
