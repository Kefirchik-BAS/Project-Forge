using ProjectForge.GameUI;
using ProjectForge.VisualLogic;

namespace ProjectForge.Editor;

public sealed partial class ProjectService
{
    /// <summary>Builds a self-contained, no-code tutorial of exact frame holds, marker events and completion links.</summary>
    private async Task BuildAnimationLabAsync(ForgeProjectManifest project)
    {
        var scene = await LoadMainSceneAsync(project);
        var robot = scene.Entities.Single(e => e.Id == ScenePlayer.Read(scene).Id);
        const string first = "Assets/Sprites/robot-01.png", second = "Assets/Sprites/robot-02.png";
        var idle = Guid.NewGuid(); var pulse = Guid.NewGuid();
        var peak = new AnimationFrameMarker(Guid.NewGuid(), EditorLocalization.Get("AnimationLabPeak"));
        var library = new SceneAnimationLibrary(idle, [
            new(idle, EditorLocalization.Get("AnimationLabIdle"), new([first],6,true)),
            new(pulse, EditorLocalization.Get("AnimationLabPulse"), new([first,second,first],6,false,
                Holds:[2,3,1], Markers:[null,peak,null]),idle)]);
        robot = library.Write(ForgeSceneTransform2D.Write(robot with { Name = EditorLocalization.Get("AnimationLabRobot") },
            new ForgeTransform2D(0,40,0,2.4,2.4)));
        var play = new HudButton { Id=Guid.NewGuid(), Text=EditorLocalization.Get("AnimationLabPlay"), Anchor=HudAnchor.TopRight,
            OffsetX=16, OffsetY=16, Width=168, Height=48, FontSize=20, Color="#FFFFFF", Background="#456888" };
        var toggle=play with {Id=Guid.NewGuid(),Text=EditorLocalization.Get("AnimationLabToggle"),OffsetY=72,Background="#4D617B"};
        var sample=play with {Id=Guid.NewGuid(),Text=EditorLocalization.Get("AnimationLabSample"),OffsetY=128,Background="#4D617B"};
        scene = SceneHud.Write(SceneCamera.Default.Write(scene with { Name=EditorLocalization.Get("TemplateAnimationLab"),
            Entities=[robot] }), new HudDocument { Version=1, Buttons=[play,toggle,sample], Texts=[] });
        var animationTargets=GraphAnimationTargets(scene);
        var draft=SceneGraphDraft.Create(scene.Name,[],sceneEntities:GraphEntities(scene), sceneButtons:GraphButtons(scene),
            sceneAnimations:animationTargets.Animations,animationClips:animationTargets.Clips,animationMarkers:animationTargets.Markers);
        var phase=draft.AddVariable(EditorLocalization.Get("AnimationLabPhase"),0);
        var marked=draft.AddVariable(EditorLocalization.Get("AnimationLabMarks"),0);
        var completed=draft.AddVariable(EditorLocalization.Get("AnimationLabDone"),0);
        var paused=draft.AddVariable(EditorLocalization.Get("AnimationLabPaused"),0);
        var frame=draft.AddVariable(EditorLocalization.Get("AnimationLabSampleFrame"),0);
        var progress=draft.AddVariable(EditorLocalization.Get("AnimationLabSampleProgress"),0);
        var message=draft.Document.Nodes.Single(n=>n.NodeTypeId==GraphNodeTypes.Message).Id;
        draft.SetProperties(message,EditorLocalization.Get("AnimationLabHint"),null,0);
        Guid Node(string type, double x, double y, Guid? target, int value)
        {
            Guid id=draft.AddNode(type,x,y); draft.SetProperties(id,"",target,value); return id;
        }
        void Link(params Guid[] nodes)
        {
            for(int i=1;i<nodes.Length;i++) draft.Connect(nodes[i-1],"out",nodes[i]);
        }
        // Both inputs share a guard; a second press cannot reset a clip that is already progressing.
        Guid key=draft.AddNode(GraphNodeTypes.KeyDown,0,220);
        draft.SetProperties(key,"P",null,0);
        Guid click=Node(GraphNodeTypes.UiClick,0,360,play.Id,0);
        Guid guard=draft.AddNode(GraphNodeTypes.BranchAnimationClip,260,280);
        draft.SetProperties(guard,"",robot.Id,0,animationClipId:idle);
        Guid start=Node(GraphNodeTypes.SetInt,520,220,phase,1);
        Guid select=draft.AddNode(GraphNodeTypes.SelectAnimation,780,220);
        draft.SetProperties(select,"",robot.Id,0,animationClipId:pulse);
        Guid playEnd=draft.AddNode(GraphNodeTypes.End,1040,280);
        Link(key,guard); Link(click,guard);
        draft.Connect(guard,"true",start); draft.Connect(guard,"false",playEnd); Link(start,select,playEnd);
        // Marker and completion follow exact cursor visits, rather than a timer estimating visual progress.
        Guid markEvent=draft.AddNode(GraphNodeTypes.AnimationMarker,0,540);
        draft.SetProperties(markEvent,"",robot.Id,0,animationMarkerId:peak.Id);
        Link(markEvent,Node(GraphNodeTypes.SetInt,260,540,phase,2),Node(GraphNodeTypes.AddInt,520,540,marked,1),
            draft.AddNode(GraphNodeTypes.End,780,540));
        Guid finishEvent=draft.AddNode(GraphNodeTypes.AnimationCompleted,0,720);
        draft.SetProperties(finishEvent,"",robot.Id,0,animationClipId:pulse);
        Link(finishEvent,Node(GraphNodeTypes.SetInt,260,720,phase,0),Node(GraphNodeTypes.AddInt,520,720,completed,1),
            draft.AddNode(GraphNodeTypes.End,780,720));
        // Toggle a playing pulse using the actual per-cursor flag; no authored guess or duplicated state.
        Guid toggleKey=draft.AddNode(GraphNodeTypes.KeyDown,0,940);
        draft.SetProperties(toggleKey,"T",null,0);
        Guid toggleClick=Node(GraphNodeTypes.UiClick,0,1120,toggle.Id,0);
        Guid toggleGuard=draft.AddNode(GraphNodeTypes.BranchAnimationClip,260,1020);
        draft.SetProperties(toggleGuard,"",robot.Id,0,animationClipId:pulse);
        Guid Read(string field,Guid variable,double x,double y)
        {
            Guid read=draft.AddNode(GraphNodeTypes.ReadAnimationState,x,y);
            draft.SetProperties(read,field,robot.Id,0,otherEntity:variable);
            return read;
        }
        Guid readPause=Read("paused",paused,520,1020);
        Guid branch=Node(GraphNodeTypes.BranchIntGe,780,1020,paused,1);
        Guid resume=draft.AddNode(GraphNodeTypes.ControlAnimation,1040,940);
        draft.SetProperties(resume,"resume",robot.Id,0);
        Guid pause=draft.AddNode(GraphNodeTypes.ControlAnimation,1040,1120);
        draft.SetProperties(pause,"pause",robot.Id,0);
        Guid toggleEnd=draft.AddNode(GraphNodeTypes.End,1300,1020);
        Link(toggleKey,toggleGuard); Link(toggleClick,toggleGuard);
        draft.Connect(toggleGuard,"false",toggleEnd); draft.Connect(toggleGuard,"true",readPause);
        Link(readPause,branch); draft.Connect(branch,"true",resume); draft.Connect(branch,"false",pause);
        Link(resume,toggleEnd); Link(pause,toggleEnd);
        // An on-demand snapshot leaves marker/completion events visible in the graph debugger.
        Guid sampleKey=draft.AddNode(GraphNodeTypes.KeyDown,0,1320);
        draft.SetProperties(sampleKey,"R",null,0);
        Guid sampleClick=Node(GraphNodeTypes.UiClick,0,1500,sample.Id,0);
        Guid sampleFrame=Read("frame",frame,260,1410);
        Guid sampleProgress=Read("progress_percent",progress,520,1410);
        Link(sampleKey,sampleFrame); Link(sampleClick,sampleFrame);
        Link(sampleFrame,sampleProgress,draft.AddNode(GraphNodeTypes.End,780,1410));
        HudText Counter(string label, Guid variable, double y) => new() { Id=Guid.NewGuid(),
            Text=EditorLocalization.Get(label)+": ", Anchor=HudAnchor.TopLeft, OffsetX=16, OffsetY=y,
            Width=280, Height=40, FontSize=20, Color="#F2F6FB", Binding=new HudBinding { Source=HudValueSource.GraphInt, VariableId=variable } };
        scene = SceneHud.Write(scene,new HudDocument { Version=1, Buttons=[play,toggle,sample], Texts=[
            new HudText { Id=Guid.NewGuid(), Text=scene.Name, Anchor=HudAnchor.TopLeft,
                OffsetX=16,OffsetY=16,Width=420,Height=44,FontSize=24,Color="#85F4DB" },
            Counter("AnimationLabPhase",phase,60),Counter("AnimationLabMarks",marked,100),Counter("AnimationLabDone",completed,140),
            Counter("AnimationLabSampleFrame",frame,180),Counter("AnimationLabSampleProgress",progress,220),
            new HudText { Id=Guid.NewGuid(), Text=EditorLocalization.Get("AnimationLabHint"), Anchor=HudAnchor.BottomLeft,
                OffsetX=16,OffsetY=16,Width=700,Height=44,FontSize=18,Color="#F2F6FB" }] });
        await SaveSceneAsync(project,scene);
        await SaveSceneGraphAsync(project,scene,draft.Document,null);
        await File.WriteAllTextAsync(Path.Combine(Path.GetDirectoryName(project.ProjectFilePath)!,"README.md"),
            "# "+scene.Name+"\n\n"+EditorLocalization.Get("AnimationLabInstructions")+"\n");
    }
}
