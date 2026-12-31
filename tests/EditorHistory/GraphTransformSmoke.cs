using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using ProjectForge.VisualLogic;

namespace ProjectForge.Editor;

public partial class MainWindow
{
    /// <summary>Edit absolute transforms in the real graph inspector and verify the live native pose and scene isolation.</summary>
    private async Task VerifyGraphTransformAsync(ForgeProjectManifest project, ForgeSceneManifest originalScene)
    {
        var scene = await _projectService.CreateSceneAsync(project, "Граф позы");
        var pose = new ForgeTransform2D(15, 25, 30, 2, 1.5);
        var actor = ForgeSceneTransform2D.Write(new ForgeSceneEntity { Id=Guid.NewGuid(), Name="Маяк" }, pose);
        var player = actor with { Id=Guid.NewGuid(), Name="Игрок" };
        var disabled = actor with { Id=Guid.NewGuid(), Name="Выключен", Enabled=false };
        var decorated = new SceneDecorBehaviour("rotate", 40, 0).Write(actor with { Id=Guid.NewGuid(), Name="Вращается C#" });
        var sourceBox=originalScene.Entities.First(e=>SceneBox2D.Read(e) is { Dynamic:false, IsTrigger:false, Moving:false });
        var collider=sourceBox with { Id=Guid.NewGuid(), ParentId=null, Name="Стена" };
        scene = new ScenePlayer(player.Id, 180).Write(scene with { Entities=[actor,player,disabled,decorated,collider] });
        await _projectService.SaveSceneAsync(project, scene);
        scene = await _projectService.LoadSceneAsync(project, Path.GetFileName(scene.SceneFilePath));
        var ids = ProjectService.GraphTransformTargets(scene);
        if (!ids.SetEquals([actor.Id])) throw new Exception("Graph transform target authority");
        var draft=SceneGraphDraft.Create(scene.Name, [], sceneEntities:ProjectService.GraphEntities(scene), transformTargets:ids);
        var start=draft.Document.Nodes.Single(n=>n.NodeTypeId==GraphNodeTypes.Start).Id;
        var msg=draft.Document.Nodes.Single(n=>n.NodeTypeId==GraphNodeTypes.Message).Id;
        var end=draft.Document.Nodes.Single(n=>n.NodeTypeId==GraphNodeTypes.End).Id;
        var xVariable=draft.AddVariable("X переменная",135);
        var yScaleVariable=draft.AddVariable("Y масштаб",175);
        var stepVariable=draft.AddVariable("Шаг",15);
        var readVariable=draft.AddVariable("Поза X",0);
        var playerVariable=draft.AddVariable("Поза игрока",0);
        var scaleVariable=draft.AddVariable("Поза масштаб Y",0);
        var position=draft.AddNode(GraphNodeTypes.SetPosition2D,240,40);
        var rotation=draft.AddNode(GraphNodeTypes.SetRotation2D,480,40);
        var scale=draft.AddNode(GraphNodeTypes.SetScale2D,720,40);
        draft.SetProperties(scale,"",actor.Id,200,secondaryValue:150);
        draft.SetProperties(position,"",actor.Id,120,secondaryValue:-45);
        draft.SetProperties(rotation,"",actor.Id,90);
        var readPosition=draft.AddNode(GraphNodeTypes.ReadTransform2D,960,40);
        draft.SetProperties(readPosition,"position_y",actor.Id,0,otherEntity:readVariable);
        var readPlayer=draft.AddNode(GraphNodeTypes.ReadTransform2D,1200,40);
        draft.SetProperties(readPlayer,"position_x",player.Id,0,otherEntity:playerVariable);
        var readScale=draft.AddNode(GraphNodeTypes.ReadTransform2D,1440,40);
        draft.SetProperties(readScale,"scale_y_percent",actor.Id,0,otherEntity:scaleVariable);
        draft.Connect(start,"out",position); draft.Connect(position,"out",rotation); draft.Connect(rotation,"out",scale);
        draft.Connect(scale,"out",readPosition); draft.Connect(readPosition,"out",readPlayer); draft.Connect(readPlayer,"out",readScale); draft.Connect(readScale,"out",msg);
        var timer=draft.AddNode(GraphNodeTypes.Timer,0,240);
        draft.SetProperties(timer,"",null,1,repeat:false);
        var reset=draft.AddNode(GraphNodeTypes.SetRotation2D,240,240);
        draft.SetProperties(reset,"",actor.Id,0);
        var readNext=draft.AddNode(GraphNodeTypes.ReadTransform2D,480,240);
        draft.SetProperties(readNext,"position_x",actor.Id,0,otherEntity:readVariable);
        var readScaleNext=draft.AddNode(GraphNodeTypes.ReadTransform2D,720,240);
        draft.SetProperties(readScaleNext,"scale_y_percent",actor.Id,0,otherEntity:scaleVariable);
        draft.Connect(timer,"out",reset); draft.Connect(reset,"out",readNext); draft.Connect(readNext,"out",readScaleNext); draft.Connect(readScaleNext,"out",end);
        var repeat=draft.AddNode(GraphNodeTypes.Timer,0,410);
        draft.SetProperties(repeat,"",null,2,repeat:true);
        var translate=draft.AddNode(GraphNodeTypes.Translate2D,240,410);
        draft.SetProperties(translate,"",actor.Id,5,secondaryValue:-3);
        var turn=draft.AddNode(GraphNodeTypes.Rotate2D,480,410);
        draft.SetProperties(turn,"",actor.Id,10);
        draft.Connect(repeat,"out",translate); draft.Connect(translate,"out",turn); draft.Connect(turn,"out",end);
        var boundary=draft.AddNode(GraphNodeTypes.Timer,0,580);
        draft.SetProperties(boundary,"",null,3,repeat:false);
        var edge=draft.AddNode(GraphNodeTypes.SetPosition2D,240,580);
        draft.SetProperties(edge,"",actor.Id,10000,secondaryValue:-10000);
        var full=draft.AddNode(GraphNodeTypes.SetRotation2D,480,580);
        draft.SetProperties(full,"",actor.Id,360);
        draft.Connect(boundary,"out",edge); draft.Connect(edge,"out",full); draft.Connect(full,"out",end);
        // A branched multi-entry graph can be automatically arranged without changing any runtime content.
        var authored=draft.Document;
        var layoutDraft=new SceneGraphDraft(authored,[],sceneEntities:ProjectService.GraphEntities(scene),transformTargets:ids);
        if(!layoutDraft.Arrange()) throw new Exception("Automatic graph layout made no changes");
        var arranged=layoutDraft.Document;
        var positions=arranged.Nodes.ToDictionary(n=>n.Id,n=>n.Position);
        if(arranged.Nodes.Select(n=>(n.Position.X,n.Position.Y)).Distinct().Count()!=arranged.Nodes.Length ||
           arranged.Connections.Any(edge=>positions[edge.ToNodeId].X<=positions[edge.FromNodeId].X) ||
           !GraphJson.Serialize(arranged with { Nodes=arranged.Nodes.Select(n=>n with { Position=authored.Nodes.Single(o=>o.Id==n.Id).Position }).ToArray() }).SequenceEqual(GraphJson.Serialize(authored)))
            throw new Exception("Layout changed graph data or left overlapping/backward nodes");
        layoutDraft.Compile();
        if(layoutDraft.Arrange()) throw new Exception("Identical layout should not add undo history");
        layoutDraft.Undo(false);
        if(!GraphJson.Serialize(layoutDraft.Document).SequenceEqual(GraphJson.Serialize(authored))) throw new Exception("Layout undo");
        layoutDraft.Undo(true);
        if(!GraphJson.Serialize(layoutDraft.Document).SequenceEqual(GraphJson.Serialize(arranged))) throw new Exception("Layout redo");
        // Even a disconnected/incomplete graph with cyclic or broken references remains safely arrangeable.
        var disconnected=layoutDraft.AddNode(GraphNodeTypes.Message,30,30);
        var malformed=layoutDraft.Document with { Connections=layoutDraft.Document.Connections.Concat(new[]{
            new GraphConnection { Id=Guid.NewGuid(),FromNodeId=disconnected,FromPortId="out",ToNodeId=disconnected,ToPortId="in" },
            new GraphConnection { Id=Guid.NewGuid(),FromNodeId=disconnected,FromPortId="out",ToNodeId=Guid.NewGuid(),ToPortId="in" }
        }).ToArray() };
        var malformedDraft=new SceneGraphDraft(malformed,[],sceneEntities:ProjectService.GraphEntities(scene),transformTargets:ids);
        if(!malformedDraft.Arrange() || malformedDraft.Document.Connections.Length!=malformed.Connections.Length ||
           malformedDraft.Document.Nodes.Select(n=>n.Position).Distinct().Count()!=malformed.Nodes.Length)
            throw new Exception("Invalid draft layout lost nodes or connections");
        var asset=await ProjectService.SaveSceneGraphAsync(project,scene,draft.Document,null);
        var source=await ProjectService.ReadSceneGraphSourceAsync(project,scene);
        byte[] sceneBytes=File.ReadAllBytes(scene.SceneFilePath);
        var dialog=new GraphEditorWindow(project,scene,source);
        var opened=dialog.ShowDialog<bool>(this);
        Dictionary<Guid,GraphPosition> expectedUiPositions = new();
        try
        {
            await Task.Delay(130);
            Button Find(string key)=>dialog.GetVisualDescendants().OfType<Button>().Single(b=>b.Content?.ToString()==EditorLocalization.Get(key));
            var category=dialog.GetVisualDescendants().OfType<ComboBox>().Single(b=>b.Name=="GraphPaletteCategory");
            var palette=dialog.GetVisualDescendants().OfType<ComboBox>().Single(b=>b.Name=="GraphPaletteType");
            var filter=dialog.GetVisualDescendants().OfType<TextBox>().Single(b=>b.Name=="GraphPaletteSearch");
            var addNode=dialog.GetVisualDescendants().OfType<Button>().Single(b=>b.Name=="GraphPaletteAdd");
            if(palette.Items.Count!=SceneGraphDraft.Types.Length || SceneGraphDraft.Types.Any(t=>GraphEditorWindow.PaletteCategory(t)==0))
                throw new Exception("Incomplete node palette");
            filter.Text=GraphNodeTypes.ParticleBurst;
            category.SelectedIndex=4;
            await Task.Delay(60);
            if(palette.Items.Count!=1 || !addNode.IsEnabled) throw new Exception("Particle burst missing from object palette");
            category.SelectedIndex=3;
            await Task.Delay(60);
            if(palette.Items.Count!=0 || addNode.IsEnabled) throw new Exception("Particle burst shown under physics");
            filter.Text="forge.transform2d.rotate";
            category.SelectedIndex=3;
            await Task.Delay(60);
            if(palette.Items.Count!=0 || addNode.IsEnabled) throw new Exception("Palette must block unmatched category");
            category.SelectedIndex=4;
            await Task.Delay(60);
            if(palette.Items.Count!=1 || !addNode.IsEnabled) throw new Exception("Palette identifier filtering");
            filter.Text=EditorLocalization.Get("GraphRotate");
            await Task.Delay(60);
            if(palette.Items.Count!=1 || !addNode.IsEnabled) throw new Exception("Palette localized filtering");
            addNode.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await Task.Delay(60);
            if(dialog.GetVisualDescendants().OfType<TextBox>().Single(b=>b.Name=="TransformValueInput").Text!="10")
                throw new Exception("Palette added the wrong stable node");
            Find("GraphUndo").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            category.SelectedIndex=0;
            filter.Text="";
            await Task.Delay(60);
            if(palette.Items.Count!=SceneGraphDraft.Types.Length) throw new Exception("Palette clearing");
            async Task Select(Guid id,bool transform=true)
            {
                dialog.GetVisualDescendants().OfType<TextBox>().Single(b=>b.Name=="FindGraphNodeText").Text=id.ToString("D");
                await Task.Delay(60);
                Find("GraphFindGo").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                await Task.Delay(70);
                if(transform && dialog.GetVisualDescendants().OfType<ComboBox>().Single(b=>b.Name=="TransformTargetInput").Items.Count!=1)
                    throw new Exception("Transform inspector offered an ineligible target");
            }
            async Task ChooseVariable(string sourceName,string inputName,string variableName)
            {
                var choice=dialog.GetVisualDescendants().OfType<ComboBox>().Single(b=>b.Name==sourceName);
                choice.SelectedIndex=Array.FindIndex(choice.Items.Cast<object>().ToArray(),item=>item.ToString()==variableName);
                await Task.Delay(50);
                if(choice.SelectedIndex<=0 || dialog.GetVisualDescendants().OfType<TextBox>().Single(b=>b.Name==inputName).IsEnabled)
                    throw new Exception("Variable source selection or constant input gating");
            }
            await Select(position);
            await ChooseVariable("TransformOperandInput","TransformValueInput","X переменная");
            dialog.GetVisualDescendants().OfType<TextBox>().Single(b=>b.Name=="TransformYInput").Text="-60";
            Find("GraphApply").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await Select(rotation);
            dialog.GetVisualDescendants().OfType<TextBox>().Single(b=>b.Name=="TransformValueInput").Text="-90";
            Find("GraphApply").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await Select(scale);
            dialog.GetVisualDescendants().OfType<TextBox>().Single(b=>b.Name=="TransformValueInput").Text="125";
            await ChooseVariable("TransformYOperandInput","TransformYInput","Y масштаб");
            Find("GraphApply").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await Select(turn);
            await ChooseVariable("TransformOperandInput","TransformValueInput","Шаг");
            Find("GraphApply").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await Task.Delay(60);
            CaptureTestWindow(dialog,"graph-object-transform");
            var arrangeButton=dialog.GetVisualDescendants().OfType<Button>().Single(b=>b.Name=="GraphArrangeButton");
            // Compare against deterministic layout with the actual measured Studio card sizes,
            // not the legacy default-size layout exercised separately above.
            var cardSizes=dialog.GetVisualDescendants().OfType<Border>()
                .Where(card=>card.Child is Canvas&&card.Tag is Guid id&&authored.Nodes.Any(n=>n.Id==id))
                .ToDictionary(card=>(Guid)card.Tag!,card=>(card.Width,card.Height));
            if(cardSizes.Count!=authored.Nodes.Length) throw new Exception("Missing measured graph cards");
            var expectedUiDraft=new SceneGraphDraft(authored,[],sceneEntities:ProjectService.GraphEntities(scene),transformTargets:ids);
            if(!expectedUiDraft.Arrange(cardSizes)) throw new Exception("Measured graph layout made no changes");
            expectedUiPositions=expectedUiDraft.Document.Nodes.ToDictionary(n=>n.Id,n=>n.Position);
            var expectedCards=expectedUiDraft.Document.Nodes.ToArray();
            for(int i=0;i<expectedCards.Length;i++)
                for(int j=i+1;j<expectedCards.Length;j++)
                {
                    var a=expectedCards[i];var b=expectedCards[j];
                    var sa=cardSizes[a.Id];var sb=cardSizes[b.Id];
                    if(a.Position.X<b.Position.X+sb.Width&&a.Position.X+sa.Width>b.Position.X&&
                       a.Position.Y<b.Position.Y+sb.Height&&a.Position.Y+sa.Height>b.Position.Y)
                        throw new Exception("Measured auto-arrangement left overlapping cards");
                }
            arrangeButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await Task.Delay(60);
            CaptureTestWindow(dialog,"graph-auto-arrange");
            var graphScroll=dialog.GetVisualDescendants().OfType<ScrollViewer>().Single(v=>v.Name=="GraphCanvasScroll");
            var zoomLabel=dialog.GetVisualDescendants().OfType<TextBlock>().Single(v=>v.Name=="GraphZoomValue");
            var normalExtent=graphScroll.Extent;
            void ZoomButton(string name)=>dialog.GetVisualDescendants().OfType<Button>().Single(b=>b.Name==name).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            ZoomButton("GraphZoomFitButton");
            await Task.Delay(80);
            if(zoomLabel.Text=="100%" || graphScroll.Extent.Width>=normalExtent.Width || graphScroll.Extent.Height>=normalExtent.Height)
                throw new Exception("Fit graph did not scale scroll extent");
            CaptureTestWindow(dialog,"graph-fit-all");
            for(int step=0;step<5;step++) ZoomButton("GraphZoomOutButton");
            await Task.Delay(60);
            var overviewLabels=dialog.GetVisualDescendants().OfType<Border>()
                .Where(b=>b.Tag is Guid && b.Child is Canvas)
                .SelectMany(b=>b.GetVisualDescendants().OfType<TextBlock>())
                .Where(label=>label.FontSize>=17 && label.MaxLines>0).ToArray();
            if(overviewLabels.Length==0) throw new Exception("Zoomed-out graph did not expose overview titles");
            ZoomButton("GraphZoomFitButton");
            ZoomButton("GraphZoomInButton"); await Task.Delay(50);
            ZoomButton("GraphZoomOutButton"); await Task.Delay(50);
            // Navigate to a far node under the fitted coordinate conversion.
            await Select(readPosition,transform:false);
            if(graphScroll.Offset.X<0 || graphScroll.Offset.Y<0 || graphScroll.Offset.X>Math.Max(0,graphScroll.Extent.Width-graphScroll.Viewport.Width)+1)
                throw new Exception("Zoomed node navigation has invalid offset");
            ZoomButton("GraphZoomResetButton");
            await Task.Delay(70);
            if(zoomLabel.Text!="100%" || Math.Abs(graphScroll.Extent.Width-normalExtent.Width)>2)
                throw new Exception("Graph zoom reset did not restore extent");

            Find("GraphUndo").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await Task.Delay(60);
            Find("GraphRedo").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await Task.Delay(60);
            await Select(readPosition,transform:false);
            var readTargets=dialog.GetVisualDescendants().OfType<ComboBox>().Single(b=>b.Name=="ReadPoseTargetInput");
            var readFields=dialog.GetVisualDescendants().OfType<ComboBox>().Single(b=>b.Name=="ReadPoseFieldInput");
            var readVariables=dialog.GetVisualDescendants().OfType<ComboBox>().Single(b=>b.Name=="ReadPoseVariableInput");
            if(readTargets.Items.Count!=4 || !readTargets.Items.Cast<object>().Any(item=>item.ToString()==player.Name) ||
               readTargets.Items.Cast<object>().Any(item=>item.ToString()==disabled.Name) || readFields.Items.Count!=5 ||
               readVariables.Items.Count!=6)
                throw new Exception("Pose read catalog did not include read-only sources or had missing fields");
            readFields.SelectedIndex=0;
            Find("GraphApply").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await Task.Delay(60);
            CaptureTestWindow(dialog,"graph-read-pose");
            Find("SaveNow").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            if(await Task.WhenAny(opened,Task.Delay(5000))!=opened || !await opened)
                throw new Exception("Graph transform inspector save");
        }
        finally { if(dialog.IsVisible) dialog.Close(false); }
        var saved=await ProjectService.LoadSceneGraphAsync(project,scene) ?? throw new Exception("Graph transform reload");
        var savedPosition=saved.Document.Nodes.Single(n=>n.Id==position);
        var savedScale=saved.Document.Nodes.Single(n=>n.Id==scale);
        var savedTurn=saved.Document.Nodes.Single(n=>n.Id==turn);
        var savedRead=saved.Document.Nodes.Single(n=>n.Id==readPosition);
        if(saved.Document.Nodes.Any(n=>!expectedUiPositions.TryGetValue(n.Id,out var positionExpected)||n.Position!=positionExpected))
            throw new Exception("Actual arrange/undo/redo did not save deterministic layout");

        if(SceneGraphDraft.ReadId(savedRead,"entity_id")!=actor.Id || SceneGraphDraft.ReadId(savedRead,"variable_id")!=readVariable ||
           SceneGraphDraft.ReadValue(savedRead,"source")!="position_x")
            throw new Exception("Pose read inspector did not save edited field");
        if(SceneGraphDraft.ReadId(savedPosition,"operand_variable_id")!=xVariable || SceneGraphDraft.ReadValue(savedPosition,"y")!="-60" ||
           SceneGraphDraft.ReadId(savedScale,"secondary_operand_variable_id")!=yScaleVariable || SceneGraphDraft.ReadValue(savedScale,"x")!="125" ||
           SceneGraphDraft.ReadId(savedTurn,"operand_variable_id")!=stepVariable)
            throw new Exception("Graph transform variable serialization");
        var loadedDraft=new SceneGraphDraft(saved.Document,[],sceneEntities:ProjectService.GraphEntities(scene),transformTargets:ids);
        foreach(var variableId in new[]{xVariable,yScaleVariable,stepVariable})
        {
            try { loadedDraft.RemoveVariable(variableId); throw new Exception("Referenced transform variable removed"); }
            catch(InvalidOperationException error) when(error.Message==EditorLocalization.Get("GraphVariableUsed")) { }
        }
        // Switching a secondary operand back to constant releases its variable reference.
        loadedDraft.SetProperties(scale,"",actor.Id,125,secondaryValue:175);
        loadedDraft.RemoveVariable(yScaleVariable);
        loadedDraft.Compile();
        string directory=Path.GetDirectoryName(project.ProjectFilePath)!;
        using(var world=EngineRuntimeService.StartScene(directory,scene.Entities,player,180,SceneMovementKeys.Default,graph:saved.Compiled))
        {
            world.SetPaused(true);
            void Check(double angle, double x=135, double y=-60)
            {
                var snapshot=world.CaptureSnapshot().Single(e=>e.Id==actor.Id);
                var transform = snapshot.Transform;
                if(Math.Abs(transform.PositionX-x)>1e-8 || Math.Abs(transform.PositionY-y)>1e-8 ||
                    Math.Abs(transform.RotationDegrees-angle)>1e-8 || Math.Abs(transform.ScaleX-1.25)>1e-8 || Math.Abs(transform.ScaleY-1.75)>1e-8 || world.InspectLogic()?.Error is not null)
                    throw new Exception("Graph transform live pose or scale");
            }
            int Read(Guid id)=>world.InspectLogic()!.Variables.Single(v=>v.Id==id).Value;
            Check(-90);
            if(Read(readVariable)!=15 || Read(playerVariable)!=15 || Read(scaleVariable)!=150)
                throw new Exception("Pose read saw deferred commands or failed to read player");
            world.Step(); Check(0);
            if(Read(readVariable)!=135 || Read(scaleVariable)!=175)
                throw new Exception("Next event did not read newly committed native pose");
            world.Step(); Check(1.5,135.5,-60.3);
            world.Step(); Check(360,10000,-10000);
            world.Step(); Check(1.5,10000,-10000);
            world.Step(); world.Step(); Check(3,10000,-10000);
        }
        // A graph compiled without a scene catalog cannot bypass actual host pose ownership.
        foreach(var blocked in new[]{ player,disabled,decorated,collider })
        {
            var tampered=saved.Document with { Nodes=saved.Document.Nodes.Select(n=>n.Id==position
                ? n with { Properties=new(n.Properties) { ["entity_id"]=System.Text.Json.JsonSerializer.SerializeToElement(blocked.Id) } }
                : n).ToArray() };
            try { GraphCompiler.Compile(tampered, transformTargets:ids); throw new Exception("Ineligible target compiled"); }
            catch(GraphDiagnosticException error) when(error.Code=="GRAPH_REFERENCE") { }
            using var world=EngineRuntimeService.StartScene(directory,scene.Entities,player,180,SceneMovementKeys.Default,graph:GraphCompiler.Compile(tampered));
            if(world.InspectLogic()?.Error?.Contains("GRAPH_TRANSFORM")!=true ||
                world.CaptureSnapshot().Single(e=>e.Id==actor.Id).Transform!=pose)
                throw new Exception("Graph host accepted ineligible transform");
        }
        var copy=await _projectService.DuplicateSceneAsync(project,Path.GetFileName(scene.SceneFilePath),"Копия графа позы");
        var duplicate=await ProjectService.LoadSceneGraphAsync(project,copy) ?? throw new Exception("Copied transform graph");
        var copyActor=copy.Entities.Single(e=>e.Name==actor.Name);
        var copyPlayer=copy.Entities.Single(e=>e.Name==player.Name);
        var copyReads=duplicate.Document.Nodes.Where(n=>n.NodeTypeId==GraphNodeTypes.ReadTransform2D).ToArray();
        if(copyReads.Length!=5 || copyReads.Any(n=>SceneGraphDraft.ReadId(n,"entity_id")!=(n.Id==readPlayer?copyPlayer.Id:copyActor.Id)))
            throw new Exception("Pose read entity remap");
        if(copyActor.Id==actor.Id || duplicate.Document.Nodes.Where(n=>GraphNodeTypes.IsTransformCommand(n.NodeTypeId))
            .Any(n=>SceneGraphDraft.ReadId(n,"entity_id")!=copyActor.Id) || !sceneBytes.SequenceEqual(File.ReadAllBytes(scene.SceneFilePath)))
            throw new Exception("Transform graph scene remap or authoring pose changed");
        Console.WriteLine("Visual transform: real inspector, automatic graph layout and zoom, absolute and relative native pose, independent variable axes, live pose reads, scale, bounds, blocked targets, remap PASS");
    }
    /// <summary>Verify the generated no-code template, two live cycles and reset through a real HUD button.</summary>
    private async Task VerifyGraphDecorTemplateAsync(DirectoryInfo root)
    {
        string template=Path.GetFullPath("samples/2D-Demo");
        var originals=Directory.GetFiles(template,"*",SearchOption.AllDirectories).ToDictionary(path=>path,File.ReadAllBytes);
        var project=await _projectService.CreateFromTemplateAsync(root.FullName,"Декор графом",template,graphDecorExample:true);
        var scene=await _projectService.LoadMainSceneAsync(project);
        var graph=await ProjectService.LoadSceneGraphAsync(project,scene) ?? throw new Exception("No-code template missing graph");
        var player=scene.Entities.Single(e=>e.Id==ScenePlayer.Read(scene).Id);
        var spin=scene.Entities.Single(e=>e.Name==EditorLocalization.Get("GraphDecorSpin"));
        var slide=scene.Entities.Single(e=>e.Name==EditorLocalization.Get("GraphDecorSlide"));
        Guid Variable(string key)=>graph.Document.Variables.Single(v=>v.Name==EditorLocalization.Get(key)).Id;
        var phase=Variable("GraphDecorPhase");
        var pulse=Variable("GraphDecorPulse");
        var measured=Variable("GraphDecorMeasuredX");
        if(!ProjectService.GraphTransformTargets(scene).SetEquals([spin.Id,slide.Id]) ||
           graph.Document.Nodes.Count(n=>GraphNodeTypes.IsTransformCommand(n.NodeTypeId))!=7 ||
           graph.Document.Nodes.Count(n=>n.NodeTypeId==GraphNodeTypes.ReadTransform2D)!=1 ||
           originals.Any(pair=>!pair.Value.SequenceEqual(File.ReadAllBytes(pair.Key))))
            throw new Exception("Graph decor template source isolation or targets");
        var original=File.ReadAllBytes(scene.SceneFilePath);
        var directory=Path.GetDirectoryName(project.ProjectFilePath)!;
        using var world=EngineRuntimeService.StartScene(directory,scene.Entities,player,ScenePlayer.Read(scene).Speed,
            SceneMovementKeys.Read(scene),graph:graph.Compiled,hud:SceneHud.Read(scene));
        world.SetPaused(true);
        var preview=new RuntimePreviewWindow(directory,world,SceneCamera.Read(scene));
        preview.Show();
        try
        {
            await Task.Delay(130);
            preview.SetPlaybackState(true);
            world.SetPreviewFocus(true);
            void Step(int count) { for(int i=0;i<count;i++) world.Step(); preview.Render(world.CaptureSnapshot()); }
            void Check(double x,double angle,int expectedPhase,int expectedPulse,int expectedMeasured)
            {
                var state=world.CaptureSnapshot();
                var pose=state.Single(e=>e.Id==slide.Id).Transform;
                int Read(Guid id)=>world.InspectLogic()!.Variables.Single(v=>v.Id==id).Value;
                if(Math.Abs(pose.PositionX-x)>1e-8 ||
                    Math.Abs(pose.ScaleX-expectedPulse/100.0)>1e-8 || Math.Abs(pose.ScaleY-expectedPulse/100.0)>1e-8 ||
                    Math.Abs(state.Single(e=>e.Id==spin.Id).Transform.RotationDegrees-angle)>1e-8 ||
                    Read(phase)!=expectedPhase || Read(pulse)!=expectedPulse || Read(measured)!=expectedMeasured ||
                    world.InspectLogic()?.Error is not null)
                    throw new Exception($"Graph decor phase {expectedPhase}");
            }
            Step(60); Check(150,90,60,240,148);
            bool Hud(string key,int value)=>preview.GetVisualDescendants().OfType<TextBlock>()
                .Any(t=>t.IsVisible && t.Text==EditorLocalization.Get(key)+": "+value);
            if(!Hud("GraphDecorPhase",60) || !Hud("GraphDecorPulse",240) || !Hud("GraphDecorMeasuredX",148))
                throw new Exception("No-code template HUD phase not visible");
            CaptureTestWindow(preview,"visual-graph-decoration");
            Step(60); Check(30,180,0,180,32);
            Step(12); Check(54,198,12,192,52);
            var buttonId=SceneHud.Read(scene).Buttons.Single().Id;
            var button=preview.GetVisualDescendants().OfType<Button>().Single(b=>b.Tag is Guid id && id==buttonId);
            button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Step(1); Check(32,1.5,1,181,30);
            Step(5); Check(42,9,6,186,40);
            if(!world.SetGraphKey("R",true)) throw new Exception("No-code reset key");
            Step(1); Check(32,1.5,1,181,30);
        }
        finally { preview.Close(); }
        if(!original.SequenceEqual(File.ReadAllBytes(scene.SceneFilePath)) || originals.Any(pair=>!pair.Value.SequenceEqual(File.ReadAllBytes(pair.Key))))
            throw new Exception("No-code template changed original files");
        Console.WriteLine("Visual decor sample: live animation, variable scale, native X readback, three HUD counters, reset key/button, source isolation PASS");
    }

}
