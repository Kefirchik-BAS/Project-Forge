using ProjectForge.Gameplay;

internal static class ParticleSmoke
{
    /// <summary>Portable deterministic fixed-step simulation, rate, gravity, aging, budgets and source isolation.</summary>
    internal static void Run()
    {
        Guid id = Guid.Parse("8480572d-86ac-4a81-ac95-52d53ce61062");
        var settings = new ParticleEmitterSettings(60, 3, 60, 0, 0, 60, 8, 0xFFA000);
        var world = new ParticleSimulation();
        world.Add(id, settings);
        world.Advance(_ => new ParticleOrigin(10, 20, 90));
        var first = world.Capture().Single();
        if (first != new ParticleSnapshot(id, 10, 20, 8, 0xFFA000FF)) throw new Exception("Particle spawn snapshot");
        world.Advance(_ => new ParticleOrigin(30, 40, 0));
        var next = world.Capture();
        if (next.Length != 2 || Math.Abs(next[0].X - 10) > 1e-8 ||
            Math.Abs(next[0].Y - (21 + 1.0 / 60)) > 1e-8 || next[0].Rgba != 0xFFA000AA ||
            next[1].X != 30 || next[1].Y != 40)
            throw new Exception("Particle world-space motion, rotation and gravity");
        world.Advance(_ => null);
        if (world.Count != 2) throw new Exception("Hidden source should age, not delete existing effects");
        world.Advance(_ => null);
        if (world.Count != 1) throw new Exception("Particle lifetime expired early/late");
        world.Advance(_ => null);
        if (world.Count != 0 || world.Capture().Length != 0) throw new Exception("Particle lifetime cleanup");
        world.Advance(_ => new ParticleOrigin(double.NaN, 0, 0));
        if (world.Count != 0) throw new Exception("Nonfinite source accepted");

        var a = new ParticleSimulation();
        var b = new ParticleSimulation();
        var spread = ParticleEmitterSettings.Default with { Rate = 45, LifetimeTicks = 300 };
        a.Add(id, spread); b.Add(id, spread);
        for (int tick = 0; tick < 60; tick++)
        {
            a.Advance(_ => new ParticleOrigin(tick, 0, 0));
            b.Advance(_ => new ParticleOrigin(tick, 0, 0));
        }
        if (a.Count != 45 || !a.Capture().SequenceEqual(b.Capture()) ||
            !a.Capture().SequenceEqual(a.Capture())) throw new Exception("Fractional rate or deterministic snapshot");
        try { a.Add(id, spread); throw new Exception("Duplicate source accepted"); } catch (ArgumentException) { }
        try { a.Add(Guid.NewGuid(), spread with { Rate = 121 }); throw new Exception("Invalid rate accepted"); } catch (ArgumentException) { }

        var cap = new ParticleSimulation();
        for (int i = 0; i < ParticleSimulation.EmitterLimit; i++) cap.Add(Guid.NewGuid(), spread with { Rate = 120 });
        try { cap.Add(Guid.NewGuid(), spread); throw new Exception("Too many sources accepted"); } catch (ArgumentException) { }
        for (int tick = 0; tick < 300; tick++) cap.Advance(_ => new ParticleOrigin(0, 0, 0));
        if (cap.Count != ParticleSimulation.ParticleLimit || cap.Capture().GroupBy(p => p.Emitter)
            .Any(g => g.Count() > ParticleSimulation.PerEmitterLimit)) throw new Exception("Particle budgets exceeded");
        var full = cap.Capture();
        var retained = full.ToArray();
        var scratch = new ParticleSnapshot[ParticleSimulation.ParticleLimit + 1];
        scratch[^1] = first;
        if (cap.CopySnapshotTo(scratch) != full.Length || !scratch.AsSpan(0, full.Length).SequenceEqual(full) || scratch[^1] != first)
            throw new Exception("Caller-owned snapshot order, length or untouched tail");
        var tooSmall = new ParticleSnapshot[] { first };
        try { cap.CopySnapshotTo(tooSmall); throw new Exception("Undersized particle snapshot accepted"); } catch (ArgumentException) { }
        if (tooSmall[0] != first) throw new Exception("Undersized snapshot partially modified destination");
        for (int tick = 0; tick < 300; tick++) cap.Advance(_ => null);
        if (cap.Count != 0 || cap.CopySnapshotTo(scratch) != 0 || !full.SequenceEqual(retained) ||
            !scratch.AsSpan(0, full.Length).SequenceEqual(retained))
            throw new Exception("Full budget drain or previous immutable snapshot changed");
        cap.Advance(_ => new ParticleOrigin(0, 0, 0));
        if (cap.Count != ParticleSimulation.EmitterLimit * 2 || cap.CopySnapshotTo(scratch) != cap.Count ||
            !scratch.AsSpan(0, cap.Count).SequenceEqual(cap.Capture()) || !full.SequenceEqual(retained))
            throw new Exception("Skipped spawns created backlog or caller-owned reuse mutated previous snapshot");
        if (ProjectForge.VisualLogic.GraphNodeTypes.MaxParticleBurst != ParticleSimulation.PerEmitterLimit)
            throw new Exception("Particle graph and simulation burst limits disagree");
        var burst = new ParticleSimulation();
        burst.Add(id, settings with { Rate = 0 });
        burst.Advance(_ => new ParticleOrigin(0, 0, 0));
        if (burst.Count != 0 || !burst.QueueBurst(id, 24) || burst.Count != 0 ||
            burst.QueueBurst(Guid.Empty, 1)) throw new Exception("Burst-only mode or emitter queue");
        burst.Advance(_ => new ParticleOrigin(12, -8, 90));
        if (burst.Count != 24 || burst.Capture().Any(p => p.X != 12 || p.Y != -8 || p.Rgba != 0xFFA000FF))
            throw new Exception("Burst did not sample live source and start at full alpha");
        for (int i = 0; i < 3; i++) burst.Advance(_ => new ParticleOrigin(0, 0, 0));
        if (burst.Count != 0) throw new Exception("One-shot burst repeated or failed to expire");
        if (!burst.QueueBurst(id, 100) || !burst.QueueBurst(id, 100)) throw new Exception("Burst target lost");
        burst.Advance(_ => new ParticleOrigin(0, 0, 0));
        if (burst.Count != ParticleSimulation.PerEmitterLimit) throw new Exception("Burst queue cap");
        burst.QueueBurst(id, 128);
        burst.Advance(_ => new ParticleOrigin(0, 0, 0));
        for (int i = 0; i < 3; i++) burst.Advance(_ => new ParticleOrigin(0, 0, 0));
        if (burst.Count != 0) throw new Exception("Skipped burst was queued again");
        burst.QueueBurst(id, 24);
        burst.Advance(_ => null);
        burst.Advance(_ => new ParticleOrigin(0, 0, 0));
        if (burst.Count != 0) throw new Exception("Hidden source queued a later burst");
        try { burst.QueueBurst(id, 129); throw new Exception("Oversized burst accepted"); } catch (ArgumentOutOfRangeException) { }
        var burstCap = new ParticleSimulation();
        for (int i = 0; i < ParticleSimulation.EmitterLimit; i++)
        {
            var source = Guid.NewGuid();
            burstCap.Add(source, settings with { Rate = 0 });
            burstCap.QueueBurst(source, ParticleSimulation.PerEmitterLimit);
        }
        burstCap.Advance(_ => new ParticleOrigin(0, 0, 0));
        if (burstCap.Count != ParticleSimulation.ParticleLimit) throw new Exception("Global burst budget");
        for (int i = 0; i < 3; i++) burstCap.Advance(_ => new ParticleOrigin(0, 0, 0));
        if (burstCap.Count != 0) throw new Exception("Global skipped burst backlog");
        var evolving = new ParticleSimulation();
        var evolution = settings with { Rate = 0, Size = 2, Rgb = 0xFF0000, EndSize = 10, EndRgb = 0x0000FF };
        evolving.Add(id, evolution);
        evolving.QueueBurst(id, 1);
        evolving.Advance(_ => new ParticleOrigin(0, 0, 0));
        if (evolving.Capture().Single() is not { Size: 2, Rgba: 0xFF0000FF }) throw new Exception("Start appearance");
        evolving.Advance(_ => null);
        if (evolving.Capture().Single() is not { Size: 6, Rgba: 0x800080AA }) throw new Exception("Midlife color/size interpolation");
        evolving.Advance(_ => null);
        if (evolving.Capture().Single() is not { Size: 10, Rgba: 0x0000FF55 }) throw new Exception("Final visible appearance");
        evolving.Advance(_ => null);
        if (evolving.Count != 0) throw new Exception("Evolution altered lifetime");
        var single = new ParticleSimulation();
        single.Add(id, evolution with { LifetimeTicks = 1 });
        single.QueueBurst(id, 1); single.Advance(_ => new ParticleOrigin(0, 0, 0));
        if (single.Capture().Single() is not { Size: 2, Rgba: 0xFF0000FF }) throw new Exception("Single-tick evolution");
        if ((settings with { EndSize = 65 }).IsValid || (settings with { EndRgb = 0x1000000 }).IsValid ||
            (settings with { EndRgb = -2 }).IsValid || (settings with { EndSize = -1 }).IsValid)
            throw new Exception("Invalid end appearance accepted");
        var shaped = new ParticleSimulation();
        shaped.Add(id, evolution with { Shape = ParticleShape.Circle });
        shaped.QueueBurst(id, 1); shaped.Advance(_ => new ParticleOrigin(0, 0, 0));
        if (shaped.Capture().Single().Shape != ParticleShape.Circle ||
            (settings with { Shape = (ParticleShape)3 }).IsValid) throw new Exception("Particle shape contract");
        int Coverage(ParticleShape shape)
        {
            var pixels = ParticleShapeRaster.CreateRgba(shape);
            int n = ParticleShapeRaster.Resolution, coverage = 0, partial = 0;
            if (pixels.Length != n * n * 4) throw new Exception("Particle mask dimensions");
            for (int y = 0; y < n; y++)
            for (int x = 0; x < n; x++)
            {
                int p = (y * n + x) * 4, a = pixels[p + 3];
                if (pixels[p] != 255 || pixels[p + 1] != 255 || pixels[p + 2] != 255 ||
                    pixels[(y * n + (n - 1 - x)) * 4 + 3] != a ||
                    pixels[((n - 1 - y) * n + x) * 4 + 3] != a || pixels[(x * n + y) * 4 + 3] != a)
                    throw new Exception("Particle mask not white/symmetric");
                coverage += a;
                if (a is > 0 and < 255) partial++;
            }
            if (pixels[((n / 2) * n + n / 2) * 4 + 3] != 255 ||
                pixels[3] != (shape == ParticleShape.Square ? 255 : 0) ||
                shape != ParticleShape.Square && partial == 0) throw new Exception("Particle mask center/corner");
            return coverage;
        }
        if (Coverage(ParticleShape.Square) <= Coverage(ParticleShape.Circle) ||
            Coverage(ParticleShape.Circle) <= Coverage(ParticleShape.Diamond)) throw new Exception("Particle silhouette coverage");
        try { ParticleShapeRaster.CreateRgba((ParticleShape)99); throw new Exception("Invalid shape accepted"); } catch (ArgumentOutOfRangeException) { }
        Console.WriteLine("2D particle model: deterministic 60 Hz, source rotation/motion, gravity, fade, fractional rate, bounds, independent lifetime, bursts, appearance evolution and shape masks PASS");
    }
}
