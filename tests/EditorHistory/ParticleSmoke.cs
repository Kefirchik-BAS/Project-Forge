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
        for (int tick = 0; tick < 300; tick++) cap.Advance(_ => null);
        if (cap.Count != 0) throw new Exception("Full budget did not drain");
        cap.Advance(_ => new ParticleOrigin(0, 0, 0));
        if (cap.Count != ParticleSimulation.EmitterLimit * 2) throw new Exception("Skipped spawns created backlog");
        Console.WriteLine("2D particle model: deterministic 60 Hz, source rotation/motion, gravity, fade, fractional rate, bounds and independent lifetime PASS");
    }
}
