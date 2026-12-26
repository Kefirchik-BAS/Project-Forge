using System.Net;
using System.Net.Http;
using System.Net.Sockets;
using System.Numerics;
using System.Text;
using System.Text.Json;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using ProjectForge.VisualLogic;

namespace ProjectForge.Editor;

/// <summary>Offline fixture for the local advisor; no actual model, model download or external connection is required.</summary>
internal static class LocalAiSmoke
{
    private const string ModelJson="""{"object":"list","data":[{"id":"D:/Models/qwen.gguf","owned_by":"llamacpp","meta":{"size":4000000000},"architecture":{"output_modalities":["text"]}}]}""";
    private const string AnswerJson="""{"choices":[{"finish_reason":"stop","message":{"role":"assistant","content":"Добавьте освещение.","reasoning_content":"not displayed"}}]}""";

    /// <summary>Fixture contains private path/data canaries, unknown metadata and visible 2D/3D labels.</summary>
    internal static ForgeSceneManifest Fixture()
    {
        var entity=new ForgeSceneEntity{Id=Guid.NewGuid(),Name="Игрок",Components=[
            new ForgeSceneComponent{TypeId="forge.transform2d",Data=new(){["private"]="SECRET_COMPONENT_VALUE"}},
            new ForgeSceneComponent{TypeId="SECRET_UNKNOWN_TYPE",Data=new(){["asset"]="C:/PRIVATE/path.png"}}
        ]};
        var hidden=new ForgeSceneEntity{Id=Guid.NewGuid(),Enabled=false,Name="Выключен"};
        var scene=new ForgeSceneManifest{SceneId=Guid.NewGuid(),Name="Лаборатория",SceneFilePath="C:/SECRET_SCENE_PATH",
            Entities=[entity,hidden],Settings=new(){["unknown.secret"]="SECRET_SETTINGS_VALUE"}};
        return ScenePrimitives3D.Write(scene,[new ScenePrimitive3D(Guid.NewGuid(),"Куб",true,"cube",
            Vector3.Zero,Vector3.Zero,Vector3.One,0x77CCAA)]);
    }

    /// <summary>Verify bounded metadata, privacy exclusions, one direct model, stale identity, response validation and modal behavior.</summary>
    internal static async Task RunAsync(bool realLoopback=true)
    {
        var scene=Fixture();
        VerifyFocus(scene);
        var graph=GraphFixture();
        VerifyGraphContext(scene,graph);
        var context=LocalAiContext.Capture(scene,false);
        var named=LocalAiContext.Capture(scene,true);
        foreach(var value in new[]{context.Json,named.Json})
            if(value.Contains("SECRET",StringComparison.Ordinal)||value.Contains("PRIVATE",StringComparison.Ordinal)||
                Encoding.UTF8.GetByteCount(value)>LocalAiContext.MaxBytes)
                throw new Exception("Advisor context includes unknown data/path or exceeds limit");
        if(context.Json.Contains("Игрок")||context.Json.Contains("Лаборатория")||!named.Json.Contains("Игрок")||!named.Json.Contains("Куб"))
            throw new Exception("Advisor opt-in object labels");
        using(var json=JsonDocument.Parse(context.Json))
        {
            var root=json.RootElement;
            if(root.GetProperty("entities2d").GetInt32()!=2||root.GetProperty("enabled2d").GetInt32()!=1||
                root.GetProperty("objects3d").GetInt32()!=1||root.GetProperty("components2d").GetProperty("other").GetInt32()!=1)
                throw new Exception("Advisor context summary");
        }
        var many=scene with{Entities=Enumerable.Range(0,600).Select(i=>scene.Entities[0] with{
            Id=Guid.NewGuid(),Name=new string('Я',90)+"\n\u202E"+i}).ToArray()};
        var bounded=LocalAiContext.Capture(many,true);
        using(var json=JsonDocument.Parse(bounded.Json))
            if(!json.RootElement.GetProperty("truncated").GetBoolean()||json.RootElement.GetProperty("scanned2d").GetInt32()!=512||
                Encoding.UTF8.GetByteCount(bounded.Json)>LocalAiContext.MaxBytes||bounded.Json.Contains('\u202E'))
                throw new Exception("Advisor context sampling and UTF-8 budget");
        if(scene.Entities[0].Components[0].Data["private"] is not string valueAfter||valueAfter!="SECRET_COMPONENT_VALUE")
            throw new Exception("Advisor mutated source");

        using(var transport=LocalAiClient.CreateTransport())
            if(transport.UseProxy||transport.UseCookies||transport.AllowAutoRedirect||transport.MaxConnectionsPerServer!=1)
                throw new Exception("Advisor transport boundary");

        var handler=new FixtureHandler();
        using(var client=new LocalAiClient(handler))
        {
            var model=await client.DiscoverAsync(8080,CancellationToken.None);
            if(model.DisplayName!="qwen.gguf"||handler.Gets!=1||handler.Posts!=0)throw new Exception("Advisor model discovery");
            var reply=await client.AskAsync(model,"Что улучшить?",named,CancellationToken.None);
            if(reply.Text!="Добавьте освещение."||reply.Truncated||handler.Gets!=2||handler.Posts!=1)
                throw new Exception("Advisor reply or identity revalidation");
            VerifyRequest(handler.LastBody!,named.Json);
            handler.Answer=AnswerJson.Replace("\"stop\"","\"length\"");
            if(!(await client.AskAsync(model,"Ещё?",null,CancellationToken.None)).Truncated)
                throw new Exception("Advisor truncated response");
            using(var body=JsonDocument.Parse(handler.LastBody!))
                if(body.RootElement.GetProperty("messages").GetArrayLength()!=2||handler.LastBody!.Contains("Лаборатория"))
                    throw new Exception("Advisor opted-out context");
            int before=handler.Gets+handler.Posts;
            await Expect(LocalAiFailure.InvalidQuestion,()=>client.AskAsync(model,new string('Я',601),context,CancellationToken.None));
            await Expect(LocalAiFailure.InvalidPort,()=>client.DiscoverAsync(65536,CancellationToken.None));
            if(handler.Gets+handler.Posts!=before)throw new Exception("Advisor invalid input reached transport");
            handler.Models=ModelJson.Replace("llamacpp","library");
            int posts=handler.Posts;
            await Expect(LocalAiFailure.Incompatible,()=>client.AskAsync(model,"Вопрос",context,CancellationToken.None));
            if(handler.Posts!=posts)throw new Exception("Advisor transmitted scene to incompatible server");
            handler.Models=ModelJson.Replace("4000000000","4000000001");
            await Expect(LocalAiFailure.ModelChanged,()=>client.AskAsync(model,"Вопрос",context,CancellationToken.None));
            handler.Models=ModelJson.Replace("\"meta\":","\"status\":{\"value\":\"loaded\"},\"meta\":");
            await Expect(LocalAiFailure.Incompatible,()=>client.DiscoverAsync(8080,CancellationToken.None));
            handler.Models=ModelJson;
            handler.Answer="""{"choices":[{"finish_reason":"tool_calls","message":{"role":"assistant","content":"a","tool_calls":[{"id":"x"}]}}]}""";
            await Expect(LocalAiFailure.ToolOutput,()=>client.AskAsync(model,"Вопрос",context,CancellationToken.None));
            handler.Answer=AnswerJson.Replace("Добавьте освещение.","");
            await Expect(LocalAiFailure.EmptyAnswer,()=>client.AskAsync(model,"Вопрос",context,CancellationToken.None));
            handler.Answer="{broken";
            await Expect(LocalAiFailure.InvalidResponse,()=>client.AskAsync(model,"Вопрос",context,CancellationToken.None));
            handler.Answer=new string('x',LocalAiClient.MaxResponseBytes+1);
            await Expect(LocalAiFailure.Limit,()=>client.AskAsync(model,"Вопрос",context,CancellationToken.None));
            handler.HttpStatus=HttpStatusCode.Redirect;
            await Expect(LocalAiFailure.HttpStatus,()=>client.DiscoverAsync(8080,CancellationToken.None));
            handler.HttpStatus=HttpStatusCode.OK;
            using var cancelled=new CancellationTokenSource();cancelled.Cancel();
            before=handler.Gets+handler.Posts;
            try{await client.DiscoverAsync(8080,cancelled.Token);throw new Exception("Advisor ignored cancellation");}
            catch(OperationCanceledException){}
            if(handler.Gets+handler.Posts!=before)throw new Exception("Cancelled discovery performed I/O");
        }
        await VerifyContextLimitAsync(scene);
        await VerifyEndpointPreferencesAsync(scene);
        await VerifyModalAsync(scene);
        await VerifyGraphModalAsync(scene,graph);
        await VerifyMoveDraftAsync(scene);
        await VerifyPositionApplyAsync(scene);
        await VerifyCreateDraftAsync(scene);
        await VerifyLayoutDraftAsync(scene);
        await VerifyCreate3DDraftAsync(scene);
        await VerifyLayout3DDraftAsync(scene);
        await VerifyMove3DDraftAsync(scene);
        await VerifyOllamaAsync(scene,context);
        if(realLoopback)await VerifyLoopbackAsync();
    }

    /// <summary>Structured llama.cpp context limit and exact byte budget: only trusted numbers, no raw error text or automatic retry.</summary>
    private static async Task VerifyContextLimitAsync(ForgeSceneManifest scene)
    {
        const string known="""{"error":{"code":400,"type":"exceed_context_size_error","message":"PRIVATE CANARY echoed prompt","n_prompt_tokens":8217,"n_ctx":8192}}""";
        var handler=new FixtureHandler{PostHttpStatus=HttpStatusCode.BadRequest,Answer=known};var context=LocalAiContext.Capture(scene,false);
        using(var client=new LocalAiClient(handler))
        {
            var model=await client.DiscoverAsync(8080,CancellationToken.None);int posts=handler.Posts;
            try{await client.AskAsync(model,"Вопрос",context,CancellationToken.None);throw new Exception("Expected context limit");}
            catch(LocalAiException error) when(error.Failure==LocalAiFailure.ContextTooLong)
            {if(error.PromptTokens!=8217||error.ContextTokens!=8192||error.Message.Contains("CANARY")||handler.Posts!=posts+1)throw new Exception("Context limit fields or retry");}
            handler.Answer=known.Replace("8217","-1");
            try{await client.AskAsync(model,"Вопрос",context,CancellationToken.None);throw new Exception("Expected context limit with no counts");}
            catch(LocalAiException error) when(error.Failure==LocalAiFailure.ContextTooLong)
            {if(error.PromptTokens!=0||error.ContextTokens!=0)throw new Exception("Untrusted context counts");}
            foreach(string invalid in new[]{known.Replace("exceed_context_size_error","unknown"),"{bad",new string('x',9000),"[]"})
            {handler.Answer=invalid;await Expect(LocalAiFailure.HttpStatus,()=>client.AskAsync(model,"Вопрос",context,CancellationToken.None));}
            handler.Answer=known;handler.PostHttpStatus=HttpStatusCode.InternalServerError;
            await Expect(LocalAiFailure.HttpStatus,()=>client.AskAsync(model,"Вопрос",context,CancellationToken.None));
        }
        var fixture=new FixtureHandler{PostHttpStatus=HttpStatusCode.BadRequest,Answer=known};
        var window=new LocalAiWindow(scene,new LocalAiClient(fixture));window.Show();await WaitUntil(()=>window.IsVisible,"Context limit modal");
        T Find<T>(string name) where T:Control=>window.GetVisualDescendants().OfType<T>().Single(x=>x.Name==name);
        void Click(string name)=>Find<Button>(name).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        try
        {
            var preview=Find<TextBox>("LocalAiContextPreview");var budget=Find<TextBlock>("LocalAiContextBudget");
            if(budget.Text!=EditorLocalization.Format("LocalAiContextBudget",Encoding.UTF8.GetByteCount(preview.Text!),LocalAiContext.MaxBytes))throw new Exception("Context byte budget is not exact");
            Click("LocalAiConnect");Find<TextBox>("LocalAiQuestion").Text="Вопрос";await WaitUntil(()=>Find<Button>("LocalAiSend").IsEnabled,"Context limit ready");
            Click("LocalAiSend");string expected=EditorLocalization.Format("LocalAiContextTooLongCounts",8217,8192);
            await WaitUntil(()=>Find<TextBlock>("LocalAiStatus").Text==expected,"Context limit numbers displayed");
            if(fixture.Posts!=1||Find<TextBox>("LocalAiAnswer").Text?.Contains("CANARY")==true||expected.Contains("CANARY")||!Find<Button>("LocalAiSend").IsEnabled)
                throw new Exception("Context error exposed body, retried or disconnected");
            Find<CheckBox>("LocalAiContextEnabled").IsChecked=false;
            if(budget.Text!=EditorLocalization.Format("LocalAiContextBudget",0,LocalAiContext.MaxBytes))throw new Exception("Context disabled budget");
            fixture.PostHttpStatus=null;fixture.Answer=AnswerJson;Click("LocalAiSend");
            await WaitUntil(()=>Find<TextBox>("LocalAiAnswer").Text=="Добавьте освещение.","Context shorter manual retry");
            using var retry=JsonDocument.Parse(fixture.LastBody!);
            if(fixture.Posts!=2||retry.RootElement.GetProperty("messages")[1].GetProperty("content").GetString()!="Вопрос")throw new Exception("Context retry leaked scene or extra request");
        }
        finally{window.Close();}
    }

    /// <summary>Only explicit verified endpoint saves persist; reopening or resetting never touches the transport or private context.</summary>
    private static async Task VerifyEndpointPreferencesAsync(ForgeSceneManifest scene)
    {
        var dir=Path.Combine(Path.GetTempPath(),"forge-ai-endpoint-"+Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            string path=Path.Combine(dir,"endpoint.json");
            var store=new LocalAiEndpointPreferenceStore(path);
            var defaultValue=LocalAiEndpointPreferences.Default;
            var ollama=new LocalAiEndpointPreferences(LocalAiProvider.Ollama,11434);
            var alternate=new LocalAiEndpointPreferences(LocalAiProvider.LlamaCpp,18080);
            if(store.Load()!=defaultValue||!store.TrySave(ollama)||store.Load()!=ollama)
                throw new Exception("Local AI endpoint preference round trip");
            using(var doc=JsonDocument.Parse(File.ReadAllBytes(path)))
                if(doc.RootElement.EnumerateObject().Count()!=3||
                    doc.RootElement.GetProperty("provider").GetString()!="ollama"||
                    doc.RootElement.GetProperty("port").GetInt32()!=11434)
                    throw new Exception("Local AI preference includes non-endpoint data");
            if(store.TrySave(new((LocalAiProvider)42,8080))||store.TrySave(new(LocalAiProvider.Ollama,0))||store.Load()!=ollama)
                throw new Exception("Invalid endpoint overwrite");
            foreach(string malformed in new[]{
                "{broken",
                """{"schema":"forge.local-ai.endpoint.v1","provider":"ollama","port":11434,"model":"SECRET"}""",
                """{"schema":"forge.local-ai.endpoint.v1","provider":"ollama","provider":"llama.cpp","port":11434}""",
                """{"schema":"forge.local-ai.endpoint.v1","provider":"remote","port":11434}""",
                """{"schema":"forge.local-ai.endpoint.v1","provider":"ollama","port":65536}""",
                """{"schema":"unknown","provider":"ollama","port":11434}""",
                """{"schema":"forge.local-ai.endpoint.v1","provider":"ollama","port":"11434"}""",
                new string('x',LocalAiEndpointPreferenceStore.MaxBytes+1)})
            {
                File.WriteAllText(path,malformed);
                if(store.Load()!=defaultValue)throw new Exception("Unsafe endpoint accepted");
            }
            if(!store.TrySave(alternate)||new LocalAiEndpointPreferenceStore(dir).TrySave(defaultValue))
                throw new Exception("Endpoint persistence failure handling");

            var handler=new FixtureHandler();
            var window=new LocalAiWindow(scene,new LocalAiClient(handler),endpointPreferences:store);
            window.Show();await WaitUntil(()=>window.IsVisible,"Remembered endpoint window");
            T Find<T>(string name) where T:Control=>window.GetVisualDescendants().OfType<T>().Single(x=>x.Name==name);
            void Click(string name)=>Find<Button>(name).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            try
            {
                if(handler.Gets!=0||handler.Posts!=0||Find<ComboBox>("LocalAiProvider").SelectedIndex!=0||
                    Find<TextBox>("LocalAiPort").Text!="18080"||Find<ComboBox>("LocalAiModels").ItemCount!=0||
                    Find<Button>("LocalAiSend").IsEnabled||Find<Button>("LocalAiRememberEndpoint").IsEnabled||
                    Find<CheckBox>("LocalAiLabels").IsChecked==true||!string.IsNullOrEmpty(Find<TextBox>("LocalAiQuestion").Text))
                    throw new Exception("Remembered endpoint auto-connected or restored private state");
                // The fixture expects port 8080; changing the input alone must not save it.
                Find<TextBox>("LocalAiPort").Text="8080";
                if(store.Load()!=alternate)throw new Exception("Endpoint changed without explicit save");
                Click("LocalAiConnect");
                await WaitUntil(()=>Find<Button>("LocalAiRememberEndpoint").IsEnabled,"Verified endpoint remember button");
                if(store.Load()!=alternate)throw new Exception("Discovery silently wrote endpoint");
                Click("LocalAiRememberEndpoint");
                if(store.Load()!=defaultValue||handler.Gets!=1||handler.Posts!=0)
                    throw new Exception("Explicit endpoint save");
            }
            finally{window.Close();}

            if(!store.TrySave(ollama))throw new Exception("Ollama preference setup");
            var graphHandler=new FixtureHandler();
            window=new LocalAiWindow(scene,new LocalAiClient(graphHandler),graphSnapshot:GraphFixture(),endpointPreferences:store);
            window.Show();await WaitUntil(()=>window.IsVisible,"Remembered graph endpoint window");
            try
            {
                if(graphHandler.Gets!=0||graphHandler.Posts!=0||Find<ComboBox>("LocalAiProvider").SelectedIndex!=1||
                    Find<TextBox>("LocalAiPort").Text!="11434"||Find<ComboBox>("LocalAiModels").ItemCount!=0||
                    Find<Button>("LocalAiRememberEndpoint").IsEnabled||Find<CheckBox>("LocalAiGraphEnabled").IsChecked==true||
                    Find<CheckBox>("LocalAiLabels").IsChecked==true||Find<CheckBox>("LocalAiContextEnabled").IsChecked!=true)
                    throw new Exception("Graph remembered endpoint privacy");
                Click("LocalAiResetEndpoint");
                if(store.Load()!=defaultValue||Find<ComboBox>("LocalAiProvider").SelectedIndex!=0||
                    Find<TextBox>("LocalAiPort").Text!="8080"||graphHandler.Gets!=0||graphHandler.Posts!=0)
                    throw new Exception("Reset endpoint performed network access or left stale identity");
            }
            finally{window.Close();}
        }
        finally{Directory.Delete(dir,true);}
    }

    /// <summary>Focus retains explicit numeric facts even when ordinary samples are trimmed; hidden IDs and private values stay absent.</summary>
    private static void VerifyFocus(ForgeSceneManifest scene)
    {
        var entity=ForgeSceneTransform2D.Write(scene.Entities[0],new(123.4567,-8,45,2,3));
        entity=SceneBox2D.Write(entity,new SceneBox2D(4,6,Layer:3,CollidesWith:5,Dynamic:true));
        var crowded=scene with{Entities=Enumerable.Range(0,40).Select(i=>scene.Entities[1] with{Id=Guid.NewGuid(),Name="Декор "+i}).Append(entity).ToArray()};
        var choices=LocalAiContext.FocusChoices(crowded,entity.Id);
        if(choices[0].Id!=entity.Id||choices[0].Is3D||choices.Length!=42)throw new Exception("Advisor focus choice ordering");
        var focus=LocalAiContext.Capture(crowded,false,choices[0]);
        using(var json=JsonDocument.Parse(focus.Json))
        {
            var root=json.RootElement;var value=root.GetProperty("focus");var transform=value.GetProperty("transform");var box=value.GetProperty("collider");
            if(root.GetProperty("schema").GetString()!="forge.advisor.scene.v2"||value.GetProperty("dimension").GetString()!="2d"||
                transform.GetProperty("x").GetDouble()!=123.457||box.GetProperty("width").GetDouble()!=4||
                box.GetProperty("collides_with").GetInt32()!=5||!box.GetProperty("dynamic").GetBoolean()||
                value.TryGetProperty("label",out _)||focus.Json.Contains(entity.Id.ToString())||focus.Json.Contains("SECRET")||
                focus.Json.Contains("PRIVATE")||focus.Json.Contains("Игрок")||!root.GetProperty("truncated").GetBoolean()||
                Encoding.UTF8.GetByteCount(focus.Json)>LocalAiContext.MaxBytes)
                throw new Exception("Advisor safe 2D focus");
        }
        var focus3d=LocalAiContext.Capture(crowded,true,choices.Single(x=>x.Is3D));
        using(var json=JsonDocument.Parse(focus3d.Json))
        {
            var f=json.RootElement.GetProperty("focus");
            if(f.GetProperty("kind").GetString()!="cube"||f.GetProperty("label").GetString()!="Куб"||
                f.GetProperty("scale")[0].GetDouble()!=1||focus3d.Json.Contains(choices.Single(x=>x.Is3D).Id.ToString()))
                throw new Exception("Advisor safe 3D focus");
        }
        var physical=ScenePrimitives3D.Read(crowded).Single();
        physical=physical with{Body=SceneBody3D.DefaultFor(physical) with{CollisionLayer=7,CollisionMask=4,Sensor=true}};
        var filtered=LocalAiContext.Capture(ScenePrimitives3D.Write(crowded,[physical]),false,choices.Single(x=>x.Is3D));
        using(var json=JsonDocument.Parse(filtered.Json))
        {
            var body=json.RootElement.GetProperty("focus").GetProperty("body");
            if(body.GetProperty("collision_layer").GetUInt32()!=7||body.GetProperty("collision_mask").GetUInt32()!=4||!body.GetProperty("sensor").GetBoolean()||
                filtered.Json.Contains(physical.Id.ToString())||filtered.Json.Contains("SECRET"))
                throw new Exception("Advisor focused 3D collision filter or privacy");
        }
        var missing=choices[0] with{Id=Guid.NewGuid()};
        try{LocalAiContext.Capture(crowded,false,missing);throw new Exception("Advisor silently lost focus");}
        catch(InvalidDataException){}
        var malformed=entity with{Components=[new ForgeSceneComponent{TypeId="forge.transform2d",
            Data=new(){["position_x"]=double.NaN,["position_y"]="SECRET",["rotation_degrees"]=double.PositiveInfinity}}]};
        var invalid=LocalAiContext.Capture(scene with{Entities=[malformed]},false,choices[0]);
        using(var json=JsonDocument.Parse(invalid.Json))
            if(json.RootElement.GetProperty("focus").GetProperty("transform").EnumerateObject().Any()||invalid.Json.Contains("SECRET"))
                throw new Exception("Advisor focus malformed numeric data");
    }

    /// <summary>Real graph draft with secret-bearing fields that must never appear in the model preview.</summary>
    internal static GraphDocument GraphFixture()
    {
        var draft=SceneGraphDraft.Create("SECRET_GRAPH_NAME",[]);
        draft.AddVariable("SECRET_VARIABLE",987654321);
        var graph=draft.Document;
        return graph with{Nodes=graph.Nodes.Select(n=>n.NodeTypeId==GraphNodeTypes.Message?n with
        {Properties=new(){["text"]=JsonSerializer.SerializeToElement("SECRET_MESSAGE C:/PRIVATE/script.cs")}}:n).ToArray(),
            Metadata=JsonSerializer.SerializeToElement(new{secret="SECRET_METADATA"})};
    }

    /// <summary>Verify graph draft privacy, selected ordinal, catalog edges, malformed endpoint handling and truncation.</summary>
    private static void VerifyGraphContext(ForgeSceneManifest scene,GraphDocument graph)
    {
        var selected=graph.Nodes[1].Id;
        var choice=LocalAiContext.FocusChoices(scene,null).Single(x=>x.Is3D);
        var context=LocalAiContext.Capture(scene,true,choice,graph,selected);
        if(context.Json.Contains("SECRET")||context.Json.Contains("PRIVATE")||context.Json.Contains("987654321")||
            context.Json.Contains(graph.GraphId.ToString())||graph.Nodes.Any(n=>context.Json.Contains(n.Id.ToString()))||
            Encoding.UTF8.GetByteCount(context.Json)>LocalAiContext.MaxBytes)
            throw new Exception("Advisor graph exposed private payload or exceeded combined scope");
        using(var json=JsonDocument.Parse(context.Json))
        {
            var root=json.RootElement;var g=root.GetProperty("graph");var sample=g.GetProperty("sample_nodes");var arcs=g.GetProperty("sample_links");
            if(root.GetProperty("schema").GetString()!="forge.advisor.scene.v3"||root.GetProperty("focus").GetProperty("dimension").GetString()!="3d"||
                g.GetProperty("nodes").GetInt32()!=3||g.GetProperty("variables").GetInt32()!=1||g.GetProperty("selected_node").GetInt32()!=2||
                sample[0].GetProperty("n").GetInt32()!=2||sample[0].GetProperty("kind").GetString()!="flow.message"||
                arcs.GetArrayLength()!=2||g.GetProperty("truncated").GetBoolean()||g.GetProperty("unresolved_or_unscanned_links").GetInt32()!=0)
                throw new Exception("Advisor graph catalog topology");
        }
        var invalid=graph with{Nodes=graph.Nodes.Append(graph.Nodes[1]).Append(graph.Nodes[2] with{Id=Guid.NewGuid(),NodeTypeId="SECRET_UNKNOWN_NODE"}).ToArray(),
            Connections=graph.Connections.Append(graph.Connections[0] with{Id=Guid.NewGuid(),FromPortId="SECRET_UNKNOWN_PORT"})
                .Append(graph.Connections[0] with{Id=Guid.NewGuid(),ToNodeId=Guid.NewGuid()}).ToArray()};
        var bad=LocalAiGraphContext.Capture(invalid,selected);
        if(bad.GetRawText().Contains("SECRET")||bad.GetProperty("ambiguous_nodes").GetInt32()!=2||
            bad.GetProperty("unknown_nodes").GetInt32()!=1||bad.GetProperty("unresolved_or_unscanned_links").GetInt32()!=4||
            !bad.GetProperty("selected_omitted").GetBoolean()||bad.GetProperty("sample_links").GetArrayLength()!=0)
            throw new Exception("Advisor malformed graph interpreted as valid flow");
        var many=Enumerable.Range(0,300).Select(i=>graph.Nodes[0] with{Id=Guid.NewGuid()}).ToArray();
        var crowded=graph with{Nodes=many,Connections=Enumerable.Range(0,600).Select(i=>new GraphConnection{
            Id=Guid.NewGuid(),FromNodeId=many[i%300].Id,FromPortId="out",ToNodeId=many[(i+1)%300].Id,ToPortId="in"}).ToArray()};
        var bounded=LocalAiGraphContext.Capture(crowded,many[255].Id);
        if(!bounded.GetProperty("truncated").GetBoolean()||bounded.GetProperty("scanned_nodes").GetInt32()!=256||
            bounded.GetProperty("scanned_connections").GetInt32()!=512||bounded.GetProperty("selected_node").GetInt32()!=256||
            bounded.GetProperty("sample_nodes")[0].GetProperty("n").GetInt32()!=256||
            Encoding.UTF8.GetByteCount(bounded.GetRawText())>LocalAiGraphContext.MaxBytes)
            throw new Exception("Advisor graph sampling/selected-node limit");
        if(!LocalAiGraphContext.Capture(crowded,many[299].Id).GetProperty("selected_omitted").GetBoolean())
            throw new Exception("Advisor graph out-of-budget selected node");
        if(graph.Nodes[1].Properties["text"].GetString()!="SECRET_MESSAGE C:/PRIVATE/script.cs")
            throw new Exception("Advisor graph mutated source");
    }

    /// <summary>Exercise graph opt-in and exact preview through the actual modal using an offline server fixture.</summary>
    private static async Task VerifyGraphModalAsync(ForgeSceneManifest scene,GraphDocument graph)
    {
        var handler=new FixtureHandler();var window=new LocalAiWindow(scene,new LocalAiClient(handler),
            graphSnapshot:graph,selectedGraphNode:graph.Nodes[1].Id);
        window.Show();await WaitUntil(()=>window.IsVisible,"Advisor graph modal");
        T Find<T>(string name) where T:Control=>window.GetVisualDescendants().OfType<T>().Single(x=>x.Name==name);
        void Click(string name)=>Find<Button>(name).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        try
        {
            var toggle=Find<CheckBox>("LocalAiGraphEnabled");var preview=Find<TextBox>("LocalAiContextPreview");
            if(!toggle.IsVisible||toggle.IsChecked==true||preview.Text?.Contains("\"graph\"")==true||handler.Gets!=0||Find<Button>("LocalAiCreate3DDraft").IsVisible||Find<Button>("LocalAiCreate3DVisual").IsVisible||Find<Button>("LocalAiLayout3DDraft").IsVisible)
                throw new Exception("Advisor graph not opt-in");
            toggle.IsChecked=true;
            await WaitUntil(()=>preview.Text?.Contains("\"graph\"")==true,"Graph preview included");
            if(preview.Text!.Contains("SECRET"))throw new Exception("Graph preview disclosed private property");
            string expected=preview.Text;
            Click("LocalAiConnect");
            Find<TextBox>("LocalAiQuestion").Text="Что улучшить?";
            await WaitUntil(()=>Find<Button>("LocalAiSend").IsEnabled,"Graph request ready");
            Click("LocalAiSend");
            await WaitUntil(()=>Find<TextBox>("LocalAiAnswer").Text=="Добавьте освещение.","Graph advisor answer");
            VerifyRequest(handler.LastBody!,expected);
            Find<CheckBox>("LocalAiContextEnabled").IsChecked=false;
            await WaitUntil(()=>!toggle.IsEnabled&&preview.Text==EditorLocalization.Get("LocalAiContextOff"),"Graph context off");
            Click("LocalAiSend");
            await WaitUntil(()=>handler.Posts==2&&Find<Button>("LocalAiSend").IsEnabled,"Graph opted out reply");
            using(var body=JsonDocument.Parse(handler.LastBody!))
                if(body.RootElement.GetProperty("messages")[1].GetProperty("content").GetString()!="Что улучшить?")
                    throw new Exception("Graph data sent despite context opt-out");
        }
        finally{window.Close();}
    }

    /// <summary>Only a complete versioned JSON position can form a preview; no execution or arbitrary target is accepted.</summary>
    private static async Task VerifyMoveDraftAsync(ForgeSceneManifest scene)
    {
        var original=ForgeSceneTransform2D.Write(scene.Entities[0],new(2.5,-4,45,2,3));
        scene=scene with{Entities=[original,scene.Entities[1]]};
        var choice=LocalAiContext.FocusChoices(scene,original.Id)[0];
        var context=LocalAiContext.Capture(scene,false,choice);
        const string valid="""{"schema":"forge.advisor.move2d.v1","x":12.5,"y":-3}""";
        if(!LocalAiMoveDraft.TryParse(new(valid,false),context,out var draft)||draft!=new LocalAiMoveDraft(2.5,-4,12.5,-3))
            throw new Exception("Position draft validation");
        foreach(string invalid in new[]{"null","```json\n"+valid+"\n```",valid+"{}","\u0001"+valid,valid.Replace("12.5","1e999"),
            valid.Replace("12.5","10001"),valid.Replace("12.5","\"12.5\""),valid.Replace("move2d.v1","move2d.v2"),
            valid.Replace("\"x\":12.5,",""),valid.Replace("\"x\":12.5,","\"x\":12.5,\"x\":2,"),
            valid.Replace("\"y\":-3","\"y\":-3,\"target\":\"other\""),new string(' ',513)+valid})
            if(LocalAiMoveDraft.TryParse(new(invalid,false),context,out _))throw new Exception("Position draft accepted malformed output");
        if(LocalAiMoveDraft.TryParse(new(valid,true),context,out _)||LocalAiMoveDraft.TryParse(new(valid,false),null,out _)||
            LocalAiMoveDraft.TryOrigin(LocalAiContext.Capture(scene,false,LocalAiContext.FocusChoices(scene,null).Single(x=>x.Is3D)),out _,out _)||
            LocalAiMoveDraft.TryOrigin(LocalAiContext.Capture(scene,false,choice,GraphFixture()),out _,out _))
            throw new Exception("Position draft invalid scope or completion");
        var handler=new FixtureHandler();
        string Reply(string content)=>JsonSerializer.Serialize(new{choices=new[]{new{finish_reason="stop",message=new{role="assistant",content}}}});
        handler.Answer=Reply(valid);
        var window=new LocalAiWindow(scene,new LocalAiClient(handler),original.Id);
        window.Show();await WaitUntil(()=>window.IsVisible,"Move draft window");
        T Find<T>(string name) where T:Control=>window.GetVisualDescendants().OfType<T>().Single(x=>x.Name==name);
        void Click(string name)=>Find<Button>(name).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        try
        {
            var move=Find<Button>("LocalAiMoveDraft");var focus=Find<ComboBox>("LocalAiFocus");
            var answer=Find<TextBox>("LocalAiAnswer");var status=Find<TextBlock>("LocalAiStatus");
            Click("LocalAiConnect");Find<TextBox>("LocalAiQuestion").Text="Перемести объект в абсолютную позицию X 12.5, Y -3";
            await WaitUntil(()=>Find<Button>("LocalAiSend").IsEnabled,"Ordinary question ready");
            if(move.IsEnabled)throw new Exception("Position draft enabled without a focus");
            focus.SelectedIndex=1;await WaitUntil(()=>move.IsEnabled,"Draft ready");
            string preview=Find<TextBox>("LocalAiContextPreview").Text!;
            Click("LocalAiMoveDraft");await WaitUntil(()=>status.Text==EditorLocalization.Get("LocalAiMoveDraftReady"),"Draft preview ready");
            if(answer.Text!=EditorLocalization.Format("LocalAiMoveDraftPreview",2.5,-4d,12.5,-3d)||
                ForgeSceneTransform2D.Read(scene.Entities[0])!=new ForgeTransform2D(2.5,-4,45,2,3))
                throw new Exception("Position draft changed the scene or displayed wrong values");
            using(var body=JsonDocument.Parse(handler.LastBody!))
            {
                var messages=body.RootElement.GetProperty("messages");
                if(messages[0].GetProperty("content").GetString()!=LocalAiMoveDraft.SystemPrompt||
                    !messages[1].GetProperty("content").GetString()!.Contains(preview,StringComparison.Ordinal)||
                    body.RootElement.TryGetProperty("tools",out _))throw new Exception("Position draft prompt scope");
            }
            focus.SelectedIndex=0;await WaitUntil(()=>!move.IsEnabled&&string.IsNullOrEmpty(answer.Text),"Stale draft cleared");
            focus.SelectedIndex=1;handler.Answer=Reply("\u0001"+valid);
            Click("LocalAiMoveDraft");await WaitUntil(()=>status.Text==EditorLocalization.Get("LocalAiMoveDraftInvalid"),"Bad draft rejected");
            if(!string.IsNullOrEmpty(answer.Text))throw new Exception("Invalid draft displayed as a proposal");
            Find<CheckBox>("LocalAiContextEnabled").IsChecked=false;
            await WaitUntil(()=>!move.IsEnabled,"Draft disabled without context");
        }
        finally{window.Close();}
        var ollama=new OllamaFixture{Answer=JsonSerializer.Serialize(new{model="qwen3.5:9b",done=true,done_reason="stop",message=new{role="assistant",content=valid}})};
        using var native=new LocalAiClient(ollama);
        var models=await native.DiscoverModelsAsync(LocalAiProvider.Ollama,11434,CancellationToken.None);
        var nativeReply=await native.AskAsync(models.Single(x=>x.Id=="qwen3.5:9b"),"Позиция 12.5, -3",context,CancellationToken.None,LocalAiRequestKind.Move2D);
        if(!LocalAiMoveDraft.TryParse(nativeReply,context,out var nativeDraft)||nativeDraft!=draft)
            throw new Exception("Ollama position draft");
        using var request=JsonDocument.Parse(ollama.LastBody!);
        if(request.RootElement.GetProperty("messages")[0].GetProperty("content").GetString()!=LocalAiMoveDraft.SystemPrompt||
            request.RootElement.TryGetProperty("tools",out _))throw new Exception("Ollama draft prompt scope");
        int before=ollama.Chats;
        await Expect(LocalAiFailure.InvalidQuestion,()=>native.AskAsync(models[1],"Вопрос",null,CancellationToken.None,LocalAiRequestKind.Move2D));
        if(ollama.Chats!=before)throw new Exception("Draft transmitted without focus");
    }

    /// <summary>Host-bound proposal preserves every unrelated value; only explicit click can invoke the one-shot callback.</summary>
    private static async Task VerifyPositionApplyAsync(ForgeSceneManifest scene)
    {
        var original=ForgeSceneTransform2D.Write(scene.Entities[0],new(2.56789,-4,45,2,3));
        var component=original.Components.Single(c=>c.TypeId=="forge.transform2d");
        component.Data["extension"]="preserve";
        scene=scene with{Entities=[original,scene.Entities[1]]};
        var choice=LocalAiContext.FocusChoices(scene,original.Id)[0];
        var draft=new LocalAiMoveDraft(2.568,-4,12.5,-3);
        var proposal=LocalAiPositionProposal.Create(scene,choice,draft)??throw new Exception("Position host binding");
        var empty=new HashSet<Guid>();var protectedSet=new HashSet<Guid>{original.Id};
        if(proposal.BeforeX!=2.56789||proposal.TargetId!=original.Id||proposal.TryPlan(scene,protectedSet,empty,out _)||
            proposal.TryPlan(scene,empty,protectedSet,out _)||proposal.TryPlan(scene with{Name="new snapshot"},empty,empty,out _)||
            LocalAiPositionProposal.Create(scene with{Entities=[original,original]},choice,draft) is not null||
            LocalAiPositionProposal.Create(scene,choice,draft with{X=double.NaN}) is not null)
            throw new Exception("Position proposal scope or protection");
        component.Data["position_x"]=2.5678;
        if(proposal.TryPlan(scene,empty,empty,out _))throw new Exception("Position proposal accepted changed exact coordinate");
        component.Data["position_x"]=2.56789;
        if(!proposal.TryPlan(scene,empty,empty,out var plan)||ForgeSceneTransform2D.Read(plan.Entities[0])!=new ForgeTransform2D(12.5,-3,45,2,3)||
            !ReferenceEquals(plan.Entities[1],scene.Entities[1])||!ReferenceEquals(plan.Entities[0].Components[0],original.Components[0])||
            (plan.Entities[0].Components.Single(c=>c.TypeId=="forge.transform2d").Data["extension"] as string)!="preserve"||
            ForgeSceneTransform2D.Read(original).PositionX!=2.56789||proposal.TryPlan(plan,empty,empty,out _))
            throw new Exception("Position plan changed unrelated state or allowed replay");
        const string valid="""{"schema":"forge.advisor.move2d.v1","x":12.5,"y":-3}""";
        var handler=new FixtureHandler{Answer=JsonSerializer.Serialize(new{choices=new[]{new{finish_reason="stop",message=new{role="assistant",content=valid}}}})};
        int applies=0;ForgeSceneManifest current=scene;
        var window=new LocalAiWindow(scene,new LocalAiClient(handler),original.Id,applyPosition:p=>
        { applies++;if(!p.TryPlan(current,empty,empty,out var result))return false;current=result;return true; });
        window.Show();await WaitUntil(()=>window.IsVisible,"Apply position window");
        T Find<T>(string name) where T:Control=>window.GetVisualDescendants().OfType<T>().Single(x=>x.Name==name);
        void Click(string name)=>Find<Button>(name).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        try
        {
            var apply=Find<Button>("LocalAiApplyPosition");
            if(!apply.IsVisible||apply.IsEnabled)throw new Exception("Apply before preview");
            Click("LocalAiConnect");Find<ComboBox>("LocalAiFocus").SelectedIndex=1;Find<TextBox>("LocalAiQuestion").Text="Позиция 12.5, -3";
            await WaitUntil(()=>Find<Button>("LocalAiMoveDraft").IsEnabled,"Create position preview");
            Click("LocalAiMoveDraft");await WaitUntil(()=>apply.IsEnabled,"Explicit Apply enabled");
            if(applies!=0||!ReferenceEquals(current,scene)||Find<TextBox>("LocalAiAnswer").Text!=EditorLocalization.Format("LocalAiApplyPositionPreview",2.56789,-4d,12.5,-3d))
                throw new Exception("Apply happened before confirmation or preview inaccurate");
            Click("LocalAiApplyPosition");await WaitUntil(()=>!window.IsVisible,"Apply closed modal");
            if(applies!=1||ForgeSceneTransform2D.Read(current.Entities[0]).PositionX!=12.5)throw new Exception("Explicit single apply");
        }
        finally{window.Close();}
    }

    /// <summary>Strict single-object schema, host binding, empty/solid/trigger presets, actual modal and both local providers.</summary>
    private static async Task VerifyCreateDraftAsync(ForgeSceneManifest scene)
    {
        var context=LocalAiContext.Capture(scene,false);
        const string valid="""{"schema":"forge.advisor.create2d.v1","name":"Новая зона","kind":"trigger","x":12.5,"y":-3,"width":64,"height":32}""";
        if(!LocalAiCreateDraft.TryParse(new(valid,false),context,out var draft)||draft!=new LocalAiCreateDraft("Новая зона",LocalAiObjectKind.Trigger,12.5,-3,64,32))
            throw new Exception("Create draft parsing");
        foreach(string invalid in new[]{"null","```json\n"+valid+"\n```",valid+"{}","\u0001"+valid,
            valid.Replace("create2d.v1","create2d.v2"),valid.Replace("Новая зона","../other"),valid.Replace("Новая зона","Новая зона "),
            valid.Replace("Новая зона","Новая\\nзона"),valid.Replace("Новая зона","Зона\\u202e"),valid.Replace("Новая зона",new string('А',41)),
            valid.Replace("trigger","dynamic"),valid.Replace("trigger","empty"),valid.Replace("12.5","1e999"),valid.Replace("12.5","10001"),
            valid.Replace("64","513"),valid.Replace(",\"height\":32",""),valid.Replace("\"width\":64","\"width\":64,\"width\":32"),
            valid.Replace("\"x\":12.5","\"x\":12.5,\"asset\":\"C:/other.png\""),new string(' ',513)+valid})
            if(LocalAiCreateDraft.TryParse(new(invalid,false),context,out _))throw new Exception("Create accepted malformed or untrusted fields");
        if(LocalAiCreateDraft.TryParse(new(valid,true),context,out _)||LocalAiCreateDraft.TryParse(new(valid,false),null,out _)||
            LocalAiCreateDraft.ValidContext(LocalAiContext.Capture(scene,false,graph:GraphFixture()))||
            LocalAiCreateDraft.ValidContext(LocalAiContext.Capture(scene with{Entities=Enumerable.Repeat(scene.Entities[0],2048).ToArray()},false)))
            throw new Exception("Create draft context limit");
        var proposal=LocalAiCreateProposal.Create(scene,draft)??throw new Exception("Create host binding");
        if(LocalAiCreateProposal.Create(scene,draft with{Name=scene.Entities[0].Name}) is not null||
            LocalAiCreateProposal.Create(scene with{Entities=[scene.Entities[0],scene.Entities[0]]},draft) is not null||
            LocalAiCreateProposal.Create(scene,draft with{Kind=(LocalAiObjectKind)99}) is not null||
            proposal.TryPlan(scene with{Name="another snapshot"},out _,out _))throw new Exception("Create host conflict or invalid scope");
        if(!proposal.TryPlan(scene,out var plan,out var id)||id==Guid.Empty||scene.Entities.Any(e=>e.Id==id)||
            plan.Entities.Length!=scene.Entities.Length+1||!ReferenceEquals(plan.Entities[0],scene.Entities[0])||
            plan.Entities[^1] is not { ParentId:null,Enabled:true } created||created.Id!=id||created.Name!=draft.Name||
            ForgeSceneTransform2D.Read(created)!=new ForgeTransform2D(12.5,-3,0,1,1)||
            SceneBox2D.Read(created) is not {IsTrigger:true,Dynamic:false,Width:64,Height:32,TriggerAction:0}||
            created.Components.Length!=2||proposal.TryPlan(plan,out _,out _))throw new Exception("Create zone plan or replay");
        var solid=LocalAiCreateProposal.Create(scene,draft with{Kind=LocalAiObjectKind.Solid})!;
        if(!solid.TryPlan(scene,out var solidPlan,out _)||SceneBox2D.Read(solidPlan.Entities[^1]) is not {IsTrigger:false,Dynamic:false})
            throw new Exception("Create static collider");
        const string empty="""{"schema":"forge.advisor.create2d.v1","name":"Пустой","kind":"empty","x":0,"y":0}""";
        if(!LocalAiCreateDraft.TryParse(new(empty,false),context,out var emptyDraft)||
            !LocalAiCreateProposal.Create(scene,emptyDraft)!.TryPlan(scene,out var emptyPlan,out _)||emptyPlan.Entities[^1].Components.Length!=1)
            throw new Exception("Create empty object");
        var handler=new FixtureHandler{Answer=JsonSerializer.Serialize(new{choices=new[]{new{finish_reason="stop",message=new{role="assistant",content=valid}}}})};
        int applies=0;ForgeSceneManifest current=scene;
        var window=new LocalAiWindow(scene,new LocalAiClient(handler),applyCreate:p=>
        {applies++;if(!p.TryPlan(current,out var result,out _))return false;current=result;return true;});
        window.Show();await WaitUntil(()=>window.IsVisible,"Create object window");
        T Find<T>(string name) where T:Control=>window.GetVisualDescendants().OfType<T>().Single(x=>x.Name==name);
        void Click(string name)=>Find<Button>(name).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        try
        {
            var apply=Find<Button>("LocalAiApplyPosition");var create=Find<Button>("LocalAiCreateDraft");
            if(!create.IsVisible||apply.IsEnabled)throw new Exception("Create UI initial state");
            Click("LocalAiConnect");Find<TextBox>("LocalAiQuestion").Text="Создай новую зону 64 на 32";
            await WaitUntil(()=>create.IsEnabled,"Create draft ready without focus");
            Click("LocalAiCreateDraft");await WaitUntil(()=>apply.IsEnabled,"Create explicit confirmation ready");
            if(applies!=0||!ReferenceEquals(current,scene)||!Find<TextBox>("LocalAiAnswer").Text!.Contains("Новая зона")||
                (apply.Content as string)!=EditorLocalization.Get("LocalAiApplyCreate"))throw new Exception("Creation before confirmation or wrong preview");
            using(var body=JsonDocument.Parse(handler.LastBody!))
            {
                var root=body.RootElement;
                if(root.GetProperty("messages")[0].GetProperty("content").GetString()!=LocalAiCreateDraft.SystemPrompt||root.TryGetProperty("tools",out _))
                    throw new Exception("Create draft request contract");
            }
            var include=Find<CheckBox>("LocalAiContextEnabled");include.IsChecked=false;
            await WaitUntil(()=>!create.IsEnabled&&!apply.IsEnabled&&string.IsNullOrEmpty(Find<TextBox>("LocalAiAnswer").Text),"Create stale preview cleared");
            include.IsChecked=true;await WaitUntil(()=>create.IsEnabled,"Create after context restored");
            Click("LocalAiCreateDraft");await WaitUntil(()=>apply.IsEnabled,"Create preview again");
            Click("LocalAiApplyPosition");await WaitUntil(()=>!window.IsVisible,"Create confirmation closed window");
            if(applies!=1||current.Entities.Length!=scene.Entities.Length+1||scene.Entities.Any(e=>e.Name==draft.Name))throw new Exception("Create callback changed source or replayed");
        }
        finally{window.Close();}
        var ollama=new OllamaFixture{Answer=JsonSerializer.Serialize(new{model="qwen3.5:9b",done=true,done_reason="stop",message=new{role="assistant",content=valid}})};
        using var native=new LocalAiClient(ollama);
        var models=await native.DiscoverModelsAsync(LocalAiProvider.Ollama,11434,CancellationToken.None);
        var model=models.Single(x=>x.Id=="qwen3.5:9b");
        var reply=await native.AskAsync(model,"Создай зону",context,CancellationToken.None,LocalAiRequestKind.Create2D);
        if(!LocalAiCreateDraft.TryParse(reply,context,out var nativeDraft)||nativeDraft!=draft)throw new Exception("Ollama create draft");
        using var request=JsonDocument.Parse(ollama.LastBody!);
        if(request.RootElement.GetProperty("messages")[0].GetProperty("content").GetString()!=LocalAiCreateDraft.SystemPrompt||
            request.RootElement.TryGetProperty("tools",out _))throw new Exception("Ollama create request scope");
        int before=ollama.Chats;
        await Expect(LocalAiFailure.InvalidQuestion,()=>native.AskAsync(model,"Создай зону",null,CancellationToken.None,LocalAiRequestKind.Create2D));
        if(ollama.Chats!=before)throw new Exception("Create transmitted without context");
    }

    /// <summary>Bounded group proposal shares strict object validation and only applies the whole batch after explicit confirmation.</summary>
    private static async Task VerifyLayoutDraftAsync(ForgeSceneManifest scene)
    {
        var context=LocalAiContext.Capture(scene,false);
        const string valid="""{"schema":"forge.advisor.layout2d.v1","objects":[{"name":"Стена","kind":"solid","x":0,"y":0,"width":128,"height":16},{"name":"Зона","kind":"trigger","x":0,"y":64,"width":64,"height":32}]}""";
        if(!LocalAiLayoutDraft.TryParse(new(valid,false),context,out var draft)||draft is null||draft.Objects.Count!=2||draft.Objects[0].Kind!=LocalAiObjectKind.Solid||draft.Objects[1].Kind!=LocalAiObjectKind.Trigger)
            throw new Exception("Layout draft parsing");
        var projection=new LocalAiLayoutProjection(draft);
        var wall=projection.Bounds(draft.Objects[0]);var zone=projection.Bounds(draft.Objects[1]);
        if(wall.Width/wall.Height!=8||Math.Abs(zone.Width/zone.Height-2)>1e-8||
            Math.Abs((zone.Center.Y-wall.Center.Y)/projection.Scale-64)>1e-8||
            Math.Abs(wall.Center.X-zone.Center.X)>1e-8)
            throw new Exception("Layout diagram distorted sizes or axes");
        const string far="""{"schema":"forge.advisor.layout2d.v1","objects":[{"name":"A","kind":"empty","x":-10000,"y":10000},{"name":"B","kind":"solid","x":10000,"y":-10000,"width":512,"height":512}]}""";
        if(!LocalAiLayoutDraft.TryParse(new(far,false),context,out var distant)||distant is null)
            throw new Exception("Layout distant fixture");
        var fitted=new LocalAiLayoutProjection(distant);
        foreach(var value in distant.Objects)
        {
            var b=fitted.Bounds(value);
            if(!double.IsFinite(fitted.Scale)||fitted.Scale<=0||b.Left<LocalAiLayoutProjection.Padding-1e-8||b.Top<LocalAiLayoutProjection.Padding-1e-8||
                b.Right>LocalAiLayoutProjection.Width-LocalAiLayoutProjection.Padding+1e-8||b.Bottom>LocalAiLayoutProjection.Height-LocalAiLayoutProjection.Padding+1e-8)
                throw new Exception("Layout diagram clipped a distant collider");
        }
        string JsonFor(int n)=>JsonSerializer.Serialize(new{schema=LocalAiLayoutDraft.Schema,objects=Enumerable.Range(0,n).Select(i=>new{name="Объект "+i,kind="empty",x=i,y=0})});
        foreach(string invalid in new[]{"null",valid+"{}","```json\n"+valid+"\n```",valid.Replace("layout2d.v1","layout2d.v2"),
            valid.Replace("Зона","стена"),valid.Replace("Зона","../other"),valid.Replace("128","513"),valid.Replace("\"kind\":\"trigger\"","\"kind\":\"trigger\",\"schema\":\"forge.advisor.create2d.v1\""),
            valid.Replace("\"objects\":[","\"objects\":[],\"objects\":["),valid.Replace("\"x\":0","\"x\":0,\"id\":\"other\""),JsonFor(1),JsonFor(7),new string(' ',2049)+valid})
            if(LocalAiLayoutDraft.TryParse(new(invalid,false),context,out _))throw new Exception("Layout allowed malformed group or partial acceptance");
        if(!LocalAiLayoutDraft.TryParse(new(JsonFor(6),false),context,out _)||LocalAiLayoutDraft.TryParse(new(valid,true),context,out _)||
            LocalAiLayoutDraft.TryParse(new(valid,false),null,out _)||LocalAiLayoutDraft.ValidContext(LocalAiContext.Capture(scene,false,graph:GraphFixture()))||
            LocalAiLayoutDraft.ValidContext(LocalAiContext.Capture(scene with{Entities=Enumerable.Repeat(scene.Entities[0],2047).ToArray()},false))||
            LocalAiLayoutDraft.TryParse(new(JsonFor(6),false),LocalAiContext.Capture(scene with{Entities=Enumerable.Repeat(scene.Entities[0],2044).ToArray()},false),out _))
            throw new Exception("Layout capacity or context");
        var proposal=LocalAiLayoutProposal.Create(scene,draft)??throw new Exception("Layout host binding");
        var conflict=scene with{Entities=scene.Entities.Append(new ForgeSceneEntity{Id=Guid.NewGuid(),Name="зона"}).ToArray()};
        if(LocalAiLayoutProposal.Create(conflict,draft) is not null||proposal.TryPlan(conflict,out _,out _)||
            proposal.TryPlan(scene with{Name="changed"},out _,out _))throw new Exception("Layout accepted stale or conflicting scene");
        if(!proposal.TryPlan(scene,out var plan,out var ids)||ids.Length!=2||ids[0]==ids[1]||plan.Entities.Length!=scene.Entities.Length+2||
            SceneBox2D.Read(plan.Entities[^2]) is not {IsTrigger:false,Dynamic:false,Width:128,Height:16}||
            SceneBox2D.Read(plan.Entities[^1]) is not {IsTrigger:true,Dynamic:false,TriggerAction:0}||
            plan.Entities[^1].Id!=ids[1]||!ReferenceEquals(plan.Entities[0],scene.Entities[0])||proposal.TryPlan(plan,out _,out _))
            throw new Exception("Layout atomic plan or replay");
        var handler=new FixtureHandler{Answer=JsonSerializer.Serialize(new{choices=new[]{new{finish_reason="stop",message=new{role="assistant",content=valid}}}})};
        int applies=0;ForgeSceneManifest current=scene;
        var window=new LocalAiWindow(scene,new LocalAiClient(handler),applyLayout:p=>
        {applies++;if(!p.TryPlan(current,out var result,out _))return false;current=result;return true;});
        window.Show();await WaitUntil(()=>window.IsVisible,"Layout window");
        T Find<T>(string name) where T:Control=>window.GetVisualDescendants().OfType<T>().Single(x=>x.Name==name);
        void Click(string name)=>Find<Button>(name).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        try
        {
            var apply=Find<Button>("LocalAiApplyPosition");var layout=Find<Button>("LocalAiLayoutDraft");
            var map=Find<Button>("LocalAiLayoutMap");
            if(!layout.IsVisible||apply.IsEnabled||map.IsVisible)throw new Exception("Layout initial state");
            Click("LocalAiConnect");Find<TextBox>("LocalAiQuestion").Text="Создай стену и зону";
            await WaitUntil(()=>layout.IsEnabled,"Layout ready");
            Click("LocalAiLayoutDraft");await WaitUntil(()=>apply.IsEnabled,"Layout confirmation ready");
            string preview=Find<TextBox>("LocalAiAnswer").Text!;
            if(applies!=0||!ReferenceEquals(current,scene)||!preview.Contains("Стена")||!preview.Contains("Зона")||
                (apply.Content as string)!=EditorLocalization.Get("LocalAiApplyLayout"))throw new Exception("Layout preview or premature apply");
            using(var body=JsonDocument.Parse(handler.LastBody!))
            {
                var root=body.RootElement;
                if(root.GetProperty("messages")[0].GetProperty("content").GetString()!=LocalAiLayoutDraft.SystemPrompt||
                    root.GetProperty("max_tokens").GetInt32()!=LocalAiLayoutDraft.MaxAnswerTokens||root.TryGetProperty("tools",out _))throw new Exception("Layout request scope");
            }
            if(!map.IsVisible||!map.IsEnabled)throw new Exception("Layout map unavailable for checked draft");
            int requests=handler.Gets+handler.Posts;
            Click("LocalAiLayoutMap");
            await WaitUntil(()=>window.OwnedWindows.OfType<LocalAiLayoutPreviewWindow>().Any(),"Layout diagram opened");
            var diagram=window.OwnedWindows.OfType<LocalAiLayoutPreviewWindow>().Single();
            try
            {
                var canvas=diagram.GetVisualDescendants().OfType<Canvas>().Single(x=>x.Name=="LocalAiLayoutCanvas");
                var shapes=canvas.Children.OfType<Border>().ToArray();
                var legend=diagram.GetVisualDescendants().OfType<TextBlock>().Where(x=>x.Name?.StartsWith("LocalAiLayoutLegend")==true).ToArray();
                if(shapes.Length!=4||legend.Length!=2||!legend[0].Text!.Contains("Стена")||!legend[1].Text!.Contains("Зона")||
                    Math.Abs(shapes[0].Width-wall.Width)>1e-8||handler.Gets+handler.Posts!=requests||applies!=0||!ReferenceEquals(current,scene))
                    throw new Exception("Layout diagram data or unexpected side effect");
            }
            finally{diagram.Close();}
            var include=Find<CheckBox>("LocalAiContextEnabled");include.IsChecked=false;
            await WaitUntil(()=>!layout.IsEnabled&&!apply.IsEnabled&&!map.IsVisible&&string.IsNullOrEmpty(Find<TextBox>("LocalAiAnswer").Text),"Layout obsolete preview cleared");
            include.IsChecked=true;await WaitUntil(()=>layout.IsEnabled,"Layout restored");
            Click("LocalAiLayoutDraft");await WaitUntil(()=>apply.IsEnabled,"Layout preview again");
            Click("LocalAiApplyPosition");await WaitUntil(()=>!window.IsVisible,"Layout confirmed");
            if(applies!=1||current.Entities.Length!=scene.Entities.Length+2)throw new Exception("Layout callback did not apply exactly one group");
        }
        finally{window.Close();}
        var ollama=new OllamaFixture{Answer=JsonSerializer.Serialize(new{model="qwen3.5:9b",done=true,done_reason="stop",message=new{role="assistant",content=valid}})};
        using var native=new LocalAiClient(ollama);
        var model=(await native.DiscoverModelsAsync(LocalAiProvider.Ollama,11434,CancellationToken.None)).Single(x=>x.Id=="qwen3.5:9b");
        var reply=await native.AskAsync(model,"Создай планировку",context,CancellationToken.None,LocalAiRequestKind.Layout2D);
        if(!LocalAiLayoutDraft.TryParse(reply,context,out var result)||result is null||!result.Objects.SequenceEqual(draft.Objects))throw new Exception("Ollama layout draft");
        using var request=JsonDocument.Parse(ollama.LastBody!);
        if(request.RootElement.GetProperty("messages")[0].GetProperty("content").GetString()!=LocalAiLayoutDraft.SystemPrompt||
            request.RootElement.GetProperty("options").GetProperty("num_predict").GetInt32()!=LocalAiLayoutDraft.MaxAnswerTokens||request.RootElement.TryGetProperty("tools",out _))
            throw new Exception("Ollama layout request scope");
        int before=ollama.Chats;
        await Expect(LocalAiFailure.InvalidQuestion,()=>native.AskAsync(model,"Создай планировку",null,CancellationToken.None,LocalAiRequestKind.Layout2D));
        if(ollama.Chats!=before)throw new Exception("Layout transmitted without context");
    }

    /// <summary>Both local API fixed modes and a real modal confirm exactly one validated visual primitive; no context means no request.</summary>
    private static async Task VerifyCreate3DDraftAsync(ForgeSceneManifest scene)
    {
        var draft=LocalAiCreate3DSmoke.Verify(scene);
        string valid=LocalAiCreate3DSmoke.ValidReply;
        var handler=new FixtureHandler{Answer=JsonSerializer.Serialize(new{choices=new[]{new{finish_reason="stop",message=new{role="assistant",content=valid}}}})};
        int applies=0;ForgeSceneManifest current=scene;
        var window=new LocalAiWindow(scene,new LocalAiClient(handler),applyCreate3D:p=>
        {applies++;if(!p.TryPlan(current,out var result,out _))return false;current=result;return true;});
        window.Show();await WaitUntil(()=>window.IsVisible,"3D draft modal");
        T Find<T>(string name) where T:Control=>window.GetVisualDescendants().OfType<T>().Single(x=>x.Name==name);
        void Click(string name)=>Find<Button>(name).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        try
        {
            var create=Find<Button>("LocalAiCreate3DDraft");var apply=Find<Button>("LocalAiApplyPosition");
            var visual=Find<Button>("LocalAiCreate3DVisual");
            if(!create.IsVisible||create.IsEnabled||apply.IsEnabled||visual.IsVisible||handler.Gets+handler.Posts!=0)throw new Exception("3D create initial state");
            Click("LocalAiConnect");Find<TextBox>("LocalAiQuestion").Text="Создай цветной куб";
            await WaitUntil(()=>create.IsEnabled,"3D draft ready");
            Click("LocalAiCreate3DDraft");await WaitUntil(()=>apply.IsEnabled,"3D draft checked");
            string preview=Find<TextBox>("LocalAiAnswer").Text!;
            if(!preview.Contains(draft.Name)||!preview.Contains("#"+draft.Rgb.ToString("X6"))||applies!=0||!ReferenceEquals(current,scene)||
                (apply.Content as string)!=EditorLocalization.Get("LocalAiApplyCreate3D")||Find<Button>("LocalAiLayoutMap").IsVisible)
                throw new Exception("3D create preview or premature apply");
            using(var doc=JsonDocument.Parse(handler.LastBody!))
                if(doc.RootElement.GetProperty("messages")[0].GetProperty("content").GetString()!=LocalAiCreate3DDraft.SystemPrompt||
                    doc.RootElement.TryGetProperty("tools",out _))throw new Exception("3D create model request scope");
            if(!visual.IsVisible||!visual.IsEnabled)throw new Exception("3D visual preview missing");
            int requests=handler.Gets+handler.Posts;Click("LocalAiCreate3DVisual");
            await WaitUntil(()=>window.OwnedWindows.OfType<LocalAiCreate3DPreviewWindow>().Any(),"3D visual preview opened");
            var view=window.OwnedWindows.OfType<LocalAiCreate3DPreviewWindow>().Single();
            try
            {
                var canvas=view.GetVisualDescendants().OfType<Scene3DCanvas>().Single(x=>x.Name=="LocalAi3DCanvas");
                await WaitUntil(()=>canvas.Bounds.Width>0&&canvas.Bounds.Height>0,"3D visual canvas arranged");
                var item=canvas.Items.Single();var mesh=canvas.PreparedMesh;var initialView=canvas.ViewCamera();
                var details=view.GetVisualDescendants().OfType<TextBlock>().Single(x=>x.Name=="LocalAi3DDetails");
                if(item.Position!=draft.Position||item.Scale!=draft.Scale||item.Rgb!=draft.Rgb||item.Kind!=draft.Kind||item.AssetPath is not null||
                    canvas.Assets is not null||mesh is null||mesh.IsEmpty||!details.Text!.Contains("#"+draft.Rgb.ToString("X6"))||
                    canvas.Pick(new Avalonia.Point(canvas.Bounds.Width/2,canvas.Bounds.Height/2))!=item.Id)
                    throw new Exception("3D perspective preview geometry or bounds");
                void ViewClick(string name)=>view.GetVisualDescendants().OfType<Button>().Single(x=>x.Name==name).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                ViewClick("LocalAi3DRight");var turned=canvas.ViewCamera();
                if(turned.EyeX==initialView.EyeX||turned.TargetX!=initialView.TargetX||canvas.Items.Single()!=item||!ReferenceEquals(mesh,canvas.PreparedMesh))
                    throw new Exception("3D orbit modified geometry or failed to turn");
                ViewClick("LocalAi3DLeft");if(canvas.Angle!=30)throw new Exception("3D orbit did not reverse");
                ViewClick("LocalAi3DLeft");ViewClick("LocalAi3DReset");
                if(canvas.Angle!=30||handler.Gets+handler.Posts!=requests||applies!=0||!ReferenceEquals(current,scene))
                    throw new Exception("3D visual preview changed project or called model");
            }
            finally{view.Close();}
            Find<CheckBox>("LocalAiContextEnabled").IsChecked=false;
            await WaitUntil(()=>!create.IsEnabled&&!apply.IsEnabled&&!visual.IsVisible&&string.IsNullOrEmpty(Find<TextBox>("LocalAiAnswer").Text),"3D draft context invalidation");
            Find<CheckBox>("LocalAiContextEnabled").IsChecked=true;await WaitUntil(()=>create.IsEnabled,"3D draft enabled again");
            Click("LocalAiCreate3DDraft");await WaitUntil(()=>apply.IsEnabled,"3D draft again");
            Click("LocalAiApplyPosition");await WaitUntil(()=>!window.IsVisible,"3D draft confirmed");
            if(applies!=1||ScenePrimitives3D.Read(current).Length!=ScenePrimitives3D.Read(scene).Length+1||
                !ReferenceEquals(current.Entities,scene.Entities))throw new Exception("3D create callback changed 2D or failed");
        }
        finally{window.Close();}
        var ollama=new OllamaFixture{Answer=JsonSerializer.Serialize(new{model="qwen3.5:9b",done=true,done_reason="stop",message=new{role="assistant",content=valid}})};
        using var native=new LocalAiClient(ollama);
        var model=(await native.DiscoverModelsAsync(LocalAiProvider.Ollama,11434,CancellationToken.None)).Single(x=>x.Id=="qwen3.5:9b");
        var context=LocalAiContext.Capture(scene,false);
        var reply=await native.AskAsync(model,"Создай куб",context,CancellationToken.None,LocalAiRequestKind.Create3D);
        if(!LocalAiCreate3DDraft.TryParse(reply,context,out var other)||other!=draft)throw new Exception("Ollama 3D draft");
        using var request=JsonDocument.Parse(ollama.LastBody!);
        if(request.RootElement.GetProperty("messages")[0].GetProperty("content").GetString()!=LocalAiCreate3DDraft.SystemPrompt||
            request.RootElement.TryGetProperty("tools",out _))throw new Exception("Ollama 3D request scope");
        int before=ollama.Chats;
        await Expect(LocalAiFailure.InvalidQuestion,()=>native.AskAsync(model,"Создай куб",null,CancellationToken.None,LocalAiRequestKind.Create3D));
        if(ollama.Chats!=before)throw new Exception("3D draft transmitted without context");
    }

    /// <summary>Both local providers, exact XYZ confirmation, rejected physical/hidden/animated targets and no mutation before Apply.</summary>
    private static async Task VerifyMove3DDraftAsync(ForgeSceneManifest scene)
    {
        var old=ScenePrimitives3D.Read(scene)[0] with{Position=new(1.23456f,2,-3),Rotation=new(12,34,56),Scale=new(1,2,3)};
        var neighbor=old with{Id=Guid.NewGuid(),Name="Neighbor"};
        scene=ScenePrimitives3D.Write(scene,[old,neighbor]);
        var choice=LocalAiContext.FocusChoices(scene,null).Single(c=>c.Id==old.Id);
        var context=LocalAiContext.Capture(scene,false,choice);
        const string valid="""{"schema":"forge.advisor.move3d.v1","position":[-4.25,5,6]}""";
        if(!LocalAiMove3DDraft.TryParse(new(valid,false),context,out var draft)||draft.Before!=new Vector3(1.235f,2,-3)||draft.Position!=new Vector3(-4.25f,5,6))
            throw new Exception("3D position draft");
        foreach(string invalid in new[]{"null",valid+"{}",valid.Replace("move3d.v1","move3d.v2"),valid.Replace("-4.25","-100.00001"),
            valid.Replace("-4.25","1e999"),valid.Replace("-4.25","\"4\""),valid.Replace("5,6","5"),valid.Replace("5,6","5,6,7"),
            valid.Replace("\"position\":","\"id\":\"x\",\"position\":"),valid.Replace("\"position\":","\"position\":[1,2,3],\"position\":"),
            new string(' ',513)+valid})
            if(LocalAiMove3DDraft.TryParse(new(invalid,false),context,out _))throw new Exception("Invalid 3D position accepted");
        if(LocalAiMove3DDraft.TryParse(new(valid,true),context,out _)||LocalAiMove3DDraft.TryOrigin(null,out _)||
            LocalAiMove3DDraft.TryOrigin(LocalAiContext.Capture(scene,false,graph:GraphFixture()),out _))
            throw new Exception("3D position context protection");
        foreach(var blocked in new[]{old with{Enabled=false},old with{Body=SceneBody3D.DefaultFor(old)},old with{AngularVelocity=new(0,1,0)},old with{ControlSpeed=1},
            old with{Kind="obj",AssetPath="Assets/Meshes/test.obj"}})
        {
            var protectedScene=ScenePrimitives3D.Write(scene,[blocked]);
            if(LocalAiMove3DProposal.Eligible(protectedScene,choice)||LocalAiMove3DProposal.Create(protectedScene,choice,draft) is not null)
                throw new Exception("Protected 3D primitive accepted");
        }
        var proposal=LocalAiMove3DProposal.Create(scene,choice,draft)??throw new Exception("3D position host proposal");
        if(proposal.Before!=old.Position||proposal.TryPlan(scene with{Name="changed"},new HashSet<Guid>(),new HashSet<Guid>(),out _)||
            proposal.TryPlan(scene,new HashSet<Guid>{old.Id},new HashSet<Guid>(),out _)||
            !proposal.TryPlan(scene,new HashSet<Guid>(),new HashSet<Guid>(),out var moved)||
            !ReferenceEquals(moved.Entities,scene.Entities)||!ScenePrimitives3D.Read(moved).SequenceEqual(new[]{old with{Position=draft.Position},neighbor})||
            proposal.TryPlan(moved,new HashSet<Guid>(),new HashSet<Guid>(),out _))throw new Exception("3D position exact host plan");
        var handler=new FixtureHandler{Answer=JsonSerializer.Serialize(new{choices=new[]{new{finish_reason="stop",message=new{role="assistant",content=valid}}}})};
        int applies=0;ForgeSceneManifest current=scene;
        var window=new LocalAiWindow(scene,new LocalAiClient(handler),applyMove3D:p=>
        {applies++;if(!p.TryPlan(current,new HashSet<Guid>(),new HashSet<Guid>(),out var result))return false;current=result;return true;});
        window.Show();await WaitUntil(()=>window.IsVisible,"Move3D modal");
        T Find<T>(string name) where T:Control=>window.GetVisualDescendants().OfType<T>().Single(x=>x.Name==name);
        void Click(string name)=>Find<Button>(name).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        try
        {
            var move=Find<Button>("LocalAiMoveDraft");var apply=Find<Button>("LocalAiApplyPosition");var focus=Find<ComboBox>("LocalAiFocus");
            Click("LocalAiConnect");Find<TextBox>("LocalAiQuestion").Text="Измени позицию XYZ";
            await WaitUntil(()=>Find<Button>("LocalAiSend").IsEnabled,"Move3D model ready");
            if(move.IsEnabled)throw new Exception("Move without focus");
            focus.SelectedItem=focus.Items.OfType<LocalAiFocusChoice>().Single(x=>x.Id==old.Id);
            await WaitUntil(()=>move.IsEnabled,"Move3D focus ready");
            Click("LocalAiMoveDraft");await WaitUntil(()=>apply.IsEnabled,"Move3D preview ready");
            if((apply.Content as string)!=EditorLocalization.Get("LocalAiApplyMove3D")||!ReferenceEquals(current,scene)||applies!=0||
                Find<TextBox>("LocalAiAnswer").Text!=EditorLocalization.Format("LocalAiMove3DPreview",old.Position.X,old.Position.Y,old.Position.Z,draft.Position.X,draft.Position.Y,draft.Position.Z))
                throw new Exception("Move3D exact preview or premature apply");
            using(var doc=JsonDocument.Parse(handler.LastBody!))
                if(doc.RootElement.GetProperty("messages")[0].GetProperty("content").GetString()!=LocalAiMove3DDraft.SystemPrompt||doc.RootElement.TryGetProperty("tools",out _))
                    throw new Exception("Move3D model scope");
            focus.SelectedIndex=0;await WaitUntil(()=>!move.IsEnabled&&!apply.IsEnabled&&string.IsNullOrEmpty(Find<TextBox>("LocalAiAnswer").Text),"Move3D stale cleared");
            focus.SelectedItem=focus.Items.OfType<LocalAiFocusChoice>().Single(x=>x.Id==old.Id);
            await WaitUntil(()=>move.IsEnabled,"Move3D focus again");
            Click("LocalAiMoveDraft");await WaitUntil(()=>apply.IsEnabled,"Move3D draft again");Click("LocalAiApplyPosition");
            await WaitUntil(()=>!window.IsVisible,"Move3D confirmed");
            if(applies!=1||!ScenePrimitives3D.Read(current).SequenceEqual(ScenePrimitives3D.Read(moved)))throw new Exception("Move3D callback");
        }
        finally{window.Close();}
        var ollama=new OllamaFixture{Answer=JsonSerializer.Serialize(new{model="qwen3.5:9b",done=true,done_reason="stop",message=new{role="assistant",content=valid}})};
        using var native=new LocalAiClient(ollama);
        var model=(await native.DiscoverModelsAsync(LocalAiProvider.Ollama,11434,CancellationToken.None)).Single(x=>x.Id=="qwen3.5:9b");
        var reply=await native.AskAsync(model,"Позиция XYZ",context,CancellationToken.None,LocalAiRequestKind.Move3D);
        if(!LocalAiMove3DDraft.TryParse(reply,context,out var other)||other!=draft)throw new Exception("Ollama move3D");
        int chats=ollama.Chats;
        await Expect(LocalAiFailure.InvalidQuestion,()=>native.AskAsync(model,"Позиция XYZ",null,CancellationToken.None,LocalAiRequestKind.Move3D));
        if(ollama.Chats!=chats)throw new Exception("Move3D request without focus");
    }

    /// <summary>Both fixed API modes, real group preview, and explicit atomic confirmation.</summary>
    private static async Task VerifyLayout3DDraftAsync(ForgeSceneManifest scene)
    {
        var draft=LocalAiCreate3DSmoke.VerifyLayout(scene);string valid=LocalAiCreate3DSmoke.LayoutReply;
        var handler=new FixtureHandler{Answer=JsonSerializer.Serialize(new{choices=new[]{new{finish_reason="stop",message=new{role="assistant",content=valid}}}})};
        int applies=0;ForgeSceneManifest current=scene;
        var window=new LocalAiWindow(scene,new LocalAiClient(handler),applyLayout3D:p=>{applies++;if(!p.TryPlan(current,out var result,out _))return false;current=result;return true;});
        window.Show();await WaitUntil(()=>window.IsVisible,"3D layout window");
        T Find<T>(string name) where T:Control=>window.GetVisualDescendants().OfType<T>().Single(x=>x.Name==name);
        void Click(string name)=>Find<Button>(name).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        try
        {
            var button=Find<Button>("LocalAiLayout3DDraft");var apply=Find<Button>("LocalAiApplyPosition");var visual=Find<Button>("LocalAiCreate3DVisual");
            if(!button.IsVisible||button.IsEnabled||apply.IsEnabled||visual.IsVisible)throw new Exception("3D layout initial state");
            Click("LocalAiConnect");Find<TextBox>("LocalAiQuestion").Text="Создай платформу и колонну";
            await WaitUntil(()=>button.IsEnabled,"3D layout ready");Click("LocalAiLayout3DDraft");await WaitUntil(()=>apply.IsEnabled,"3D layout checked");
            if(!visual.IsEnabled||!visual.IsVisible||Find<Button>("LocalAiLayoutMap").IsVisible||applies!=0||!ReferenceEquals(current,scene)||
                !Find<TextBox>("LocalAiAnswer").Text!.Contains("Колонна")||(apply.Content as string)!=EditorLocalization.Get("LocalAiApplyLayout3D"))throw new Exception("3D layout preview or premature apply");
            using(var doc=JsonDocument.Parse(handler.LastBody!))
                if(doc.RootElement.GetProperty("messages")[0].GetProperty("content").GetString()!=LocalAiLayout3DDraft.SystemPrompt||doc.RootElement.GetProperty("max_tokens").GetInt32()!=LocalAiLayout3DDraft.MaxAnswerTokens||doc.RootElement.TryGetProperty("tools",out _))throw new Exception("3D layout fixed request");
            int requests=handler.Gets+handler.Posts;Click("LocalAiCreate3DVisual");
            await WaitUntil(()=>window.OwnedWindows.OfType<LocalAiCreate3DPreviewWindow>().Any(),"3D group view");
            var view=window.OwnedWindows.OfType<LocalAiCreate3DPreviewWindow>().Single();
            try
            {
                var canvas=view.GetVisualDescendants().OfType<Scene3DCanvas>().Single(x=>x.Name=="LocalAi3DCanvas");
                await WaitUntil(()=>canvas.Bounds.Width>0&&canvas.Bounds.Height>0,"3D group layout arranged");
                var items=canvas.Items;var mesh=canvas.PreparedMesh;var initial=canvas.ViewCamera();
                if(items.Length!=2||mesh is null||mesh.IsEmpty||canvas.Assets is not null||!items.SequenceEqual(draft.Objects.Select((d,j)=>d.Primitive(items[j].Id)))||
                    !view.GetVisualDescendants().OfType<TextBlock>().Single(x=>x.Name=="LocalAi3DDetails").Text!.Contains("Платформа"))throw new Exception("3D group geometry or private resources");
                view.GetVisualDescendants().OfType<Button>().Single(x=>x.Name=="LocalAi3DRight").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                if(canvas.ViewCamera().EyeX==initial.EyeX||!ReferenceEquals(mesh,canvas.PreparedMesh)||applies!=0||handler.Gets+handler.Posts!=requests)throw new Exception("3D group orbit side effect");
            }
            finally{view.Close();}
            var context=Find<CheckBox>("LocalAiContextEnabled");context.IsChecked=false;
            await WaitUntil(()=>!button.IsEnabled&&!apply.IsEnabled&&!visual.IsVisible,"3D group invalidated");
            context.IsChecked=true;await WaitUntil(()=>button.IsEnabled,"3D disposition ready");Click("LocalAiLayout3DDraft");await WaitUntil(()=>apply.IsEnabled,"3D group again");
            Click("LocalAiApplyPosition");await WaitUntil(()=>!window.IsVisible,"3D group confirmed");
            if(applies!=1||ScenePrimitives3D.Read(current).Length!=ScenePrimitives3D.Read(scene).Length+2||!ReferenceEquals(current.Entities,scene.Entities))throw new Exception("3D group callback not atomic");
        }
        finally{window.Close();}
        var ollama=new OllamaFixture{Answer=JsonSerializer.Serialize(new{model="qwen3.5:9b",done=true,done_reason="stop",message=new{role="assistant",content=valid}})};
        using var native=new LocalAiClient(ollama);var model=(await native.DiscoverModelsAsync(LocalAiProvider.Ollama,11434,CancellationToken.None)).Single(x=>x.Id=="qwen3.5:9b");
        var captured=LocalAiContext.Capture(scene,false);var reply=await native.AskAsync(model,"Создай планировку 3D",captured,CancellationToken.None,LocalAiRequestKind.Layout3D);
        if(!LocalAiLayout3DDraft.TryParse(reply,captured,out var other)||other is null||!other.Objects.SequenceEqual(draft.Objects))throw new Exception("Ollama 3D layout");
        using var request=JsonDocument.Parse(ollama.LastBody!);
        if(request.RootElement.GetProperty("messages")[0].GetProperty("content").GetString()!=LocalAiLayout3DDraft.SystemPrompt||request.RootElement.GetProperty("options").GetProperty("num_predict").GetInt32()!=LocalAiLayout3DDraft.MaxAnswerTokens||request.RootElement.TryGetProperty("tools",out _))throw new Exception("Ollama 3D layout scope");
        int before=ollama.Chats;await Expect(LocalAiFailure.InvalidQuestion,()=>native.AskAsync(model,"Создай планировку",null,CancellationToken.None,LocalAiRequestKind.Layout3D));
        if(ollama.Chats!=before)throw new Exception("3D layout transmitted without context");
    }

    /// <summary>Native Ollama fixtures verify that no project data is sent until all local-only proofs pass.</summary>
    private static async Task VerifyOllamaAsync(ForgeSceneManifest scene,LocalAiContext context)
    {
        var handler=new OllamaFixture();
        using(var client=new LocalAiClient(handler))
        {
            handler.Cloud="""{"cloud":{"disabled":false}}""";
            await Expect(LocalAiFailure.CloudEnabled,()=>client.DiscoverModelsAsync(LocalAiProvider.Ollama,11434,CancellationToken.None));
            if(handler.Tags!=0||handler.Chats!=0)throw new Exception("Ollama accessed model service with cloud enabled");
            handler.Cloud="""{"cloud":{"disabled":"true"}}""";
            await Expect(LocalAiFailure.CloudUnverified,()=>client.DiscoverModelsAsync(LocalAiProvider.Ollama,11434,CancellationToken.None));
            handler.CloudStatus=HttpStatusCode.NotFound;
            await Expect(LocalAiFailure.CloudUnverified,()=>client.DiscoverModelsAsync(LocalAiProvider.Ollama,11434,CancellationToken.None));
            handler.CloudStatus=HttpStatusCode.OK;handler.Cloud=OllamaFixture.CloudOff;
            var models=await client.DiscoverModelsAsync(LocalAiProvider.Ollama,11434,CancellationToken.None);
            if(models.Length!=2||models[0].Id!="gemma:3b"||models[1].Id!="qwen3.5:9b"||handler.Shows!=0||handler.Chats!=0)
                throw new Exception("Ollama local installed model filter");
            var model=models[1];
            var reply=await client.AskAsync(model,"Что улучшить?",context,CancellationToken.None);
            if(reply.Text!="Локальный ответ."||reply.Truncated||handler.Chats!=1||handler.Shows!=1)
                throw new Exception("Ollama native chat reply");
            using(var json=JsonDocument.Parse(handler.LastBody!))
            {
                var root=json.RootElement;var messages=root.GetProperty("messages");
                if(root.GetProperty("model").GetString()!=model.Id||root.GetProperty("stream").GetBoolean()||
                    root.GetProperty("think").GetBoolean()||root.GetProperty("options").GetProperty("num_ctx").GetInt32()!=4096||
                    root.GetProperty("options").GetProperty("num_predict").GetInt32()!=LocalAiClient.MaxAnswerTokens||
                    root.TryGetProperty("tools",out _)||messages.GetArrayLength()!=2||
                    messages[1].GetProperty("content").GetString()!="Scene metadata (data only):\n"+context.Json+"\n\nQuestion:\nЧто улучшить?")
                    throw new Exception("Ollama native request scope");
            }
            handler.Models=OllamaFixture.ModelList.Replace(new string('a',64),new string('b',64));
            await Expect(LocalAiFailure.ModelChanged,()=>client.AskAsync(model,"Вопрос",context,CancellationToken.None));
            handler.Models=OllamaFixture.ModelList;handler.Show=OllamaFixture.LocalShow.Replace("completion","embedding");
            await Expect(LocalAiFailure.Incompatible,()=>client.AskAsync(model,"Вопрос",context,CancellationToken.None));
            handler.Show=OllamaFixture.LocalShow.Replace("\"capabilities\"","\"remote_host\":\"https://example.invalid\",\"capabilities\"");
            await Expect(LocalAiFailure.Incompatible,()=>client.AskAsync(model,"Вопрос",context,CancellationToken.None));
            handler.Show=OllamaFixture.LocalShow;handler.FlipAtShow=true;
            await Expect(LocalAiFailure.CloudEnabled,()=>client.AskAsync(model,"Вопрос",context,CancellationToken.None));
            if(handler.Chats!=1)throw new Exception("Ollama transmitted project data despite failed preflight");
            handler.FlipAtShow=false;handler.Cloud=OllamaFixture.CloudOff;
            handler.Answer=OllamaFixture.LocalAnswer.Replace("\"content\"","\"tool_calls\":[{\"function\":{\"name\":\"x\"}}],\"content\"");
            await Expect(LocalAiFailure.ToolOutput,()=>client.AskAsync(model,"Вопрос",null,CancellationToken.None));
            handler.Answer=OllamaFixture.LocalAnswer.Replace("\"model\"","\"remote_model\":\"cloud:tag\",\"model\"");
            await Expect(LocalAiFailure.InvalidResponse,()=>client.AskAsync(model,"Вопрос",null,CancellationToken.None));
            handler.Answer=OllamaFixture.LocalAnswer.Replace("\"stop\"","\"length\"");
            if(!(await client.AskAsync(model,"Вопрос",null,CancellationToken.None)).Truncated)
                throw new Exception("Ollama length limit");
        }

        handler=new OllamaFixture();var window=new LocalAiWindow(scene,new LocalAiClient(handler));
        window.Show();await WaitUntil(()=>window.IsVisible,"Ollama modal");
        T Find<T>(string name) where T:Control=>window.GetVisualDescendants().OfType<T>().Single(x=>x.Name==name);
        void Click(string name)=>Find<Button>(name).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        try
        {
            var provider=Find<ComboBox>("LocalAiProvider");var models=Find<ComboBox>("LocalAiModels");
            var port=Find<TextBox>("LocalAiPort");var send=Find<Button>("LocalAiSend");
            provider.SelectedIndex=1;
            await WaitUntil(()=>port.Text=="11434","Ollama default port");
            if(handler.Statuses!=0)throw new Exception("Provider change performed automatic I/O");
            Click("LocalAiConnect");
            await WaitUntil(()=>models.ItemCount==2&&models.IsEnabled,"Ollama model selection");
            models.SelectedIndex=1;Find<TextBox>("LocalAiQuestion").Text="Что улучшить?";
            await WaitUntil(()=>send.IsEnabled,"Ollama send enabled");
            Click("LocalAiSend");
            await WaitUntil(()=>Find<TextBox>("LocalAiAnswer").Text=="Локальный ответ.","Ollama modal answer");
            using(var json=JsonDocument.Parse(handler.LastBody!))
                if(json.RootElement.GetProperty("model").GetString()!="qwen3.5:9b")throw new Exception("Ollama wrong selected model");
            provider.SelectedIndex=0;
            await WaitUntil(()=>port.Text=="8080"&&!send.IsEnabled&&models.ItemCount==0,"Ollama provider switch clears identities");
        }
        finally{window.Close();}
    }

    /// <summary>Deterministic native Ollama server without network, model loading or downloads.</summary>
    private sealed class OllamaFixture:HttpMessageHandler
    {
        internal const string CloudOff="""{"cloud":{"disabled":true,"source":"env"}}""";
        internal const string LocalShow="""{"details":{"format":"gguf"},"capabilities":["completion","vision"],"modelfile":"PRIVATE_METADATA"}""";
        internal const string LocalAnswer="""{"model":"qwen3.5:9b","done":true,"done_reason":"stop","message":{"role":"assistant","content":"Локальный ответ.","thinking":"PRIVATE_THINKING"}}""";
        private static string Model(string name,string extra="")=>"""{"name":"NAME","model":"NAME","size":5000000000,"digest":"DIGEST","details":{"format":"gguf"}EXTRA}"""
            .Replace("NAME",name).Replace("DIGEST",new string('a',64)).Replace("EXTRA",extra);
        internal static readonly string ModelList="{\"models\":["+string.Join(",",new[]{
            Model("qwen3.5:9b"),Model("gemma:3b"),Model("gpt:cloud"),Model("remote:latest",",\"remote_model\":\"foo\""),
            Model("bad:latest").Replace(new string('a',64),"bad"),Model("host.example/model:latest"),Model("localhost/namespace/model:latest")})+"]}";
        internal string Cloud=CloudOff,Models=ModelList,Show=LocalShow,Answer=LocalAnswer;
        internal int Statuses,Tags,Shows,Chats;internal bool FlipAtShow;
        internal HttpStatusCode CloudStatus=HttpStatusCode.OK;
        internal string? LastBody;

        /// <summary>Allow only exact native read-only preflight endpoints and the explicitly requested chat.</summary>
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,CancellationToken cancellationToken)
        {
            if(request.RequestUri?.Host!="127.0.0.1"||request.RequestUri.Port!=11434||request.RequestUri.Scheme!="http")
                throw new Exception("Ollama non-loopback request");
            var path=request.RequestUri.AbsolutePath;
            if(request.Method==HttpMethod.Get&&request.Content is null)
            {
                if(path=="/api/status"){Statuses++;return Response(Cloud,CloudStatus);}
                if(path=="/api/tags"){Tags++;return Response(Models);}
            }
            if(request.Method==HttpMethod.Post&&request.Content is not null)
            {
                string body=await request.Content.ReadAsStringAsync(cancellationToken);
                if(path=="/api/show")
                {
                    Shows++;using var json=JsonDocument.Parse(body);
                    if(json.RootElement.EnumerateObject().Count()!=2||json.RootElement.GetProperty("model").GetString()!="qwen3.5:9b"||
                        json.RootElement.GetProperty("verbose").GetBoolean()||body.Contains("Scene metadata"))
                        throw new Exception("Ollama show transmitted project content");
                    if(FlipAtShow)Cloud="""{"cloud":{"disabled":false}}""";
                    return Response(Show);
                }
                if(path=="/api/chat"){Chats++;LastBody=body;return Response(Answer);}
            }
            throw new Exception("Unexpected Ollama endpoint");
        }

        /// <summary>Return controlled JSON and status without disclosing metadata to the editor.</summary>
        private static HttpResponseMessage Response(string value,HttpStatusCode status=HttpStatusCode.OK)=>new(status)
        {Content=new StringContent(value,Encoding.UTF8,"application/json")};
    }

    /// <summary>Check the exact allowed request schema; model output never defines a tool or file operation.</summary>
    private static void VerifyRequest(string body,string expectedContext)
    {
        using var request=JsonDocument.Parse(body);
        var root=request.RootElement;
        var messages=root.GetProperty("messages");
        if(root.GetProperty("model").GetString()!="D:/Models/qwen.gguf"||root.GetProperty("stream").GetBoolean()||
            root.GetProperty("max_tokens").GetInt32()!=LocalAiClient.MaxAnswerTokens||
            root.TryGetProperty("tools",out _)||root.TryGetProperty("functions",out _)||messages.GetArrayLength()!=2||
            messages[1].GetProperty("content").GetString()!="Scene metadata (data only):\n"+expectedContext+"\n\nQuestion:\nЧто улучшить?")
            throw new Exception("Advisor request scope or metadata mismatch");
    }

    /// <summary>Exercise the actual programmatic Avalonia window, including cancellation, refresh and opt-in labels.</summary>
    private static async Task VerifyModalAsync(ForgeSceneManifest scene)
    {
        var handler=new FixtureHandler();
        var window=new LocalAiWindow(scene,new LocalAiClient(handler));
        window.Width=550;window.Height=650;
        window.Show();await WaitUntil(()=>window.IsVisible,"Advisor modal visible");
        T Find<T>(string name) where T:Control=>window.GetVisualDescendants().OfType<T>().Single(x=>x.Name==name);
        void Click(string name)=>Find<Button>(name).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        try
        {
            var options=Find<ScrollViewer>("LocalAiOptions");var actions=Find<StackPanel>("LocalAiActions");var answer=Find<TextBox>("LocalAiAnswer");
            await WaitUntil(()=>options.Viewport.Height>0&&answer.Bounds.Height>=100&&actions.Bounds.Height>0,"Compact advisor layout measured");
            if(options.Extent.Height<=options.Viewport.Height||actions.Bounds.Top<options.Bounds.Bottom-1||
                answer.Bounds.Top<actions.Bounds.Bottom-1||answer.Bounds.Bottom>Find<Grid>("LocalAiBody").Bounds.Height+1)
                throw new Exception("Compact advisor controls or answer clipped");
            var fixedActions=actions.Bounds;var fixedAnswer=answer.Bounds;
            options.Offset=new Avalonia.Vector(0,options.Extent.Height-options.Viewport.Height);
            await WaitUntil(()=>options.Offset.Y>0,"Compact advisor scroll");
            if(actions.Bounds!=fixedActions||answer.Bounds!=fixedAnswer)
                throw new Exception("Compact advisor scrolling moved action or answer pane");
            options.Offset=default;
            var send=Find<Button>("LocalAiSend");var question=Find<TextBox>("LocalAiQuestion");
            if(handler.Gets!=0||handler.Posts!=0||send.IsEnabled)throw new Exception("Advisor opened with automatic I/O");
            Click("LocalAiConnect");
            await WaitUntil(()=>Find<TextBlock>("LocalAiModel").Text?.Contains("qwen.gguf")==true,"Advisor model displayed");
            question.Text="Что улучшить?";
            try{await WaitUntil(()=>send.IsEnabled,"Advisor send enabled");}
            catch(Exception error){throw new Exception($"Advisor send enabled: model={Find<TextBlock>("LocalAiModel").Text}; port={Find<TextBox>("LocalAiPort").Text}; question={question.Text}; status={Find<TextBlock>("LocalAiStatus").Text}; context={Find<TextBox>("LocalAiContextPreview").Text}; budget={Find<TextBlock>("LocalAiQuestionBudget").Text}; connect={Find<Button>("LocalAiConnect").IsEnabled}; cancel={Find<Button>("LocalAiCancel").IsEnabled}",error);}
            var focus=Find<ComboBox>("LocalAiFocus");
            var preview=Find<TextBox>("LocalAiContextPreview");
            if(focus.ItemCount!=4||preview.Text?.Contains("\"focus\"")==true)
                throw new Exception("Advisor focus not opt-in");
            focus.SelectedIndex=3;
            await WaitUntil(()=>preview.Text?.Contains("\"dimension\":\"3d\"")==true,"Advisor focused 3D preview");
            Find<CheckBox>("LocalAiContextEnabled").IsChecked=false;
            await WaitUntil(()=>!focus.IsEnabled&&preview.Text==EditorLocalization.Get("LocalAiContextOff"),"Advisor focus context disabled");
            Find<CheckBox>("LocalAiContextEnabled").IsChecked=true;
            Find<CheckBox>("LocalAiLabels").IsChecked=true;
            if(preview.Text is null||!preview.Text.Contains("Игрок"))throw new Exception("Advisor label preview");
            string expected=preview.Text;
            Click("LocalAiSend");
            await WaitUntil(()=>Find<TextBox>("LocalAiAnswer").Text=="Добавьте освещение.","Advisor plain text reply");
            VerifyRequest(handler.LastBody!,expected);
            var prior=handler.Posts;
            handler.BlockPost=true;Click("LocalAiSend");
            await WaitUntil(()=>handler.Posts==prior+1&&Find<Button>("LocalAiCancel").IsEnabled,"Advisor pending request");
            Click("LocalAiCancel");
            await WaitUntil(()=>send.IsEnabled&&Find<TextBlock>("LocalAiStatus").Text==EditorLocalization.Get("LocalAiCancelled"),"Advisor cancellation");
            if(!handler.CancelledPost)throw new Exception("Advisor cancelled UI but not transport");
            handler.BlockPost=false;Find<TextBox>("LocalAiPort").Text="8081";
            await WaitUntil(()=>!send.IsEnabled,"Advisor stale port invalidated");
        }
        finally{window.Close();}
    }

    /// <summary>Exercise real HTTP loopback headers, bounded text payload and discovery through the production transport.</summary>
    private static async Task VerifyLoopbackAsync()
    {
        using var deadline=new CancellationTokenSource(TimeSpan.FromSeconds(15));
        using var listener=new TcpListener(IPAddress.Loopback,0);
        listener.Start();
        int port=((IPEndPoint)listener.LocalEndpoint).Port;
        var server=ServeAsync();
        using var client=new LocalAiClient();
        var model=await client.DiscoverAsync(port,deadline.Token);
        var reply=await client.AskAsync(model,"Что улучшить?",LocalAiContext.Capture(Fixture(),false),deadline.Token);
        await server;
        if(reply.Text!="Добавьте освещение.")throw new Exception("Advisor real loopback response");

        async Task ServeAsync()
        {
            for(int i=0;i<3;i++)
            {
                using var socket=await listener.AcceptTcpClientAsync(deadline.Token);
                await using var stream=socket.GetStream();
                var header=new List<byte>();byte[] one=new byte[1];
                while(header.Count<16384)
                {
                    if(await stream.ReadAsync(one,deadline.Token)!=1)throw new Exception("Truncated local HTTP request");
                    header.Add(one[0]);
                    if(header.Count>=4&&header[^4]==13&&header[^3]==10&&header[^2]==13&&header[^1]==10)break;
                }
                string text=Encoding.ASCII.GetString(header.ToArray());
                string expected=i<2?"GET /v1/models ":"POST /v1/chat/completions ";
                if(!text.StartsWith(expected,StringComparison.Ordinal)||text.Contains("Authorization:",StringComparison.OrdinalIgnoreCase)||
                    text.Contains("Cookie:",StringComparison.OrdinalIgnoreCase)||text.Contains("Proxy-",StringComparison.OrdinalIgnoreCase))
                    throw new Exception("Advisor production HTTP boundary");
                int length=0;
                foreach(string line in text.Split("\r\n"))
                    if(line.StartsWith("Content-Length:",StringComparison.OrdinalIgnoreCase))
                        length=int.Parse(line.Split(':',2)[1],System.Globalization.CultureInfo.InvariantCulture);
                if(length>16384)throw new Exception("Local request unexpectedly large");
                var body=new byte[length];await stream.ReadExactlyAsync(body,deadline.Token);
                if(i==2)
                {
                    using var json=JsonDocument.Parse(body);
                    if(json.RootElement.GetProperty("messages").GetArrayLength()!=2||json.RootElement.TryGetProperty("tools",out _))
                        throw new Exception("Advisor production request schema");
                }
                byte[] response=Encoding.UTF8.GetBytes(i<2?ModelJson:AnswerJson);
                byte[] prefix=Encoding.ASCII.GetBytes($"HTTP/1.1 200 OK\r\nContent-Type: application/json\r\nContent-Length: {response.Length}\r\nConnection: close\r\n\r\n");
                await stream.WriteAsync(prefix,deadline.Token);await stream.WriteAsync(response,deadline.Token);
            }
        }
    }

    /// <summary>Wait for the actual UI state rather than relying on fixed dispatcher delays.</summary>
    private static async Task WaitUntil(Func<bool> ready,string description)
    {
        var watch=System.Diagnostics.Stopwatch.StartNew();
        while(!ready()&&watch.Elapsed<TimeSpan.FromSeconds(5))await Task.Delay(20);
        if(!ready())throw new Exception(description);
    }

    /// <summary>Assert a classified read-only failure without exposing raw service data.</summary>
    private static async Task Expect(LocalAiFailure failure,Func<Task> run)
    {
        try{await run();throw new Exception("Expected advisor failure: "+failure);}
        catch(LocalAiException error) when(error.Failure==failure){}
    }

    /// <summary>Controlled server transport; never connects to a socket and tracks every request.</summary>
    private sealed class FixtureHandler:HttpMessageHandler
    {
        internal string Models=ModelJson,Answer=AnswerJson;
        internal string? LastBody;
        internal int Gets,Posts;
        internal bool BlockPost,CancelledPost;
        internal HttpStatusCode HttpStatus=HttpStatusCode.OK;
        internal HttpStatusCode? PostHttpStatus;
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,CancellationToken cancellationToken)
        {
            if(request.RequestUri?.Host!="127.0.0.1"||request.RequestUri.Scheme!="http")
                throw new Exception("Non-loopback advisor request");
            if(request.Method==HttpMethod.Get&&request.RequestUri.AbsolutePath=="/v1/models")
            {
                Gets++;
                if(request.Content is not null)throw new Exception("Model discovery unexpectedly sent context");
                return Response(Models);
            }
            if(request.Method!=HttpMethod.Post||request.RequestUri.AbsolutePath!="/v1/chat/completions")
                throw new Exception("Unexpected local endpoint");
            Posts++;LastBody=await request.Content!.ReadAsStringAsync(cancellationToken);
            if(BlockPost)
            {
                try{await Task.Delay(Timeout.Infinite,cancellationToken);}
                catch(OperationCanceledException){CancelledPost=true;throw;}
            }
            return Response(Answer,PostHttpStatus);
        }
        private HttpResponseMessage Response(string value,HttpStatusCode? status=null)=>new(status??HttpStatus)
        {Content=new StringContent(value,Encoding.UTF8,"application/json")};
    }
}

public partial class MainWindow
{
    /// <summary>Open the production menu route and run the offline advisor contract through the actual editor UI.</summary>
    private async Task VerifyLocalAiAsync(DirectoryInfo root)
    {
        var project=await _projectService.CreateAsync(root.FullName,"Локальный ИИ");
        var oldProject=_currentProject;var oldScene=_currentScene;
        _currentProject=project;_currentScene=LocalAiSmoke.Fixture();
        try
        {
            OnLocalAiClick(this,new RoutedEventArgs());
            for(int i=0;i<50&&!OwnedWindows.OfType<LocalAiWindow>().Any();i++)await Task.Delay(20);
            var modal=OwnedWindows.OfType<LocalAiWindow>().Single();
            modal.Close();
            // The production graph toolbar receives the unsaved in-memory draft, without saving a graph file.
            var graphWindow=new GraphEditorWindow(project,_currentScene!,null);
            graphWindow.Show();
            try
            {
                var button=graphWindow.GetVisualDescendants().OfType<Button>().Single(x=>x.Name=="GraphLocalAiButton");
                button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                for(int i=0;i<50&&!graphWindow.OwnedWindows.OfType<LocalAiWindow>().Any();i++)await Task.Delay(20);
                var graphModal=graphWindow.OwnedWindows.OfType<LocalAiWindow>().Single();
                var toggle=graphModal.GetVisualDescendants().OfType<CheckBox>().Single(x=>x.Name=="LocalAiGraphEnabled");
                if(!toggle.IsVisible||toggle.IsChecked==true)throw new Exception("Graph toolbar advisor opt-in");
                toggle.IsChecked=true;
                var preview=graphModal.GetVisualDescendants().OfType<TextBox>().Single(x=>x.Name=="LocalAiContextPreview");
                if(preview.Text?.Contains("\"event.start\"")!=true)throw new Exception("Graph toolbar did not capture current draft");
                graphModal.Close();
            }
            finally{graphWindow.Close();}
            if(File.Exists(Path.Combine(Path.GetDirectoryName(project.ProjectFilePath)!,ProjectService.SceneGraphRelative(_currentScene!.SceneId))))
                throw new Exception("Advisor graph toolbar saved a draft");
            await LocalAiSmoke.RunAsync();
            VerifyLocalAiHostApply(project);
        }
        finally{_currentProject=oldProject;_currentScene=oldScene;}
    }

    /// <summary>Exercise the actual trusted MainWindow apply boundary and normal undo/redo on a fresh isolated editor.</summary>
    private static void VerifyLocalAiHostApply(ForgeProjectManifest project)
    {
        var host=new MainWindow();
        var scene=LocalAiSmoke.Fixture();
        var original=ForgeSceneTransform2D.Write(scene.Entities[0],new(2.56789,-4,45,2,3));
        scene=scene with{Entities=[original,scene.Entities[1]]};
        host._currentProject=project;host._currentScene=scene;
        var focus=LocalAiContext.FocusChoices(scene,original.Id)[0];
        var proposal=LocalAiPositionProposal.Create(scene,focus,new(2.568,-4,12.5,-3))!;
        try
        {
            host._fixedObjects.Add(original.Id);
            if(host.ApplyLocalAiPosition(project,proposal)||host._history.CanUndo)throw new Exception("Locked apply recorded history");
            host._fixedObjects.Clear();
            if(!host.ApplyLocalAiPosition(project,proposal)||!host._history.CanUndo||
                ForgeSceneTransform2D.Read(host._currentScene!.Entities[0]).PositionX!=12.5||
                host.ApplyLocalAiPosition(project,proposal))throw new Exception("Trusted position apply/history");
            host.MoveHistory(false);
            if(!ReferenceEquals(host._currentScene,scene)||host._history.CanUndo||!host._history.CanRedo)throw new Exception("Position apply undo");
            host.MoveHistory(true);
            if(ForgeSceneTransform2D.Read(host._currentScene!.Entities[0]).PositionX!=12.5||host._history.CanRedo)
                throw new Exception("Position apply redo");
            var afterPosition=host._currentScene!;
            var create=LocalAiCreateProposal.Create(afterPosition,new("Новый триггер",LocalAiObjectKind.Trigger,3,4,32,64))!;
            if(!host.ApplyLocalAiCreate(project,create)||host._currentScene!.Entities.Length!=afterPosition.Entities.Length+1||
                SceneBox2D.Read(host._currentScene.Entities[^1]) is not {IsTrigger:true,Dynamic:false}||host.ApplyLocalAiCreate(project,create))
                throw new Exception("Trusted creation host or replay");
            var added=host._currentScene.Entities[^1].Id;
            host.MoveHistory(false);
            if(!ReferenceEquals(host._currentScene,afterPosition)||!host._history.CanRedo)throw new Exception("Create Undo");
            host.MoveHistory(true);
            if(host._currentScene!.Entities[^1].Id!=added||host._history.CanRedo)throw new Exception("Create Redo retains identity");
            var afterCreate=host._currentScene!;
            const string layoutJson="""{"schema":"forge.advisor.layout2d.v1","objects":[{"name":"Стена A","kind":"solid","x":0,"y":0,"width":128,"height":16},{"name":"Зона B","kind":"trigger","x":0,"y":64,"width":64,"height":32}]}""";
            if(!LocalAiLayoutDraft.TryParse(new(layoutJson,false),LocalAiContext.Capture(afterCreate,false),out var layoutDraft))throw new Exception("Layout test parse");
            var layout=LocalAiLayoutProposal.Create(afterCreate,layoutDraft!)!;
            if(!host.ApplyLocalAiLayout(project,layout)||host._currentScene!.Entities.Length!=afterCreate.Entities.Length+2||host.ApplyLocalAiLayout(project,layout))
                throw new Exception("Trusted layout apply or replay");
            var layoutIds=host._currentScene.Entities.TakeLast(2).Select(e=>e.Id).ToArray();
            host.MoveHistory(false);
            if(!ReferenceEquals(host._currentScene,afterCreate)||!host._history.CanRedo)throw new Exception("Layout single Undo");
            host.MoveHistory(true);
            if(!host._currentScene!.Entities.TakeLast(2).Select(e=>e.Id).SequenceEqual(layoutIds)||host._history.CanRedo)
                throw new Exception("Layout stable Redo");
            var afterLayout=host._currentScene!;
            var draft3d=LocalAiCreate3DSmoke.Verify(afterLayout);
            var proposal3d=LocalAiCreate3DProposal.Create(afterLayout,draft3d)!;
            if(!host.ApplyLocalAiCreate3D(project,proposal3d)||host.ApplyLocalAiCreate3D(project,proposal3d)||
                !ReferenceEquals(host._currentScene!.Entities,afterLayout.Entities))
                throw new Exception("Trusted 3D insertion host or replay");
            var id3d=ScenePrimitives3D.Read(host._currentScene!)[^1].Id;
            host.MoveHistory(false);
            if(!ReferenceEquals(host._currentScene,afterLayout)||!host._history.CanRedo)throw new Exception("3D create single Undo");
            host.MoveHistory(true);
            if(ScenePrimitives3D.Read(host._currentScene!)[^1].Id!=id3d||host._history.CanRedo)
                throw new Exception("3D create stable Redo");
            var after3D=host._currentScene!;
            var group3D=LocalAiLayout3DProposal.Create(after3D,LocalAiCreate3DSmoke.VerifyLayout(after3D))!;
            if(!host.ApplyLocalAiLayout3D(project,group3D)||host.ApplyLocalAiLayout3D(project,group3D)||!ReferenceEquals(host._currentScene!.Entities,after3D.Entities))
                throw new Exception("Trusted 3D layout host or replay");
            var groupIds=ScenePrimitives3D.Read(host._currentScene!).TakeLast(2).Select(x=>x.Id).ToArray();
            host.MoveHistory(false);
            if(!ReferenceEquals(host._currentScene,after3D)||!host._history.CanRedo)throw new Exception("3D layout single Undo");
            host.MoveHistory(true);
            if(!ScenePrimitives3D.Read(host._currentScene!).TakeLast(2).Select(x=>x.Id).SequenceEqual(groupIds)||host._history.CanRedo)throw new Exception("3D layout stable Redo");
            var afterGroup=host._currentScene!;
            var target=ScenePrimitives3D.Read(afterGroup)[0];
            var move=LocalAiMove3DProposal.Create(afterGroup,LocalAiContext.FocusChoices(afterGroup,null).Single(x=>x.Id==target.Id),new(target.Position,new(3,4,5)))!;
            host._hiddenObjects.Add(target.Id);
            if(host.ApplyLocalAiMove3D(project,move))throw new Exception("Move3D hidden protection");
            host._hiddenObjects.Clear();
            if(!host.ApplyLocalAiMove3D(project,move)||host.ApplyLocalAiMove3D(project,move)||ScenePrimitives3D.Read(host._currentScene!)[0]!=(target with{Position=new(3,4,5)}))
                throw new Exception("Move3D trusted host");
            host.MoveHistory(false);
            if(!ReferenceEquals(host._currentScene,afterGroup)||!host._history.CanRedo)throw new Exception("Move3D single Undo");
            host.MoveHistory(true);
            if(ScenePrimitives3D.Read(host._currentScene!)[0].Position!=new Vector3(3,4,5)||host._history.CanRedo)throw new Exception("Move3D stable Redo");
        }
        finally{host._currentProject=null;host._currentScene=null;host.Close();}
    }
}
