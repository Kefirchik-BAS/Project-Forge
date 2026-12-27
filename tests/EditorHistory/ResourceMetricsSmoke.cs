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
        foreach (var source in new[] { HudValueSource.SystemCpu, HudValueSource.SystemMemoryPercent, HudValueSource.SystemMemoryUsedMiB, HudValueSource.NvidiaGpu, HudValueSource.NvidiaVramUsedMiB })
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
        var timing = test with { Texts = [test.Texts[0] with { Binding = new HudBinding { Source = HudValueSource.UpdateTime } }] };
        HudLayout.Validate(timing);
        long stamp = System.Diagnostics.Stopwatch.GetTimestamp(), quarter = System.Diagnostics.Stopwatch.Frequency / 4;
        metrics.Frame(timing, false, frameTimestamp: stamp);
        metrics.RecordWork(2.4, 5.2);
        metrics.Frame(timing, false, frameTimestamp: stamp + quarter);
        metrics.RecordWork(3.6, 6.8);
        metrics.RecordWork(double.NaN, 900);
        metrics.Frame(timing, false, countFrame: false, frameTimestamp: stamp + quarter + quarter / 2);
        metrics.Frame(timing, false, frameTimestamp: stamp + System.Diagnostics.Stopwatch.Frequency / 2 + 1);
        if (metrics.Read(HudValueSource.UpdateTime) != 30 || metrics.Read(HudValueSource.ViewTime) != 60 ||
            metrics.Read(HudValueSource.WorstFrameTime) != 2500 ||
            HudLayout.DisplayText(timing.Texts[0], 30) != "CPU 3.0")
            throw new Exception("Animation frame timing and CPU-side work sample");
        metrics.Frame(timing, true);
        if (metrics.Read(HudValueSource.UpdateTime) is not null || metrics.Read(HudValueSource.WorstFrameTime) is not null)
            throw new Exception("Timing metrics remained after pause");
        var profiler = new PreviewFrameProfiler();
        long t = System.Diagnostics.Stopwatch.GetTimestamp(), interval = System.Diagnostics.Stopwatch.Frequency / 4 + 1;
        profiler.Frame(false,true,t); profiler.Complete(50,50);
        profiler.Frame(false,true,t+interval); profiler.Complete(2,5);
        profiler.Frame(false,false,t+interval+1);
        profiler.Frame(false,true,t+2*interval);
        if (!profiler.Complete(4,7) || profiler.Complete(100,100) ||
            profiler.Snapshot().Single() is not { Frames:2, UpdateMs:3, ViewMs:6 } sample ||
            Math.Abs(sample.Fps-4)>.01 || Math.Abs(sample.WorstMs-250)>.01)
            throw new Exception("Independent profiler timings or double-count");
        var stages=new PreviewViewStages(.1,.2,.3,.4,.5);
        var detailed = new PreviewFrameProfiler();
        detailed.Frame(false,true,t); detailed.Complete(0,0,stages);
        detailed.Frame(false,true,t+interval); detailed.Complete(1,2,stages);
        detailed.Frame(false,true,t+2*interval);
        if(!detailed.Complete(1,2,new PreviewViewStages(double.NaN,0,0,0,0)) ||
            detailed.Snapshot().Single() is not {Frames:2,StageFrames:1,Stages: {} measured} || measured!=stages)
            throw new Exception("Incomplete view stages biased the detail average");
        detailed.Frame(false,true,t+3*interval);detailed.Complete(1,5,stages);
        detailed.Frame(false,true,t+4*interval);
        if(!detailed.Complete(1,5,new(.3,.4,.5,.6,.7)) ||
            detailed.Snapshot()[0] is not {StageFrames:2,Stages: {} average} ||
            Math.Abs(average.SetupMs-.2)>.0001||Math.Abs(average.VisualCommitMs-.6)>.0001)
            throw new Exception("View stage mean or complete frame coverage");
        detailed.Frame(true,false,t+5*interval); detailed.Complete(1,1,stages);
        if(detailed.Snapshot().Count!=2)throw new Exception("View stage history changed on pause");
        profiler.Frame(false,true,t+3*interval);profiler.Complete(6,7);
        profiler.Frame(true,true,t+5*interval);profiler.Complete(99,99);
        profiler.Frame(false,true,t+6*interval);profiler.Complete(99,99);
        profiler.Frame(false,true,t+7*interval);profiler.Complete(double.NaN,1);
        if(profiler.Snapshot().Count!=1)throw new Exception("Profiler pause/invalid partial sample");
        profiler.Clear();
        for(int i=0;i<122;i++)
        {
            long tick=t+i*3*interval;
            profiler.Frame(false,true,tick);profiler.Complete(1,2);
        }
        var profiles=profiler.Snapshot();
        if(profiles.Count!=PreviewFrameProfiler.Capacity||profiles[0].Sequence!=121||profiles[^1].Sequence!=2)
            throw new Exception("Profiler history bounded chronological sampling");
        profiler.Clear();
        if(profiler.Snapshot().Count!=0)throw new Exception("Profiler clear");
        var gpu = NvidiaResourceSampler.Normalize(55, new(8UL * 1048576, 3UL * 1048576, 5UL * 1048576));
        if (gpu is not { Available: true, GpuPercent: 55, VramUsedMiB: 5 } ||
            NvidiaResourceSampler.Normalize(101, new(2, 0, 3)).Available ||
            NvidiaResourceSampler.Normalize(null, new(1, 1, 0)) is not { GpuPercent: null, VramUsedMiB: 0 } ||
            !HudLayout.IsGpuResourceSource(HudValueSource.NvidiaGpu) || !HudLayout.IsDiagnosticSource(HudValueSource.NvidiaVramUsedMiB))
            throw new Exception("GPU resource normalization or binding");
        var driver = NvidiaResourceSampler.Read();
        if (driver.GpuPercent is int utilization && utilization is <0 or >100 ||
            driver.VramUsedMiB is int used && used <0 || !OperatingSystem.IsWindows() && driver.Available)
            throw new Exception("GPU driver counter bounds or unsupported platform");
        using var release = new ManualResetEventSlim();
        int calls = 0;
        var probe = new AsyncGpuResourceSampler(() =>
        {
            int call = Interlocked.Increment(ref calls);
            if (call == 1 && !release.Wait(TimeSpan.FromSeconds(5))) return default;
            return new(true, call == 1 ? 99 : 42, 500);
        });
        if (probe.Poll().GpuPercent is not null) throw new Exception("GPU probe blocked for initial sample");
        probe.Reset(); release.Set();
        var wait = System.Diagnostics.Stopwatch.StartNew();
        NvidiaResourceSampler.Sample reading;
        do
        {
            reading = probe.Poll();
            if (reading.GpuPercent == 99) throw new Exception("GPU stale sample crossed reset");
            if (reading.GpuPercent != 42) Thread.Sleep(20);
        } while (reading.GpuPercent != 42 && wait.Elapsed < TimeSpan.FromSeconds(5));
        if (reading.GpuPercent != 42 || reading.VramUsedMiB != 500) throw new Exception("GPU background sample not published");
        Console.WriteLine("System resource HUD: real OS counters, Linux parsing, delta, layout, pause, optional GPU normalization and background lifecycle PASS");
    }
}
