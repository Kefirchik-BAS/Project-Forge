using ProjectForge.VisualLogic;

namespace ProjectForge.Editor;

internal sealed partial class SceneGraphDraft
{
    /// <summary>Insert one bounded, editable fixed-tick relative-pose cycle in an isolated candidate and publish once.</summary>
    internal Guid InsertDecorativeMotionRecipe(ForgeSceneManifest scene,DecorativeMotionRecipeSettings options)
    {
        if(!options.TargetAvailable(scene,Document)||!_transformTargets.Contains(options.Target)||!_sceneEntities.Contains(options.Target))
            throw new InvalidOperationException(EditorLocalization.Get("GraphDecorMotionInvalid"));
        var next=new SceneGraphDraft(Document,_triggers,_sceneTargets,_sceneEntities,_sceneButtons,_hudElements,_sceneAnimations,
            _animationClips,_dynamicBodies,_solidBodies,_angularBodies,_transformTargets,_sceneLights,_sceneEmitters,
            _sceneObjects3D,_dynamicBodies3D,_physicalBodies3D,_positionTargets3D,_animationMarkers,_hudTexts,_behaviourKinds);
        double y=Document.Nodes.Length==0?50:Document.Nodes.Max(n=>n.Position.Y)+360;
        if(y>99000||Document.Connections.Length+16>GraphCompiler.MaxGraphConnections)
            throw new InvalidOperationException(EditorLocalization.Get("GraphNodeUnavailable"));
        Guid Local(string resource)
        {
            string root=EditorLocalization.Get(resource)+" "+options.Target.ToString("N"),name=root;
            for(int i=2;next.Document.Variables.Any(v=>string.Equals(v.Name,name,StringComparison.OrdinalIgnoreCase));i++)name=root+" "+i;
            return next.AddVariable(name,0);
        }
        var phase=Local("GraphDecorMotionPhase");var carry=Local("GraphDecorMotionCarry");var delta=Local("GraphDecorMotionDelta");
        Guid Node(string type,double x,double py,Guid? reference=null,int value=0,Guid? variable=null,Guid? second=null)
        {
            var id=next.AddNode(type,x,py);
            if(type!=GraphNodeTypes.End)next.SetProperties(id,"",reference,value,operandVariable:variable,secondaryOperandVariable:second);
            return id;
        }
        void Link(params Guid[] ids){for(int i=1;i<ids.Length;i++)next.Connect(ids[i-1],"out",ids[i]);}
        var timer=Node(GraphNodeTypes.Timer,40,y,value:1);
        // Accumulate tenths of a unit and distribute the integer remainder across the half-cycle.
        // Over exactly Half ticks the sum is Amplitude*10, including fractional and zero individual steps.
        var accumulate=Node(GraphNodeTypes.AddInt,320,y,carry,options.Amplitude*10);
        var copy=Node(GraphNodeTypes.SetInt,600,y,delta,variable:carry);
        var divide=Node(GraphNodeTypes.DivideInt,880,y,delta,options.Half);
        var remainder=Node(GraphNodeTypes.ModuloInt,1160,y,carry,options.Half);
        var returning=Node(GraphNodeTypes.BranchIntGe,1440,y,phase,options.Half);
        var negate=Node(GraphNodeTypes.MultiplyInt,1720,y+200,delta,-1);
        var motion=options.Axis switch
        {
            DecorativeMotionAxis.Horizontal=>Node(GraphNodeTypes.Translate2D,2000,y,options.Target,variable:delta),
            DecorativeMotionAxis.Vertical=>Node(GraphNodeTypes.Translate2D,2000,y,options.Target,second:delta),
            _=>Node(GraphNodeTypes.Rotate2D,2000,y,options.Target,variable:delta)
        };
        Link(timer,accumulate,copy,divide,remainder,returning);
        next.Connect(returning,options.Positive?"true":"false",negate);
        next.Connect(returning,options.Positive?"false":"true",motion);
        Link(negate,motion);
        var advance=Node(GraphNodeTypes.AddInt,2280,y,phase,1);
        var wrap=Node(GraphNodeTypes.BranchIntGe,2560,y,phase,options.Period);
        var reset=Node(GraphNodeTypes.SetInt,2840,y+200,phase);
        var end=Node(GraphNodeTypes.End,3120,y);
        Link(motion,advance,wrap);next.Connect(wrap,"true",reset);next.Connect(wrap,"false",end);Link(reset,end);
        if(next.NotesEditable)
        {
            next.SetNodeNote(timer,EditorLocalization.Get("GraphDecorMotionNote"));
            next.SetNodeNote(motion,EditorLocalization.Get("GraphDecorMotionRelativeNote"));
        }
        _=next.Compile();Change(next.Document);return timer;
    }
}
