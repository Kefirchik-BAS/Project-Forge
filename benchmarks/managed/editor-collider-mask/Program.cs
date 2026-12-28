using System.Reflection;
using System.Runtime.Loader;
using Avalonia;
using Avalonia.Headless;

if (args.Length is < 1 or > 2 || (args.Length == 2 && args[1] is not ("--parser-only" or "--visibility-only")))
{
    Console.Error.WriteLine("Укажите папку Release-сборки редактора и необязательный --parser-only или --visibility-only; для измерения viewport нужен ForgeEditorTest=true.");
    return 2;
}
string folder = Path.GetFullPath(args[0]);
bool parserOnly = args.Length == 2 && args[1] == "--parser-only";
bool visibilityOnly = args.Length == 2 && args[1] == "--visibility-only";
AssemblyLoadContext.Default.Resolving += (_, name) =>
{
    string path = Path.Combine(folder, name.Name + ".dll");
    return File.Exists(path) ? AssemblyLoadContext.Default.LoadFromAssemblyPath(path) : null;
};
try
{
    var editor = AssemblyLoadContext.Default.LoadFromAssemblyPath(Path.Combine(folder, "ProjectForge.Editor.dll"));
    VerifyMaskAlphabet(editor, measure: !parserOnly && !visibilityOnly);
    if (parserOnly) return 0;
    var app = editor.GetType("ProjectForge.Editor.App") ?? throw new InvalidOperationException("Не найдено приложение.");
    var configure = typeof(AppBuilder).GetMethods().Single(m => m.Name == "Configure" && m.IsGenericMethodDefinition && m.GetParameters().Length == 0);
    var builder = (AppBuilder)configure.MakeGenericMethod(app).Invoke(null, null)!;
    builder.UseSkia().UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false })
        .With(new Avalonia.Media.FontManagerOptions { DefaultFamilyName = OperatingSystem.IsWindows() ? "Segoe UI" : "DejaVu Sans" })
        .SetupWithoutStarting();
    var main = editor.GetType("ProjectForge.Editor.MainWindow") ?? throw new InvalidOperationException("Не найден редактор.");
    var method = main.GetMethod("BenchmarkEditorColliderMaskAsync", BindingFlags.NonPublic | BindingFlags.Static)
        ?? throw new InvalidOperationException("Соберите редактор с ForgeEditorTest=true.");
    // Older measured baselines have no mode parameter; keep their full benchmark reproducible.
    object?[]? arguments = method.GetParameters().Length == 0 ? null : new object[] { visibilityOnly };
    if (visibilityOnly && arguments is null) throw new InvalidOperationException("Для --visibility-only нужна сборка с новым измерителем.");
    var completion = new System.Threading.Tasks.TaskCompletionSource();
    Avalonia.Threading.Dispatcher.UIThread.Post(async () =>
    {
        try { await (Task)method.Invoke(null, arguments)!; completion.SetResult(); }
        catch (Exception error) { completion.SetException(error is TargetInvocationException invocation && invocation.InnerException is { } inner ? inner : error); }
    });
    while (!completion.Task.IsCompleted)
    {
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        Thread.Sleep(1);
    }
    completion.Task.GetAwaiter().GetResult();
    return 0;
}
catch (TargetInvocationException error)
{
    Console.Error.WriteLine(error.InnerException);
    return 1;
}
catch (Exception error)
{
    Console.Error.WriteLine(error);
    return 1;
}

/// <summary>Проверяет действительный parser обоих представлений маски, без запуска дополнительного UI smoke.</summary>
static void VerifyMaskAlphabet(Assembly editor, bool measure)
{
    var entityType = editor.GetType("ProjectForge.Editor.ForgeSceneEntity")!;
    var read = editor.GetType("ProjectForge.Editor.SceneBox2D")!.GetMethod("Read", BindingFlags.Static | BindingFlags.NonPublic)!;
    foreach (int side in new[] {16,32,64,128})
    {
        int length = side*side, schema = side == 32 ? 1 : 3;
        foreach (bool json in new[] {false,true})
        {
            void Check(string mask, bool valid)
            {
                var data = new Dictionary<string,object?> { ["width"] = 64, ["height"] = 64, ["mask"] = mask };
                if (schema == 3)
                {
                    data["offset_x"]=0; data["offset_y"]=0; data["layer"]=1; data["collides_with"]=255;
                }
                var entity = System.Text.Json.JsonSerializer.Deserialize(System.Text.Json.JsonSerializer.Serialize(new
                {
                    Id=Guid.NewGuid(),Name="Mask",Enabled=true,
                    Components=new[]{new {TypeId="forge.collider2d.box",SchemaVersion=schema,Data=data}}
                }),entityType)!;
                if (!json)
                {
                    var components=(Array)entityType.GetProperty("Components")!.GetValue(entity)!;
                    var component=components.GetValue(0)!;
                    ((Dictionary<string,object?>)component.GetType().GetProperty("Data")!.GetValue(component)!)["mask"]=mask;
                }
                try
                {
                    if (read.Invoke(null,new[]{entity}) is null || !valid) throw new Exception("Mask alphabet acceptance mismatch.");
                }
                catch (TargetInvocationException e) when (e.InnerException is InvalidDataException && !valid) { }
                if (!valid && mask.All(ch => ch == '0'))
                {
                    var validate = editor.GetType("ProjectForge.Editor.ProjectService")!.GetMethod("ValidateSceneEntities",
                        BindingFlags.Static | BindingFlags.NonPublic)!;
                    var entities = Array.CreateInstance(entityType, 1);
                    entities.SetValue(entity, 0);
                    try { validate.Invoke(null, new object[] { entities }); throw new Exception("Invalid mask entered scene admission."); }
                    catch (TargetInvocationException e) when (e.InnerException is InvalidDataException) { }
                }
            }
            string good=new string('0',length-1)+"1";
            Check(good,true); Check(new string('1',length),true); Check(new string('0',length),false);
            foreach(char invalid in new[]{'2',' ','\0','１','é'})
            foreach(int i in new[]{0,length/2,length-1})
            {
                var mask=good.ToCharArray(); mask[i]=invalid;
                Check(new string(mask),false);
            }
        }
    }
    Console.WriteLine("Actual SceneBox2D.Read UTF-16 alphabet, occupancy, authored/JSON acceptance and scene admission PASS.");
    if (!measure) return;
    // Isolate actual production Read, including reflection/JSON decoding, from the full viewport.
    // The setup and JIT warm-up are outside each timed interval and identical across variants.
    string longMask = new string('0', 16383) + "1";
    foreach (bool json in new[] { false, true })
    {
        var data = new Dictionary<string,object?> { ["width"]=64, ["height"]=64, ["mask"]=longMask,
            ["offset_x"]=0, ["offset_y"]=0, ["layer"]=1, ["collides_with"]=255 };
        var e = System.Text.Json.JsonSerializer.Deserialize(System.Text.Json.JsonSerializer.Serialize(new
        {
            Id=new Guid(1,0,0,new byte[8]),Name="Mask",Enabled=true,
            Components=new[]{new {TypeId="forge.collider2d.box",SchemaVersion=3,Data=data}}
        }),entityType)!;
        if(!json)
        {
            var c=((Array)entityType.GetProperty("Components")!.GetValue(e)!).GetValue(0)!;
            ((Dictionary<string,object?>)c.GetType().GetProperty("Data")!.GetValue(c)!)["mask"]=longMask;
        }
        object[] args = [e];
        for(int i=0;i<2000;i++) _=read.Invoke(null,args);
        for(int trial=0;trial<3;trial++)
        {
            const int iterations=2048;
            int decoded=0;
            long bytes=GC.GetAllocatedBytesForCurrentThread(), start=System.Diagnostics.Stopwatch.GetTimestamp();
            for(int i=0;i<iterations;i++) if(read.Invoke(null,args) is not null) decoded++;
            double elapsed=System.Diagnostics.Stopwatch.GetElapsedTime(start).TotalMilliseconds;
            long allocated=GC.GetAllocatedBytesForCurrentThread()-bytes;
            if(decoded!=iterations)throw new Exception("Production Read lost valid mask.");
            Console.WriteLine(FormattableString.Invariant($"Read128 loaded={json} trial={trial}: {elapsed:F3}ms/{allocated}B/{decoded} valid"));
        }
    }

}
