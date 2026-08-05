using System.Collections.Concurrent;
using DemoFile;
using DemoFile.Game.Cs;
using Microsoft.Extensions.Logging;
using RoundLab.Application.Analysis;
using RoundLab.Application.Import;
using RoundLab.Application.Interfaces;
using RoundLab.Domain.Enums;
using RoundLab.Domain.Models;

namespace RoundLab.DemoParser;

/// <summary>
/// Adapter around DemoFile.Game.Cs. No DemoFile types escape this project.
/// </summary>
public sealed class Cs2DemoParserAdapter : ICs2DemoParser
{
    private readonly ILogger<Cs2DemoParserAdapter> _logger;

    public Cs2DemoParserAdapter(ILogger<Cs2DemoParserAdapter> logger)
    {
        _logger = logger;
    }

    public async Task<ParsedDemoResult> ParseAsync(
        string demoFilePath,
        DemoParseOptions options,
        IProgress<DemoParseProgress>? progress = null,
        CancellationToken cancellationToken = default)
    {
        var sw = System.Diagnostics.Stopwatch.StartNew();
        var matchId = options.MatchId;
        var outputDir = options.OutputDirectory;
        Directory.CreateDirectory(outputDir);

        var processedPath = Path.Combine(outputDir, "match.json");
        var positionsPath = Path.Combine(outputDir, "positions.rlps");

        progress?.Report(new DemoParseProgress
        {
            Fraction = 0.05,
            Stage = "Opening demo",
            Detail = Path.GetFileName(demoFilePath),
            Elapsed = sw.Elapsed
        });

        var builder = new ParseSession(options.PositionSampleRateHz, _logger);

        try
        {
            var demo = new CsDemoParser();
            builder.Attach(demo);

            await using var stream = new FileStream(
                demoFilePath,
                FileMode.Open,
                FileAccess.Read,
                FileShare.Read,
                bufferSize: 1024 * 1024,
                useAsync: true);

            var reader = DemoFileReader.Create(demo, stream);

            // Progress via elapsed estimate — demo length unknown until complete.
            using var progressCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            var progressTask = Task.Run(async () =>
            {
                while (!progressCts.IsCancellationRequested)
                {
                    try
                    {
                        await Task.Delay(250, progressCts.Token);
                    }
                    catch (OperationCanceledException)
                    {
                        break;
                    }

                    var frac = Math.Min(0.92,
                        DemoFileOpener.DecompressProgressEnd
                        + sw.Elapsed.TotalSeconds / 120.0 * (0.92 - DemoFileOpener.DecompressProgressEnd));
                    progress?.Report(new DemoParseProgress
                    {
                        Fraction = frac,
                        Stage = "Parsing demo",
                        Detail = $"Tick {demo.CurrentDemoTick.Value}",
                        Elapsed = sw.Elapsed
                    });
                }
            }, CancellationToken.None);

            try
            {
                await reader.ReadAllAsync(cancellationToken);
            }
            finally
            {
                progressCts.Cancel();
                try { await progressTask; } catch { /* ignore */ }
            }

            progress?.Report(new DemoParseProgress
            {
                Fraction = 0.92,
                Stage = "Normalizing",
                Elapsed = sw.Elapsed
            });

            var data = builder.Build(matchId, Path.GetFileName(demoFilePath), demo);

            progress?.Report(new DemoParseProgress
            {
                Fraction = 0.96,
                Stage = "Writing position stream",
                Elapsed = sw.Elapsed
            });

            if (builder.PositionSamples.Count == 0)
                _logger.LogWarning("Parsed demo produced zero position samples — playback will have no movement");
            else
                _logger.LogInformation("Wrote {Count} position samples to {Path}", builder.PositionSamples.Count, positionsPath);

            await WritePositionsAsync(positionsPath, builder.PositionSamples, options.PositionSampleRateHz, cancellationToken);

            var json = System.Text.Json.JsonSerializer.Serialize(data, Application.Export.RoundExportService.JsonOptions);
            await File.WriteAllTextAsync(processedPath, json, cancellationToken);

            progress?.Report(new DemoParseProgress
            {
                Fraction = 1,
                Stage = "Done",
                Elapsed = sw.Elapsed
            });

            return new ParsedDemoResult
            {
                Data = data,
                PositionStreamPath = positionsPath,
                ProcessedDataPath = processedPath
            };
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex) when (IsUnsupportedFormat(ex))
        {
            _logger.LogError(ex, "Unsupported CS2 demo format: {Path}", demoFilePath);
            throw new UnsupportedDemoFormatException(
                "This demo uses a newer CS2 format that the installed parser does not support yet.",
                ex);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Demo parse failed: {Path}", demoFilePath);
            // Partial / corrupt demos: if we collected anything useful, still try to return it.
            if (builder.HasUsableData)
            {
                _logger.LogWarning("Returning partially parsed demo data despite error.");
                var data = builder.BuildPartial(matchId, Path.GetFileName(demoFilePath));
                await WritePositionsAsync(positionsPath, builder.PositionSamples, options.PositionSampleRateHz, cancellationToken);
                var json = System.Text.Json.JsonSerializer.Serialize(data, Application.Export.RoundExportService.JsonOptions);
                await File.WriteAllTextAsync(processedPath, json, cancellationToken);
                return new ParsedDemoResult
                {
                    Data = data,
                    PositionStreamPath = positionsPath,
                    ProcessedDataPath = processedPath
                };
            }

            throw;
        }
    }

    private static bool IsUnsupportedFormat(Exception ex)
    {
        var message = ex.ToString();
        return message.Contains("demo version", StringComparison.OrdinalIgnoreCase)
               || message.Contains("unsupported", StringComparison.OrdinalIgnoreCase)
               || message.Contains("unknown demo", StringComparison.OrdinalIgnoreCase)
               || message.Contains("network protocol", StringComparison.OrdinalIgnoreCase)
               || message.Contains("DemoFileStamp", StringComparison.OrdinalIgnoreCase);
    }

    private static async Task WritePositionsAsync(
        string path,
        List<PositionSample> samples,
        int sampleRate,
        CancellationToken ct)
    {
        await PositionStreamWriter.WriteAsync(path, samples, sampleRate, ct);
    }
}

internal static class PositionStreamWriter
{
    private const uint Magic = 0x53504C52;

    public static async Task WriteAsync(string path, List<PositionSample> samples, int sampleRate, CancellationToken ct)
    {
        await using var fs = new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.None, 64 * 1024, true);
        var header = new byte[12];
        System.Buffers.Binary.BinaryPrimitives.WriteUInt32LittleEndian(header.AsSpan(0), Magic);
        System.Buffers.Binary.BinaryPrimitives.WriteInt32LittleEndian(header.AsSpan(4), 1);
        System.Buffers.Binary.BinaryPrimitives.WriteInt32LittleEndian(header.AsSpan(8), sampleRate);
        await fs.WriteAsync(header, ct);

        await using var gzip = new System.IO.Compression.GZipStream(fs, System.IO.Compression.CompressionLevel.Optimal, leaveOpen: true);
        await using var writer = new BinaryWriter(gzip, System.Text.Encoding.UTF8, leaveOpen: true);
        foreach (var sample in samples)
        {
            ct.ThrowIfCancellationRequested();
            writer.Write(sample.Tick);
            writer.Write(sample.PlayerId);
            writer.Write(sample.Position.X);
            writer.Write(sample.Position.Y);
            writer.Write(sample.Position.Z);
            writer.Write(sample.View.Pitch);
            writer.Write(sample.View.Yaw);
            byte flags = 0;
            if (sample.IsAlive) flags |= 1;
            flags |= (byte)(((int)sample.Team & 0x3) << 1);
            writer.Write(flags);
            writer.Write(sample.Health);
            writer.Write(sample.Armour);
            var weapon = sample.ActiveWeapon ?? string.Empty;
            var bytes = System.Text.Encoding.UTF8.GetBytes(weapon);
            var len = Math.Min(bytes.Length, 255);
            writer.Write((byte)len);
            writer.Write(bytes, 0, len);
        }
    }
}

internal sealed class ParseSession
{
    private readonly int _sampleRateHz;
    private readonly ILogger _logger;
    private readonly List<DemoEvent> _events = [];
    private readonly List<PositionSample> _samples = [];
    private readonly Dictionary<int, PlayerInfo> _players = new();
    private readonly List<RoundData> _rounds = [];
    private readonly Dictionary<int, DemoEvent> _utilityByEntityId = new();
    private readonly Dictionary<int, ActiveProjectile> _activeProjectiles = new();
    private readonly Dictionary<int, DemoEvent> _flashDetonateByEntity = new();
    private readonly List<DemoEvent> _pendingThrows = [];
    private long _nextEventId = 1;
    private int _currentRound;
    private RoundData? _activeRound;
    private int _tickInterval;
    private int _lastSampleTick = -1;
    private CsDemoParser? _demo;
    private bool _warmupEnded;

    public ParseSession(int sampleRateHz, ILogger logger)
    {
        _sampleRateHz = Math.Clamp(sampleRateHz, 4, 64);
        _logger = logger;
    }

    public List<PositionSample> PositionSamples => _samples;
    public bool HasUsableData => _rounds.Count > 0 || _events.Count > 0 || _players.Count > 0;

    public void Attach(CsDemoParser demo)
    {
        _demo = demo;
        var ev = demo.Source1GameEvents;

        ev.RoundStart += OnRoundStart;
        ev.RoundFreezeEnd += OnFreezeEnd;
        ev.RoundEnd += OnRoundEnd;
        ev.PlayerDeath += OnPlayerDeath;
        ev.PlayerHurt += OnPlayerHurt;
        ev.WeaponFire += OnWeaponFire;
        ev.BulletImpact += OnBulletImpact;
        ev.BulletDamage += OnBulletDamage;
        ev.GrenadeThrown += OnGrenadeThrown;
        ev.FlashbangDetonate += e => OnDetonate(e.Player, e.X, e.Y, e.Z, UtilityType.Flashbang, e.Entityid);
        ev.HegrenadeDetonate += e => OnDetonate(e.Player, e.X, e.Y, e.Z, UtilityType.HeGrenade, e.Entityid);
        ev.SmokegrenadeDetonate += e => OnDetonate(e.Player, e.X, e.Y, e.Z, UtilityType.Smoke, e.Entityid);
        ev.SmokegrenadeExpired += e => OnUtilityExpired(e.Entityid, e.X, e.Y, e.Z);
        ev.MolotovDetonate += e => OnDetonate(e.Player, e.X, e.Y, e.Z, UtilityType.Molotov);
        ev.InfernoStartburn += OnInfernoStart;
        ev.InfernoExpire += e => OnUtilityExpired(e.Entityid, e.X, e.Y, e.Z);
        ev.InfernoExtinguish += e => OnUtilityExpired(e.Entityid, e.X, e.Y, e.Z);
        ev.DecoyDetonate += e => OnDetonate(e.Player, e.X, e.Y, e.Z, UtilityType.Decoy, e.Entityid);
        ev.PlayerBlind += OnPlayerBlind;
        ev.BombBeginplant += OnBombBeginPlant;
        ev.BombAbortplant += OnBombAbortPlant;
        ev.BombPlanted += OnBombPlanted;
        ev.BombBegindefuse += OnBombBeginDefuse;
        ev.BombAbortdefuse += OnBombAbortDefuse;
        ev.BombDefused += OnBombDefused;
        ev.BombDropped += OnBombDropped;
        ev.BombPickup += OnBombPickup;
        ev.BombExploded += OnBombExploded;

        demo.EntityEvents.CSmokeGrenadeProjectile.Create += OnProjectileCreated;
        demo.EntityEvents.CSmokeGrenadeProjectile.Delete += OnProjectileDeleted;
        demo.EntityEvents.CMolotovProjectile.Create += OnProjectileCreated;
        demo.EntityEvents.CMolotovProjectile.Delete += OnProjectileDeleted;
        demo.EntityEvents.CHEGrenadeProjectile.Create += OnProjectileCreated;
        demo.EntityEvents.CHEGrenadeProjectile.Delete += OnProjectileDeleted;
        demo.EntityEvents.CFlashbangProjectile.Create += OnProjectileCreated;
        demo.EntityEvents.CFlashbangProjectile.Delete += OnProjectileDeleted;
        demo.EntityEvents.CDecoyProjectile.Create += OnProjectileCreated;
        demo.EntityEvents.CDecoyProjectile.Delete += OnProjectileDeleted;
        demo.EntityEvents.CInferno.PostUpdate += OnInfernoUpdated;

        demo.OnCommandFinishPersistent += OnTick;
    }

    private void OnTick()
    {
        if (_demo is null) return;
        var tick = _demo.CurrentDemoTick.Value;
        if (tick < 0)
            return;

        SampleProjectiles();

        if (_tickInterval <= 0)
        {
            var rate = Math.Max(CsDemoParser.TickRate, 64);
            _tickInterval = Math.Max(1, rate / _sampleRateHz);
        }

        // First sample, or enough ticks since the last one (avoid int overflow).
        if (_lastSampleTick >= 0 && tick - _lastSampleTick < _tickInterval)
            return;

        _lastSampleTick = tick;

        foreach (var controller in _demo.Players)
        {
            if (controller is null) continue;
            EnsurePlayer(controller);

            // Pawn property is typed as CBasePlayerPawn; cast to CCSPlayerPawn for CS2 fields.
            var pawn = controller.Pawn as CCSPlayerPawn;
            if (pawn is null)
                continue;

            var origin = pawn.Origin;
            var eye = pawn.EyeAngles;
            var team = MapTeam(controller.CSTeamNum);
            string? weaponName = null;
            try
            {
                weaponName = pawn.ActiveWeapon?.EconItem?.Name;
            }
            catch
            {
                // Weapon entity can be transient mid-tick.
            }

            _samples.Add(new PositionSample
            {
                Tick = tick,
                PlayerId = (int)controller.EntityIndex.Value,
                Position = new Vector3(origin.X, origin.Y, origin.Z),
                View = new ViewAngles(eye.Pitch, eye.Yaw),
                IsAlive = pawn.IsAlive,
                Team = team,
                Health = (byte)Math.Clamp(pawn.Health, 0, 255),
                Armour = (byte)Math.Clamp(pawn.ArmorValue, 0, 255),
                ActiveWeapon = weaponName
            });
        }
    }

    private void OnRoundStart(Source1RoundStartEvent _)
    {
        if (_demo is null) return;
        if (_demo.GameRules?.WarmupPeriod == true)
            return;

        _warmupEnded = true;
        FinalizeActiveRound(_demo.CurrentDemoTick.Value);
        _utilityByEntityId.Clear();
        _activeProjectiles.Clear();
        _flashDetonateByEntity.Clear();
        _pendingThrows.Clear();

        _currentRound++;
        _activeRound = new RoundData
        {
            RoundNumber = _currentRound,
            StartTick = _demo.CurrentDemoTick.Value
        };

        CaptureEconomy(_activeRound);

        AddEvent(new DemoEvent
        {
            Type = DemoEventType.RoundStart,
            Tick = _demo.CurrentDemoTick.Value,
            RoundNumber = _currentRound
        });
    }

    private void OnFreezeEnd(Source1RoundFreezeEndEvent _)
    {
        if (_demo is null || _activeRound is null) return;
        _activeRound.FreezeEndTick = _demo.CurrentDemoTick.Value;
        // Buy phase is over — capture true freeze-end loadout values.
        CaptureEconomy(_activeRound, atFreezeEnd: true);
        AddEvent(new DemoEvent
        {
            Type = DemoEventType.FreezeTimeEnd,
            Tick = _demo.CurrentDemoTick.Value,
            RoundNumber = _currentRound
        });
    }

    private void OnRoundEnd(Source1RoundEndEvent e)
    {
        if (_demo is null || _activeRound is null) return;

        _activeRound.EndTick = _demo.CurrentDemoTick.Value;
        _activeRound.Winner = MapTeamNumber(e.Winner);
        _activeRound.WinReason = MapWinReason(e.Reason);
        CaptureRemainingUtility(_activeRound);

        AddEvent(new DemoEvent
        {
            Type = DemoEventType.RoundEnd,
            Tick = _demo.CurrentDemoTick.Value,
            RoundNumber = _currentRound,
            Winner = _activeRound.Winner,
            WinReason = _activeRound.WinReason,
            BombSite = _activeRound.BombSite
        });

        _rounds.Add(_activeRound);
        _activeRound = null;
    }

    private void OnPlayerDeath(Source1PlayerDeathEvent e)
    {
        if (_demo is null || !_warmupEnded) return;
        var victim = e.Player;
        var attacker = e.Attacker;
        if (victim is not null) EnsurePlayer(victim);
        if (attacker is not null) EnsurePlayer(attacker);
        if (e.Assister is not null) EnsurePlayer(e.Assister);

        var pos = e.PlayerPawn?.Origin;
        var tick = _demo.CurrentDemoTick.Value;

        AddEvent(new DemoEvent
        {
            Type = DemoEventType.Kill,
            Tick = tick,
            RoundNumber = _currentRound,
            ActorPlayerId = attacker is null ? null : (int)attacker.EntityIndex.Value,
            TargetPlayerId = victim is null ? null : (int)victim.EntityIndex.Value,
            AssisterPlayerId = e.Assister is null ? null : (int)e.Assister.EntityIndex.Value,
            ActorTeam = attacker is null ? null : MapTeam(attacker.CSTeamNum),
            Weapon = e.Weapon,
            Headshot = e.Headshot,
            Wallbang = e.Penetrated > 0,
            DamageHealth = e.DmgHealth,
            DamageArmor = e.DmgArmor,
            Position = pos is null ? null : new Vector3(pos.Value.X, pos.Value.Y, pos.Value.Z)
        });

        AddEvent(new DemoEvent
        {
            Type = DemoEventType.PlayerDeath,
            Tick = tick,
            RoundNumber = _currentRound,
            ActorPlayerId = victim is null ? null : (int)victim.EntityIndex.Value,
            ActorTeam = victim is null ? null : MapTeam(victim.CSTeamNum),
            Position = pos is null ? null : new Vector3(pos.Value.X, pos.Value.Y, pos.Value.Z)
        });

        if (e.Assister is not null)
        {
            AddEvent(new DemoEvent
            {
                Type = DemoEventType.Assist,
                Tick = tick,
                RoundNumber = _currentRound,
                ActorPlayerId = (int)e.Assister.EntityIndex.Value,
                TargetPlayerId = victim is null ? null : (int)victim.EntityIndex.Value,
                ActorTeam = MapTeam(e.Assister.CSTeamNum)
            });
        }
    }

    private void OnPlayerHurt(Source1PlayerHurtEvent e)
    {
        if (_demo is null || !_warmupEnded) return;
        if (e.Player is not null) EnsurePlayer(e.Player);
        if (e.Attacker is not null) EnsurePlayer(e.Attacker);

        var victimPos = e.PlayerPawn?.Origin;
        var attackerPos = e.AttackerPawn?.Origin;

        AddEvent(new DemoEvent
        {
            Type = DemoEventType.Damage,
            Tick = _demo.CurrentDemoTick.Value,
            RoundNumber = _currentRound,
            ActorPlayerId = e.Attacker is null ? null : (int)e.Attacker.EntityIndex.Value,
            TargetPlayerId = e.Player is null ? null : (int)e.Player.EntityIndex.Value,
            ActorTeam = e.Attacker is null ? null : MapTeam(e.Attacker.CSTeamNum),
            Weapon = e.Weapon,
            DamageHealth = e.DmgHealth,
            DamageArmor = e.DmgArmor,
            Headshot = e.Hitgroup == 1,
            Position = victimPos is null ? null : new Vector3(victimPos.Value.X, victimPos.Value.Y, victimPos.Value.Z),
            TargetPosition = attackerPos is null
                ? null
                : new Vector3(attackerPos.Value.X, attackerPos.Value.Y, attackerPos.Value.Z)
        });
    }

    private void OnWeaponFire(Source1WeaponFireEvent e)
    {
        if (_demo is null || !_warmupEnded) return;
        if (e.Player is not null) EnsurePlayer(e.Player);
        var pawn = e.PlayerPawn;
        var pos = pawn?.Origin;
        ViewAngles? aim = null;
        if (pawn is not null)
        {
            var eye = pawn.EyeAngles;
            aim = new ViewAngles(eye.Pitch, eye.Yaw);
        }

        var tick = _demo.CurrentDemoTick.Value;
        var actorId = e.Player is null ? null : (int?)e.Player.EntityIndex.Value;
        var team = e.Player is null ? null : (TeamSide?)MapTeam(e.Player.CSTeamNum);
        var from = pos is { } p
            ? new Vector3?(new Vector3(p.X, p.Y, p.Z))
            : null;

        AddEvent(new DemoEvent
        {
            Type = DemoEventType.WeaponFire,
            Tick = tick,
            RoundNumber = _currentRound,
            ActorPlayerId = actorId,
            ActorTeam = team,
            Weapon = e.Weapon,
            Position = from,
            ThrowAngles = aim
        });
    }

    private void OnBulletImpact(Source1BulletImpactEvent e)
    {
        if (_demo is null || !_warmupEnded) return;
        if (e.Player is not null) EnsurePlayer(e.Player);

        var shooterPos = e.PlayerPawn?.Origin;
        Vector3? from = null;
        if (shooterPos is { } origin)
        {
            var z = origin.Z + 64f;
            if (e.PlayerPawn is { } pawn)
            {
                try { z = origin.Z + pawn.ViewOffset.Z; }
                catch { /* keep default */ }
            }

            from = new Vector3(origin.X, origin.Y, z);
        }

        AddEvent(new DemoEvent
        {
            Type = DemoEventType.BulletImpact,
            Tick = _demo.CurrentDemoTick.Value,
            RoundNumber = _currentRound,
            ActorPlayerId = e.Player is null ? null : (int)e.Player.EntityIndex.Value,
            ActorTeam = e.Player is null ? null : MapTeam(e.Player.CSTeamNum),
            Position = from,
            TargetPosition = new Vector3(e.X, e.Y, e.Z)
        });
    }

    private void OnBulletDamage(Source1BulletDamageEvent e)
    {
        if (_demo is null || !_warmupEnded) return;
        if (e.Attacker is not null) EnsurePlayer(e.Attacker);
        if (e.Victim is not null) EnsurePlayer(e.Victim);

        var attackerOrigin = e.AttackerPawn?.Origin;
        var victimOrigin = e.VictimPawn?.Origin;
        if (attackerOrigin is null || victimOrigin is null)
            return;

        var fromZ = attackerOrigin.Value.Z + 64f;
        try
        {
            if (e.AttackerPawn is not null)
                fromZ = attackerOrigin.Value.Z + e.AttackerPawn.ViewOffset.Z;
        }
        catch { /* ignore */ }

        var toZ = victimOrigin.Value.Z + 48f;
        AddEvent(new DemoEvent
        {
            Type = DemoEventType.BulletImpact,
            Tick = _demo.CurrentDemoTick.Value,
            RoundNumber = _currentRound,
            ActorPlayerId = e.Attacker is null ? null : (int)e.Attacker.EntityIndex.Value,
            TargetPlayerId = e.Victim is null ? null : (int)e.Victim.EntityIndex.Value,
            ActorTeam = e.Attacker is null ? null : MapTeam(e.Attacker.CSTeamNum),
            Position = new Vector3(attackerOrigin.Value.X, attackerOrigin.Value.Y, fromZ),
            TargetPosition = new Vector3(victimOrigin.Value.X, victimOrigin.Value.Y, toZ),
            Wallbang = e.NumPenetrations > 0,
            Notes = e.NoScope ? "noscope" : null
        });
    }

    private void OnGrenadeThrown(Source1GrenadeThrownEvent e)
    {
        if (_demo is null || !_warmupEnded) return;
        if (e.Player is not null) EnsurePlayer(e.Player);
        var pawn = e.PlayerPawn;
        var pos = pawn?.Origin;
        var utility = MapUtility(e.Weapon);
        ViewAngles? throwAngles = null;
        float? throwStrength = null;
        if (pawn is not null)
        {
            var eye = pawn.EyeAngles;
            throwAngles = new ViewAngles(eye.Pitch, eye.Yaw);
            try
            {
                if (pawn.ActiveWeapon is CBaseCSGrenade grenade)
                    throwStrength = grenade.ThrowStrength;
            }
            catch
            {
                // Weapon may already be the projectile.
            }
        }

        var evt = new DemoEvent
        {
            Type = DemoEventType.GrenadeThrow,
            Tick = _demo.CurrentDemoTick.Value,
            RoundNumber = _currentRound,
            ActorPlayerId = e.Player is null ? null : (int)e.Player.EntityIndex.Value,
            ActorTeam = e.Player is null ? null : MapTeam(e.Player.CSTeamNum),
            Weapon = e.Weapon,
            UtilityType = utility,
            Position = pos is null ? null : new Vector3(pos.Value.X, pos.Value.Y, pos.Value.Z),
            ThrowAngles = throwAngles,
            ThrowStrength = throwStrength,
            Trajectory = [],
            BouncePositions = []
        };
        AddEvent(evt);
        _pendingThrows.Add(evt);

        if (_activeRound is not null && e.Player is not null && utility is not null)
        {
            var pid = (int)e.Player.EntityIndex.Value;
            if (!_activeRound.Utility.Thrown.TryGetValue(pid, out var bag))
            {
                bag = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
                _activeRound.Utility.Thrown[pid] = bag;
            }

            var key = utility.Value.ToString();
            bag[key] = bag.GetValueOrDefault(key) + 1;
        }
    }

    private void OnProjectileCreated(CBaseCSGrenadeProjectile projectile)
    {
        if (_demo is null || !_warmupEnded || projectile is null) return;
        var entityId = (int)projectile.EntityIndex.Value;
        if (_activeProjectiles.ContainsKey(entityId))
            return;

        var throwerId = projectile.Thrower?.OriginalController is CCSPlayerController oc
            ? (int?)oc.EntityIndex.Value
            : projectile.Thrower?.Controller is CCSPlayerController c
                ? (int?)c.EntityIndex.Value
                : null;

        var utility = InferUtilityFromProjectile(projectile);
        var throwEvt = FindPendingThrow(throwerId, utility);

        // Many CS2 demos never emit grenade_thrown — synthesize from the projectile entity.
        if (throwEvt is null)
        {
            var initPos = projectile.InitialPosition;
            var origin = projectile.Origin;
            var pos = initPos.X != 0 || initPos.Y != 0 || initPos.Z != 0
                ? new Vector3(initPos.X, initPos.Y, initPos.Z)
                : new Vector3(origin.X, origin.Y, origin.Z);

            ViewAngles? angles = null;
            float? strength = null;
            TeamSide? team = null;
            if (projectile.Thrower is { } throwerPawn)
            {
                var eye = throwerPawn.EyeAngles;
                angles = new ViewAngles(eye.Pitch, eye.Yaw);
                team = MapTeam(throwerPawn.CSTeamNum);
            }

            throwEvt = new DemoEvent
            {
                Type = DemoEventType.GrenadeThrow,
                Tick = _demo.CurrentDemoTick.Value,
                RoundNumber = _currentRound,
                ActorPlayerId = throwerId,
                ActorTeam = team,
                UtilityType = utility,
                Position = pos,
                ThrowAngles = angles,
                ThrowStrength = strength,
                Trajectory = [],
                BouncePositions = []
            };
            AddEvent(throwEvt);

            if (_activeRound is not null && throwerId is int pid && utility is not null)
            {
                if (!_activeRound.Utility.Thrown.TryGetValue(pid, out var bag))
                {
                    bag = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
                    _activeRound.Utility.Thrown[pid] = bag;
                }

                var key = utility.Value.ToString();
                bag[key] = bag.GetValueOrDefault(key) + 1;
            }
        }

        var initPosition = projectile.InitialPosition;
        var initVel = projectile.InitialVelocity;
        if (initPosition.X != 0 || initPosition.Y != 0 || initPosition.Z != 0)
            throwEvt.Position ??= new Vector3(initPosition.X, initPosition.Y, initPosition.Z);

        throwEvt.InitialVelocity = new Vector3(initVel.X, initVel.Y, initVel.Z);
        throwEvt.EntityId = entityId;
        throwEvt.Trajectory ??= [];
        throwEvt.BouncePositions ??= [];
        throwEvt.UtilityType ??= utility;

        if (throwEvt.ThrowAngles is null && (initVel.X != 0 || initVel.Y != 0))
        {
            var yaw = MathF.Atan2(initVel.Y, initVel.X) * (180f / MathF.PI);
            var horiz = MathF.Sqrt(initVel.X * initVel.X + initVel.Y * initVel.Y);
            var pitch = horiz > 0.001f
                ? -MathF.Atan2(initVel.Z, horiz) * (180f / MathF.PI)
                : 0f;
            throwEvt.ThrowAngles = new ViewAngles(pitch, yaw);
        }
        else if (throwEvt.ThrowAngles is null && projectile.Thrower is { } pawn)
        {
            var eye = pawn.EyeAngles;
            throwEvt.ThrowAngles = new ViewAngles(eye.Pitch, eye.Yaw);
        }

        var currentOrigin = projectile.Origin;
        throwEvt.Trajectory.Add(new Vector3(currentOrigin.X, currentOrigin.Y, currentOrigin.Z));

        _activeProjectiles[entityId] = new ActiveProjectile(projectile, throwEvt, projectile.Bounces);
        _pendingThrows.Remove(throwEvt);
    }

    private void OnProjectileDeleted(CBaseCSGrenadeProjectile projectile)
    {
        if (projectile is null) return;
        var entityId = (int)projectile.EntityIndex.Value;
        if (!_activeProjectiles.Remove(entityId, out var active))
            return;

        var origin = projectile.Origin;
        AppendTrajectoryPoint(active.ThrowEvent, new Vector3(origin.X, origin.Y, origin.Z), force: true);
        active.ThrowEvent.BounceCount = Math.Max(active.ThrowEvent.BounceCount, projectile.Bounces);
    }

    private void SampleProjectiles()
    {
        if (_activeProjectiles.Count == 0) return;

        foreach (var active in _activeProjectiles.Values)
        {
            var projectile = active.Projectile;
            var origin = projectile.Origin;
            var point = new Vector3(origin.X, origin.Y, origin.Z);

            if (projectile.Bounces > active.LastBounceCount)
            {
                active.LastBounceCount = projectile.Bounces;
                active.ThrowEvent.BounceCount = projectile.Bounces;
                active.ThrowEvent.BouncePositions ??= [];
                active.ThrowEvent.BouncePositions.Add(point);
                AppendTrajectoryPoint(active.ThrowEvent, point, force: true);
            }
            else
            {
                AppendTrajectoryPoint(active.ThrowEvent, point, force: false);
            }
        }
    }

    private static void AppendTrajectoryPoint(DemoEvent throwEvt, Vector3 point, bool force)
    {
        throwEvt.Trajectory ??= [];
        if (throwEvt.Trajectory.Count > 0)
        {
            var last = throwEvt.Trajectory[^1];
            var dx = last.X - point.X;
            var dy = last.Y - point.Y;
            var dz = last.Z - point.Z;
            if (!force && dx * dx + dy * dy + dz * dz < 36f) // <6u
                return;
        }

        if (throwEvt.Trajectory.Count < 256)
            throwEvt.Trajectory.Add(point);
    }

    private DemoEvent? FindPendingThrow(int? throwerId, UtilityType? utility)
    {
        for (var i = _pendingThrows.Count - 1; i >= 0; i--)
        {
            var t = _pendingThrows[i];
            if (throwerId is int id && t.ActorPlayerId is int actor && actor != id)
                continue;
            if (utility is { } u && t.UtilityType is { } ut && ut != u && u != UtilityType.Unknown && ut != UtilityType.Unknown)
                continue;
            return t;
        }

        // Fallback: most recent unmatched throw by this player.
        for (var i = _events.Count - 1; i >= 0; i--)
        {
            var t = _events[i];
            if (t.Type != DemoEventType.GrenadeThrow) continue;
            if (t.Trajectory is { Count: > 2 }) continue;
            if (throwerId is int id && t.ActorPlayerId is int actor && actor != id)
                continue;
            if (_demo is not null && _demo.CurrentDemoTick.Value - t.Tick > 64 * 4)
                break;
            return t;
        }

        return null;
    }

    private static UtilityType? InferUtilityFromProjectile(CBaseCSGrenadeProjectile projectile) =>
        projectile switch
        {
            CSmokeGrenadeProjectile => UtilityType.Smoke,
            CMolotovProjectile => UtilityType.Molotov,
            CHEGrenadeProjectile => UtilityType.HeGrenade,
            CFlashbangProjectile => UtilityType.Flashbang,
            CDecoyProjectile => UtilityType.Decoy,
            _ => null
        };

    private void OnInfernoUpdated(CInferno inferno)
    {
        if (_demo is null || !_warmupEnded || inferno is null) return;
        if (inferno.FireCount <= 0) return;

        var entityId = (int)inferno.EntityIndex.Value;
        if (!_utilityByEntityId.TryGetValue(entityId, out var evt))
        {
            // Inferno entity id may differ from startburn game-event id; match by proximity.
            var positions = inferno.FirePositions;
            if (positions is null || positions.Length == 0) return;
            var first = positions[0];
            evt = FindNearestFireDetonate(first.X, first.Y, _demo.CurrentDemoTick.Value);
            if (evt is null) return;
            _utilityByEntityId[entityId] = evt;
        }

        var firePositions = inferno.FirePositions;
        var burning = inferno.FireIsBurning;
        if (firePositions is null) return;

        var points = new List<Vector3>(inferno.FireCount);
        var limit = Math.Min(inferno.FireCount, firePositions.Length);
        for (var i = 0; i < limit; i++)
        {
            if (burning is { Length: > 0 } && i < burning.Length && !burning[i])
                continue;
            var p = firePositions[i];
            if (p.X == 0 && p.Y == 0 && p.Z == 0) continue;
            points.Add(new Vector3(p.X, p.Y, p.Z));
        }

        if (points.Count > 0)
            evt.AreaPoints = points;
    }

    private DemoEvent? FindNearestFireDetonate(float x, float y, int tick)
    {
        DemoEvent? best = null;
        var bestDist = float.MaxValue;
        foreach (var candidate in _events)
        {
            if (candidate.Type != DemoEventType.GrenadeDetonate) continue;
            if (candidate.UtilityType is not (UtilityType.Molotov or UtilityType.Incendiary)) continue;
            if (candidate.EndTick is not null) continue;
            if (tick - candidate.Tick is < 0 or > 64 * 8) continue;
            if (candidate.Position is null) continue;
            var dx = candidate.Position.Value.X - x;
            var dy = candidate.Position.Value.Y - y;
            var dist = dx * dx + dy * dy;
            if (dist < bestDist)
            {
                bestDist = dist;
                best = candidate;
            }
        }

        return bestDist < 600_000f ? best : null;
    }

    private void OnDetonate(
        CCSPlayerController? player,
        float x,
        float y,
        float z,
        UtilityType type,
        int? entityId = null)
    {
        if (_demo is null || !_warmupEnded) return;
        if (player is not null) EnsurePlayer(player);

        var evt = new DemoEvent
        {
            Type = DemoEventType.GrenadeDetonate,
            Tick = _demo.CurrentDemoTick.Value,
            RoundNumber = _currentRound,
            ActorPlayerId = player is null ? null : (int)player.EntityIndex.Value,
            ActorTeam = player is null ? null : MapTeam(player.CSTeamNum),
            UtilityType = type,
            Position = new Vector3(x, y, z),
            EntityId = entityId
        };
        AddEvent(evt);
        if (entityId is int id and > 0)
        {
            _utilityByEntityId[id] = evt;
            if (type == UtilityType.Flashbang)
                _flashDetonateByEntity[id] = evt;
        }

        // Attach landing to matching throw trajectory.
        if (player is not null)
        {
            var pid = (int)player.EntityIndex.Value;
            for (var i = _events.Count - 1; i >= 0; i--)
            {
                var t = _events[i];
                if (t.Type != DemoEventType.GrenadeThrow) continue;
                if (t.ActorPlayerId != pid) continue;
                if (t.UtilityType is { } ut && ut != type) continue;
                if (_demo.CurrentDemoTick.Value - t.Tick > 64 * 8) break;
                t.TargetPosition = evt.Position;
                AppendTrajectoryPoint(t, evt.Position.Value, force: true);
                break;
            }
        }
    }

    private void OnInfernoStart(Source1InfernoStartburnEvent e)
    {
        if (_demo is null || !_warmupEnded) return;
        var tick = _demo.CurrentDemoTick.Value;
        var pos = new Vector3(e.X, e.Y, e.Z);

        // Prefer linking to a recent molotov/incendiary detonate so throw→land arcs stay paired.
        DemoEvent? linked = null;
        var bestDist = float.MaxValue;
        foreach (var candidate in _events)
        {
            if (candidate.Type != DemoEventType.GrenadeDetonate) continue;
            if (candidate.UtilityType is not (UtilityType.Molotov or UtilityType.Incendiary)) continue;
            if (candidate.EndTick is not null) continue;
            if (tick - candidate.Tick is < 0 or > 64 * 3) continue;
            if (candidate.Position is null) continue;
            var dx = candidate.Position.Value.X - e.X;
            var dy = candidate.Position.Value.Y - e.Y;
            var dist = dx * dx + dy * dy;
            if (dist < bestDist)
            {
                bestDist = dist;
                linked = candidate;
            }
        }

        if (linked is not null && bestDist < 250_000f) // ~500u
        {
            linked.Position = pos;
            if (e.Entityid > 0)
                _utilityByEntityId[e.Entityid] = linked;
            return;
        }

        var evt = new DemoEvent
        {
            Type = DemoEventType.GrenadeDetonate,
            Tick = tick,
            RoundNumber = _currentRound,
            UtilityType = UtilityType.Molotov,
            Position = pos
        };
        AddEvent(evt);
        if (e.Entityid > 0)
            _utilityByEntityId[e.Entityid] = evt;
    }

    private void OnUtilityExpired(int entityId, float x, float y, float z)
    {
        if (_demo is null || !_warmupEnded) return;
        var tick = _demo.CurrentDemoTick.Value;

        if (entityId > 0 && _utilityByEntityId.TryGetValue(entityId, out var tracked))
        {
            tracked.EndTick = tick;
            _utilityByEntityId.Remove(entityId);
            return;
        }

        // Fallback: nearest open smoke/fire detonate.
        DemoEvent? best = null;
        var bestDist = float.MaxValue;
        foreach (var candidate in _events)
        {
            if (candidate.Type != DemoEventType.GrenadeDetonate) continue;
            if (candidate.EndTick is not null) continue;
            if (candidate.UtilityType is not (UtilityType.Smoke or UtilityType.Molotov or UtilityType.Incendiary))
                continue;
            if (candidate.Position is null) continue;
            var dx = candidate.Position.Value.X - x;
            var dy = candidate.Position.Value.Y - y;
            var dist = dx * dx + dy * dy;
            if (dist < bestDist)
            {
                bestDist = dist;
                best = candidate;
            }
        }

        if (best is not null && bestDist < 400_000f)
            best.EndTick = tick;
    }

    private void OnPlayerBlind(Source1PlayerBlindEvent e)
    {
        if (_demo is null || !_warmupEnded) return;
        if (e.Player is not null) EnsurePlayer(e.Player);
        if (e.Attacker is not null) EnsurePlayer(e.Attacker);

        // Prefer aggregating onto the flash detonate entity when available.
        if (e.Entityid > 0 && _flashDetonateByEntity.TryGetValue(e.Entityid, out var flashDet))
        {
            flashDet.AffectedPlayerCount++;
            if (e.BlindDuration > flashDet.MaxEffectDuration)
                flashDet.MaxEffectDuration = e.BlindDuration;
        }

        AddEvent(new DemoEvent
        {
            Type = DemoEventType.Flash,
            Tick = _demo.CurrentDemoTick.Value,
            RoundNumber = _currentRound,
            ActorPlayerId = e.Attacker is null ? null : (int)e.Attacker.EntityIndex.Value,
            TargetPlayerId = e.Player is null ? null : (int)e.Player.EntityIndex.Value,
            EntityId = e.Entityid > 0 ? e.Entityid : null,
            MaxEffectDuration = e.BlindDuration,
            Notes = $"duration={e.BlindDuration:F2}"
        });
    }

    private void OnBombBeginPlant(Source1BombBeginplantEvent e)
    {
        if (_demo is null || !_warmupEnded) return;
        if (e.Player is not null) EnsurePlayer(e.Player);
        var pos = e.PlayerPawn?.Origin;
        AddEvent(new DemoEvent
        {
            Type = DemoEventType.BombBeginPlant,
            Tick = _demo.CurrentDemoTick.Value,
            RoundNumber = _currentRound,
            ActorPlayerId = e.Player is null ? null : (int)e.Player.EntityIndex.Value,
            ActorTeam = TeamSide.Terrorist,
            BombSite = MapBombSite(e.Site),
            Position = pos is null ? null : new Vector3(pos.Value.X, pos.Value.Y, pos.Value.Z),
            MaxEffectDuration = 3.2f
        });
    }

    private void OnBombAbortPlant(Source1BombAbortplantEvent e)
    {
        if (_demo is null || !_warmupEnded) return;
        CloseOpenBombAction(DemoEventType.BombBeginPlant, _demo.CurrentDemoTick.Value);
        var pos = e.PlayerPawn?.Origin;
        AddEvent(new DemoEvent
        {
            Type = DemoEventType.BombAbortPlant,
            Tick = _demo.CurrentDemoTick.Value,
            RoundNumber = _currentRound,
            ActorPlayerId = e.Player is null ? null : (int)e.Player.EntityIndex.Value,
            ActorTeam = TeamSide.Terrorist,
            BombSite = MapBombSite(e.Site),
            Position = pos is null ? null : new Vector3(pos.Value.X, pos.Value.Y, pos.Value.Z)
        });
    }

    private void OnBombPlanted(Source1BombPlantedEvent e)
    {
        if (_demo is null || !_warmupEnded) return;
        if (e.Player is not null) EnsurePlayer(e.Player);
        var site = MapBombSite(e.Site);
        if (_activeRound is not null)
            _activeRound.BombSite = site;

        var tick = _demo.CurrentDemoTick.Value;
        CloseOpenBombAction(DemoEventType.BombBeginPlant, tick);

        var pos = e.PlayerPawn?.Origin;
        AddEvent(new DemoEvent
        {
            Type = DemoEventType.BombPlant,
            Tick = tick,
            RoundNumber = _currentRound,
            ActorPlayerId = e.Player is null ? null : (int)e.Player.EntityIndex.Value,
            ActorTeam = TeamSide.Terrorist,
            BombSite = site,
            Position = pos is null ? null : new Vector3(pos.Value.X, pos.Value.Y, pos.Value.Z)
        });
    }

    private void OnBombBeginDefuse(Source1BombBegindefuseEvent e)
    {
        if (_demo is null || !_warmupEnded) return;
        if (e.Player is not null) EnsurePlayer(e.Player);
        var pos = e.PlayerPawn?.Origin;
        var duration = e.Haskit ? 5.0f : 10.0f;
        AddEvent(new DemoEvent
        {
            Type = DemoEventType.BombBeginDefuse,
            Tick = _demo.CurrentDemoTick.Value,
            RoundNumber = _currentRound,
            ActorPlayerId = e.Player is null ? null : (int)e.Player.EntityIndex.Value,
            ActorTeam = TeamSide.CounterTerrorist,
            Position = pos is null ? null : new Vector3(pos.Value.X, pos.Value.Y, pos.Value.Z),
            MaxEffectDuration = duration,
            Notes = e.Haskit ? "kit" : "nokit"
        });
    }

    private void OnBombAbortDefuse(Source1BombAbortdefuseEvent e)
    {
        if (_demo is null || !_warmupEnded) return;
        CloseOpenBombAction(DemoEventType.BombBeginDefuse, _demo.CurrentDemoTick.Value);
        var pos = e.PlayerPawn?.Origin;
        AddEvent(new DemoEvent
        {
            Type = DemoEventType.BombAbortDefuse,
            Tick = _demo.CurrentDemoTick.Value,
            RoundNumber = _currentRound,
            ActorPlayerId = e.Player is null ? null : (int)e.Player.EntityIndex.Value,
            ActorTeam = TeamSide.CounterTerrorist,
            Position = pos is null ? null : new Vector3(pos.Value.X, pos.Value.Y, pos.Value.Z)
        });
    }

    private void OnBombDefused(Source1BombDefusedEvent e)
    {
        if (_demo is null || !_warmupEnded) return;
        if (e.Player is not null) EnsurePlayer(e.Player);
        var tick = _demo.CurrentDemoTick.Value;
        CloseOpenBombAction(DemoEventType.BombBeginDefuse, tick);
        var pos = e.PlayerPawn?.Origin;
        AddEvent(new DemoEvent
        {
            Type = DemoEventType.BombDefuse,
            Tick = tick,
            RoundNumber = _currentRound,
            ActorPlayerId = e.Player is null ? null : (int)e.Player.EntityIndex.Value,
            ActorTeam = TeamSide.CounterTerrorist,
            BombSite = MapBombSite(e.Site),
            Position = pos is null ? null : new Vector3(pos.Value.X, pos.Value.Y, pos.Value.Z)
        });
    }

    private void CloseOpenBombAction(DemoEventType beginType, int tick)
    {
        for (var i = _events.Count - 1; i >= 0; i--)
        {
            var e = _events[i];
            if (e.Type != beginType) continue;
            if (e.EndTick is not null) continue;
            if (e.RoundNumber != _currentRound) break;
            e.EndTick = tick;
            break;
        }
    }

    private void OnBombDropped(Source1BombDroppedEvent e)
    {
        if (_demo is null || !_warmupEnded) return;
        if (e.Player is not null) EnsurePlayer(e.Player);
        var pos = e.PlayerPawn?.Origin;
        AddEvent(new DemoEvent
        {
            Type = DemoEventType.BombDrop,
            Tick = _demo.CurrentDemoTick.Value,
            RoundNumber = _currentRound,
            ActorPlayerId = e.Player is null ? null : (int)e.Player.EntityIndex.Value,
            Position = pos is null ? null : new Vector3(pos.Value.X, pos.Value.Y, pos.Value.Z)
        });
    }

    private void OnBombPickup(Source1BombPickupEvent e)
    {
        if (_demo is null || !_warmupEnded) return;
        var controller = e.PlayerPawn?.OriginalController;
        if (controller is not null) EnsurePlayer(controller);
        var pos = e.PlayerPawn?.Origin;
        AddEvent(new DemoEvent
        {
            Type = DemoEventType.BombPickup,
            Tick = _demo.CurrentDemoTick.Value,
            RoundNumber = _currentRound,
            ActorPlayerId = controller is null ? null : (int)controller.EntityIndex.Value,
            Position = pos is null ? null : new Vector3(pos.Value.X, pos.Value.Y, pos.Value.Z)
        });
    }

    private void OnBombExploded(Source1BombExplodedEvent e)
    {
        if (_demo is null || !_warmupEnded) return;
        AddEvent(new DemoEvent
        {
            Type = DemoEventType.BombExplosion,
            Tick = _demo.CurrentDemoTick.Value,
            RoundNumber = _currentRound,
            BombSite = MapBombSite(e.Site)
        });
    }

    private void CaptureEconomy(RoundData round, bool atFreezeEnd = false)
    {
        if (_demo is null) return;
        var tEquip = 0;
        var ctEquip = 0;

        foreach (var controller in _demo.Players)
        {
            if (controller is null) continue;
            EnsurePlayer(controller);
            var pid = (int)controller.EntityIndex.Value;
            var team = MapTeam(controller.CSTeamNum);
            round.PlayerSides[pid] = team;

            var money = controller.InGameMoneyServices?.Account ?? 0;
            round.PlayerMoney[pid] = money;

            var items = new List<string>();
            var equip = 0;
            if (controller.Pawn is CCSPlayerPawn pawn)
            {
                foreach (var weapon in pawn.Weapons)
                {
                    var name = weapon.EconItem?.Name;
                    if (string.IsNullOrWhiteSpace(name)) continue;
                    items.Add(name);
                }

                foreach (var g in pawn.Grenades)
                {
                    var name = g.EconItem?.Name;
                    if (string.IsNullOrWhiteSpace(name)) continue;
                    items.Add(name);
                }

                // Prefer demo-reported equipment values over cash-on-hand.
                if (atFreezeEnd && pawn.FreezetimeEndEquipmentValue > 0)
                    equip = pawn.FreezetimeEndEquipmentValue;
                else if (pawn.CurrentEquipmentValue > 0)
                    equip = pawn.CurrentEquipmentValue;
                else if (pawn.RoundStartEquipmentValue > 0)
                    equip = pawn.RoundStartEquipmentValue;
            }

            if (equip <= 0)
                equip = money;

            round.PlayerEquipValues[pid] = equip;
            round.PlayerEquipment[pid] = items;

            var utilBag = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            foreach (var item in items)
            {
                var u = MapUtility(item);
                if (u is null) continue;
                var key = u.Value.ToString();
                utilBag[key] = utilBag.GetValueOrDefault(key) + 1;
            }

            if (utilBag.Count > 0)
                round.Utility.AvailableAtStart[pid] = utilBag;
            else
                round.Utility.AvailableAtStart.Remove(pid);

            if (team == TeamSide.Terrorist) tEquip += equip;
            else if (team == TeamSide.CounterTerrorist) ctEquip += equip;
        }

        round.TerroristEquipValue = tEquip;
        round.CounterTerroristEquipValue = ctEquip;
    }

    private void CaptureRemainingUtility(RoundData round)
    {
        if (_demo is null) return;
        foreach (var controller in _demo.Players)
        {
            if (controller?.Pawn is not CCSPlayerPawn pawn) continue;
            var pid = (int)controller.EntityIndex.Value;
            var bag = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            foreach (var g in pawn.Grenades)
            {
                var name = g.EconItem?.Name;
                var u = MapUtility(name);
                if (u is null) continue;
                var key = u.Value.ToString();
                bag[key] = bag.GetValueOrDefault(key) + 1;
            }

            round.Utility.RemainingAtEnd[pid] = bag;
        }
    }

    private void FinalizeActiveRound(int tick)
    {
        if (_activeRound is null) return;
        if (_activeRound.EndTick <= 0)
            _activeRound.EndTick = tick;
        if (!_rounds.Contains(_activeRound))
            _rounds.Add(_activeRound);
        _activeRound = null;
    }

    private void EnsurePlayer(CCSPlayerController controller)
    {
        var id = (int)controller.EntityIndex.Value;
        if (_players.ContainsKey(id))
        {
            _players[id].Name = controller.PlayerName ?? _players[id].Name;
            _players[id].Team = MapTeam(controller.CSTeamNum);
            return;
        }

        _players[id] = new PlayerInfo
        {
            PlayerId = id,
            Name = string.IsNullOrWhiteSpace(controller.PlayerName) ? $"Player {id}" : controller.PlayerName,
            SteamId = controller.SteamID,
            Team = MapTeam(controller.CSTeamNum)
        };
    }

    private void AddEvent(DemoEvent e)
    {
        e.Id = _nextEventId++;
        if (_demo is not null)
        {
            e.Tick = e.Tick == 0 ? _demo.CurrentDemoTick.Value : e.Tick;
            var rate = Math.Max(CsDemoParser.TickRate, 1);
            e.TimeSeconds = e.Tick / (float)rate;
        }

        _events.Add(e);
    }

    public ProcessedMatchData Build(Guid matchId, string fileName, CsDemoParser demo)
    {
        FinalizeActiveRound(demo.CurrentDemoTick.Value);

        var tScore = demo.TeamTerrorist?.Score ?? _rounds.Count(r => r.Winner == TeamSide.Terrorist);
        var ctScore = demo.TeamCounterTerrorist?.Score ?? _rounds.Count(r => r.Winner == TeamSide.CounterTerrorist);

        var recording = DetectRecording(demo, _players.Values);

        return new ProcessedMatchData
        {
            SchemaVersion = ProcessedMatchData.CurrentSchemaVersion,
            MatchId = matchId,
            MapName = demo.FileHeader?.MapName ?? "unknown",
            DemoFileName = fileName,
            MatchDate = null,
            TickRate = Math.Max(CsDemoParser.TickRate, 64),
            SampleRateHz = _sampleRateHz,
            Duration = demo.Elapsed,
            TerroristName = string.IsNullOrWhiteSpace(demo.TeamTerrorist?.ClanTeamname)
                ? (demo.TeamTerrorist?.Teamname ?? "Terrorists")
                : demo.TeamTerrorist!.ClanTeamname,
            CounterTerroristName = string.IsNullOrWhiteSpace(demo.TeamCounterTerrorist?.ClanTeamname)
                ? (demo.TeamCounterTerrorist?.Teamname ?? "Counter-Terrorists")
                : demo.TeamCounterTerrorist!.ClanTeamname,
            TerroristScore = tScore,
            CounterTerroristScore = ctScore,
            RecordingKind = recording.Kind,
            RecordingClientName = recording.ClientName,
            PovPlayerId = recording.PovPlayerId,
            Players = _players.Values.OrderBy(p => p.PlayerId).ToList(),
            Rounds = _rounds.OrderBy(r => r.RoundNumber).ToList(),
            Events = _events.OrderBy(e => e.Tick).ThenBy(e => e.Id).ToList(),
            Annotations = []
        };
    }

    private static (DemoRecordingKind Kind, string? ClientName, int? PovPlayerId) DetectRecording(
        CsDemoParser demo,
        IEnumerable<PlayerInfo> players)
    {
        var clientName = demo.FileHeader?.ClientName;
        if (string.IsNullOrWhiteSpace(clientName))
            clientName = null;

        var isHltv = demo.IsTvRecording;
        try
        {
            if (demo.ServerInfo is { HasIsHltv: true })
                isHltv = demo.ServerInfo.IsHltv;
        }
        catch
        {
            // ServerInfo may be unavailable mid-parse.
        }

        if (isHltv)
            return (DemoRecordingKind.Gotv, clientName, null);

        int? povId = null;
        if (clientName is not null)
        {
            var match = players.FirstOrDefault(p =>
                string.Equals(p.Name, clientName, StringComparison.OrdinalIgnoreCase));
            if (match is not null)
                povId = match.PlayerId;
        }

        // Fallback: PlayerSlot from server info (entity index is typically slot+1).
        if (povId is null)
        {
            try
            {
                if (demo.ServerInfo is { HasPlayerSlot: true, PlayerSlot: >= 0 })
                {
                    var slotId = demo.ServerInfo.PlayerSlot + 1;
                    if (players.Any(p => p.PlayerId == slotId))
                        povId = slotId;
                }
            }
            catch { /* ignore */ }
        }

        return (DemoRecordingKind.Pov, clientName, povId);
    }

    public ProcessedMatchData BuildPartial(Guid matchId, string fileName)
    {
        FinalizeActiveRound(_lastSampleTick > 0 ? _lastSampleTick : 0);
        return new ProcessedMatchData
        {
            SchemaVersion = ProcessedMatchData.CurrentSchemaVersion,
            MatchId = matchId,
            MapName = _demo?.FileHeader?.MapName ?? "unknown",
            DemoFileName = fileName,
            TickRate = Math.Max(CsDemoParser.TickRate, 64),
            SampleRateHz = _sampleRateHz,
            Duration = _demo?.Elapsed ?? TimeSpan.Zero,
            TerroristName = "Terrorists",
            CounterTerroristName = "Counter-Terrorists",
            TerroristScore = _rounds.Count(r => r.Winner == TeamSide.Terrorist),
            CounterTerroristScore = _rounds.Count(r => r.Winner == TeamSide.CounterTerrorist),
            Players = _players.Values.OrderBy(p => p.PlayerId).ToList(),
            Rounds = _rounds.OrderBy(r => r.RoundNumber).ToList(),
            Events = _events.OrderBy(e => e.Tick).ThenBy(e => e.Id).ToList()
        };
    }

    private static TeamSide MapTeam(CSTeamNumber team) => team switch
    {
        CSTeamNumber.Terrorist => TeamSide.Terrorist,
        CSTeamNumber.CounterTerrorist => TeamSide.CounterTerrorist,
        CSTeamNumber.Spectator => TeamSide.Spectator,
        _ => TeamSide.Unknown
    };

    private static TeamSide MapTeamNumber(int winner) => winner switch
    {
        2 => TeamSide.Terrorist,
        3 => TeamSide.CounterTerrorist,
        _ => TeamSide.Unknown
    };

    private static RoundWinReason MapWinReason(int reason)
    {
        // CSRoundEndReason values vary; map common ones defensively.
        return reason switch
        {
            1 => RoundWinReason.TargetSaved,      // TargetBombed reversed naming in some builds
            7 => RoundWinReason.BombExploded,
            8 => RoundWinReason.BombDefused,
            9 => RoundWinReason.Elimination,      // CT win
            10 => RoundWinReason.Elimination,     // T win
            12 => RoundWinReason.TimeExpired,
            13 => RoundWinReason.HostageRescued,
            _ => RoundWinReason.Unknown
        };
    }

    private static BombSite MapBombSite(int site) => site switch
    {
        0 or 65 or (int)'A' => BombSite.A,
        1 or 66 or (int)'B' => BombSite.B,
        _ => site == 0 ? BombSite.A : site == 1 ? BombSite.B : BombSite.Unknown
    };

    private static UtilityType? MapUtility(string? weapon)
    {
        if (string.IsNullOrWhiteSpace(weapon)) return null;
        var w = weapon.ToLowerInvariant();
        if (w.Contains("flash")) return UtilityType.Flashbang;
        if (w.Contains("hegrenade") || w.Contains("he_grenade")) return UtilityType.HeGrenade;
        if (w.Contains("smoke")) return UtilityType.Smoke;
        if (w.Contains("molotov")) return UtilityType.Molotov;
        if (w.Contains("incendiary") || w.Contains("incgrenade")) return UtilityType.Incendiary;
        if (w.Contains("decoy")) return UtilityType.Decoy;
        return null;
    }

    private sealed class ActiveProjectile
    {
        public ActiveProjectile(CBaseCSGrenadeProjectile projectile, DemoEvent throwEvent, int bounceCount)
        {
            Projectile = projectile;
            ThrowEvent = throwEvent;
            LastBounceCount = bounceCount;
        }

        public CBaseCSGrenadeProjectile Projectile { get; }
        public DemoEvent ThrowEvent { get; }
        public int LastBounceCount { get; set; }
    }
}
