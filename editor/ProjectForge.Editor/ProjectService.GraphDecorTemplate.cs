using ProjectForge.GameUI;
using ProjectForge.VisualLogic;

namespace ProjectForge.Editor;

public sealed partial class ProjectService
{
    /// <summary>Builds a no-code animation tutorial from the private staged robot sample.</summary>
    private async Task BuildGraphDecorExampleAsync(ForgeProjectManifest project)
    {
        var scene = await LoadMainSceneAsync(project);
        var robot = scene.Entities.Single(e => e.Id == ScenePlayer.Read(scene).Id);
        var crystals = scene.Entities.Where(e => ForgeSceneSprite2D.ReadAssetPath(e) == "Assets/Sprites/crystal.png").ToArray();
        if (scene.Entities.Length != 4 || crystals.Length != 2)
            throw new InvalidDataException(EditorLocalization.Get("TemplateUnavailable"));
        ForgeSceneEntity Prop(ForgeSceneEntity source, string key, double x) =>
            ForgeSceneTransform2D.Write(source with { Name = EditorLocalization.Get(key), ParentId=null,
                Components=source.Components.Where(c=>c.TypeId!=SceneBox2D.TypeId).ToArray() },
                new ForgeTransform2D(x,-70,0,1.8,1.8));
        var spin=Prop(crystals[0],"GraphDecorSpin",-170);
        var slider=Prop(crystals[1],"GraphDecorSlide",30);
        robot=ForgeSceneTransform2D.Write(robot,ForgeSceneTransform2D.Read(robot) with { PositionX=0, PositionY=90 });
        var resetButton=new HudButton { Id=Guid.NewGuid(), Text=EditorLocalization.Get("GraphDecorReset"), Anchor=HudAnchor.TopRight,
            OffsetX=16, OffsetY=16, Width=160, Height=44, FontSize=20, Color="#FFFFFF", Background="#456888" };
        scene=SceneHud.Write(SceneCamera.Default.Write(scene with { Name=EditorLocalization.Get("GraphDecorName"),
            Entities=[spin,slider,robot] }),new HudDocument { Version=1, Buttons=[resetButton], Texts=[] });
        var draft=SceneGraphDraft.Create(scene.Name,[],sceneEntities:GraphEntities(scene),sceneButtons:GraphButtons(scene),
            transformTargets:GraphTransformTargets(scene));
        var phase=draft.AddVariable(EditorLocalization.Get("GraphDecorPhase"),0);
        var pulse=draft.AddVariable(EditorLocalization.Get("GraphDecorPulse"),180);
        var measuredX=draft.AddVariable(EditorLocalization.Get("GraphDecorMeasuredX"),30);
        var message=draft.Document.Nodes.Single(n=>n.NodeTypeId==GraphNodeTypes.Message).Id;
        draft.SetProperties(message,EditorLocalization.Get("GraphDecorHint"),null,0);
        // Keep the entry chains separate and readable on the editing canvas.
        Guid Node(string type, double x, double y, Guid? target, int value, int secondary=0)
        {
            var id=draft.AddNode(type,x,y);
            draft.SetProperties(id,"",target,value,secondaryValue:secondary);
            return id;
        }
        void Link(params Guid[] nodes)
        {
            for(int i=1;i<nodes.Length;i++) draft.Connect(nodes[i-1],"out",nodes[i]);
        }
        var spinTimer=draft.AddNode(GraphNodeTypes.Timer,0,200);
        draft.SetProperties(spinTimer,"",null,1,repeat:true);
        var rotate=Node(GraphNodeTypes.Rotate2D,260,200,spin.Id,15);
        var spinEnd=draft.AddNode(GraphNodeTypes.End,520,200);
        Link(spinTimer,rotate,spinEnd);

        var slideTimer=draft.AddNode(GraphNodeTypes.Timer,0,400);
        draft.SetProperties(slideTimer,"",null,1,repeat:true);
        // Observe the last committed pose. The same event then moves and scales the crystal via local variables.
        var readX=draft.AddNode(GraphNodeTypes.ReadTransform2D,260,400);
        draft.SetProperties(readX,"position_x",slider.Id,0,otherEntity:measuredX);
        var direction=Node(GraphNodeTypes.BranchIntGe,520,400,phase,60);
        var left=Node(GraphNodeTypes.Translate2D,780,400,slider.Id,-20);
        var right=Node(GraphNodeTypes.Translate2D,780,580,slider.Id,20);
        var shrink=Node(GraphNodeTypes.SubtractInt,1040,400,pulse,1);
        var grow=Node(GraphNodeTypes.AddInt,1040,580,pulse,1);
        var advance=Node(GraphNodeTypes.AddInt,1300,490,phase,1);
        var wrap=Node(GraphNodeTypes.BranchIntGe,1560,490,phase,120);
        var zero=Node(GraphNodeTypes.SetInt,1820,400,phase,0);
        var scale=draft.AddNode(GraphNodeTypes.SetScale2D,2080,490);
        draft.SetProperties(scale,"",slider.Id,0,operandVariable:pulse,secondaryOperandVariable:pulse);
        Link(slideTimer,readX,direction);
        draft.Connect(direction,"true",left); draft.Connect(direction,"false",right);
        Link(left,shrink,advance,wrap); Link(right,grow,advance);
        var slideEnd=draft.AddNode(GraphNodeTypes.End,2340,490);
        draft.Connect(wrap,"true",zero); draft.Connect(wrap,"false",scale); Link(zero,scale,slideEnd);
        // Both R and the HUD button reset one shared chain; timers intentionally continue the next tick.
        var key=draft.AddNode(GraphNodeTypes.KeyDown,0,810);
        draft.SetProperties(key,"R",null,0);
        var click=Node(GraphNodeTypes.UiClick,0,990,resetButton.Id,0);
        var resetSlide=Node(GraphNodeTypes.SetPosition2D,260,900,slider.Id,30,-70);
        var resetSpin=Node(GraphNodeTypes.SetRotation2D,520,900,spin.Id,0);
        var resetPhase=Node(GraphNodeTypes.SetInt,780,900,phase,0);
        var resetPulse=Node(GraphNodeTypes.SetInt,1040,900,pulse,180);
        var resetScale=Node(GraphNodeTypes.SetScale2D,1300,900,slider.Id,180,180);
        var resetMeasured=Node(GraphNodeTypes.SetInt,1560,900,measuredX,30);
        var resetEnd=draft.AddNode(GraphNodeTypes.End,1820,900);
        Link(key,resetSlide,resetSpin,resetPhase,resetPulse,resetScale,resetMeasured,resetEnd); Link(click,resetSlide);
        scene=SceneHud.Write(scene,new HudDocument { Version=1, Buttons=[resetButton], Texts=[
            new HudText { Id=Guid.NewGuid(), Text=scene.Name, Anchor=HudAnchor.TopLeft, OffsetX=16,OffsetY=16,
                Width=430,Height=45,FontSize=24,Color="#85F4DB" },
            new HudText { Id=Guid.NewGuid(), Text=EditorLocalization.Get("GraphDecorPhase")+": ", Anchor=HudAnchor.TopLeft,
                OffsetX=16,OffsetY=60,Width=280,Height=40,FontSize=20,Color="#F2F6FB",
                Binding=new HudBinding { Source=HudValueSource.GraphInt,VariableId=phase } },
            new HudText { Id=Guid.NewGuid(), Text=EditorLocalization.Get("GraphDecorPulse")+": ", Anchor=HudAnchor.TopLeft,
                OffsetX=16,OffsetY=100,Width=280,Height=40,FontSize=20,Color="#F2F6FB",
                Binding=new HudBinding { Source=HudValueSource.GraphInt,VariableId=pulse } },
            new HudText { Id=Guid.NewGuid(), Text=EditorLocalization.Get("GraphDecorMeasuredX")+": ", Anchor=HudAnchor.TopLeft,
                OffsetX=16,OffsetY=140,Width=320,Height=40,FontSize=20,Color="#F2F6FB",
                Binding=new HudBinding { Source=HudValueSource.GraphInt,VariableId=measuredX } },
            new HudText { Id=Guid.NewGuid(), Text=EditorLocalization.Get("GraphDecorHint"), Anchor=HudAnchor.BottomLeft,
                OffsetX=16,OffsetY=16,Width=740,Height=44,FontSize=18,Color="#F2F6FB" }] });
        await SaveSceneAsync(project,scene);
        await SaveSceneGraphAsync(project,scene,draft.Document,null);
        await File.WriteAllTextAsync(Path.Combine(Path.GetDirectoryName(project.ProjectFilePath)!,"README.md"),
            "# "+scene.Name+"\n\n"+EditorLocalization.Get("GraphDecorInstructions")+"\n");
    }
}
