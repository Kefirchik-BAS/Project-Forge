using ProjectForge.Editor;
using ProjectForge.GameUI;

internal static class ResourceMetricsSmoke
{
    internal static void Run()
    {
        var before = SystemResourceSampler.ParseLinuxCpu("cpu  100 20 30 500 10 5 5 0 25 3");
        var after = SystemResourceSampler.ParseLinuxCpu("cpu  110 20 40 540 10 5 5 0 30 4");
        if (before is not {Total:670,Idle:510} || after is not {Total:730,Idle:550} ||
            SystemResourceSampler.CpuPercent(before.Value, after.Value)!=33 ||
            SystemResourceSampler.CpuPercent(after.Value,before.Value) is not null ||
            SystemResourceSampler.CpuPercent(new(100,50),new(101,52)) is not null ||
            SystemResourceSampler.ParseLinuxCpu("cpu 10 invalid 30 40 50 60 70 80") is not null)
            throw new Exception("System CPU counter delta or invalid sample");
        var memory=SystemResourceSampler.ParseLinuxMemory(["MemTotal: 10485760 kB","MemFree: 1 kB","MemAvailable: 5242880 kB"]);
        if (memory is not {UsedPercent:50,UsedMiB:5120} ||
            SystemResourceSampler.ParseLinuxMemory(["MemTotal: 1 kB","MemAvailable: 2 kB"]) is not null ||
            SystemResourceSampler.ParseLinuxMemory(["MemTotal: 1 kB","MemFree: 1 kB"]) is not null)
            throw new Exception("Physical memory counters");
        var live=SystemResourceSampler.Read();
        if (live.Cpu is { } cpu && cpu.Idle>cpu.Total ||
            live.Memory is { } ram && (ram.UsedPercent is not (>=0 and <=100) || ram.UsedMiB is not >=0))
            throw new Exception("Live resource counter bounds");
        var test = HudDocument.Empty with { Texts=[new HudText
        {
            Id=Guid.NewGuid(), Text="CPU ", Anchor=HudAnchor.BottomLeft, OffsetX=16, OffsetY=16,
            Width=220, Height=32, FontSize=16, Color="#FFFFFF",
            Binding=new HudBinding{Source=HudValueSource.SystemCpu}
        }]};
        HudLayout.Validate(test);
        if (!HudLayout.IsSystemResourceSource(HudValueSource.SystemCpu) ||
            !HudLayout.IsDiagnosticSource(HudValueSource.SystemMemoryUsedMiB) ||
            HudLayout.IsDiagnosticSource(HudValueSource.Health) || HudLayout.DisplayText(test.Texts[0],null)!="CPU —")
            throw new Exception("System resource HUD binding");
        foreach (var source in new[] { HudValueSource.SystemCpu, HudValueSource.SystemMemoryPercent, HudValueSource.SystemMemoryUsedMiB })
        {
            var resourceDoc = test with { Texts = [test.Texts[0] with { Binding = new HudBinding { Source = source } }] };
            var roundTrip = System.Text.Json.JsonSerializer.Deserialize<HudDocument>(System.Text.Json.JsonSerializer.Serialize(resourceDoc));
            if (roundTrip is null || roundTrip.Texts[0].Binding?.Source != source)
                throw new Exception("System resource HUD binding round-trip");
            HudLayout.Validate(roundTrip);
        }
        var metrics=new PreviewMetrics();
        metrics.Frame(test,false);
        if(metrics.Read(HudValueSource.SystemCpu) is not null)
            throw new Exception("Initial CPU sample has no delta");
        Thread.Sleep(520);
        metrics.Frame(test,false,countFrame:false);
        if (metrics.Read(HudValueSource.Fps) is not null)
            throw new Exception("Auxiliary render counted as preview frame");
        metrics.Frame(test,false);
        if (live.Cpu is not null && metrics.Read(HudValueSource.SystemCpu) is not (>=0 and <=100) ||
            live.Memory is not null && metrics.Read(HudValueSource.SystemMemoryUsedMiB) is not >=0 ||
            metrics.Read(HudValueSource.Cpu) is not null || metrics.Read(HudValueSource.Memory) is not null)
            throw new Exception("Live diagnostic sampling or unnecessary process sample");
        metrics.Frame(test,true);
        if(metrics.Read(HudValueSource.SystemMemoryUsedMiB) is not null||metrics.Read(HudValueSource.Fps) is not null)
            throw new Exception("Paused HUD must clear stale samples");
        Console.WriteLine("System resource HUD: real OS counters, Linux parsing, delta, layout, pause and missing values PASS");
    }
}
