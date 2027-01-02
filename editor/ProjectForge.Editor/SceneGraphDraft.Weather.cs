using ProjectForge.VisualLogic;

namespace ProjectForge.Editor;

internal sealed partial class SceneGraphDraft
{
    /// <summary>Switch only explicit passive visual UUIDs using ordinary visibility commands.
    /// Hiding an emitter stops new particles; already emitted particles keep their normal lifetime.</summary>
    internal Guid InsertWeather(WeatherPlan plan)
    {
        var settings=plan.Settings;
        if(!settings.IsValid||ScenePrimitives3D.Read(plan.Scene).Length!=0||
            !settings.Targets.All(_sceneEntities.Contains)||
            !settings.Targets.All(WeatherSettings.AvailableObjects(plan.Scene,Document).Select(e=>e.Id).ToHashSet().Contains)||
            settings.CycleSeconds.HasValue&&WeatherSettings.ConflictingState(Document,settings.StateKey)||
            !_hudTexts.Contains(plan.Caption)||Document.Functions.Length>=GraphFunction.MaxFunctions||
            SceneHud.Elements(plan.Scene).Count(e=>e.Screen==WeatherAuthoring.Screen(settings.StateKey))!=1||
            !SceneHud.Read(plan.Scene).Texts.Any(t=>t.Id==plan.Caption&&t.Screen==WeatherAuthoring.Screen(settings.StateKey)&&t.Binding is null&&!t.HiddenAtStart)||
            Document.Nodes.Any(n=>n.NodeTypeId==GraphNodeTypes.SetHudText&&ReadId(n,"element_id")==plan.Caption))
            throw WeatherAuthoring.Unavailable();
        var next=CreateIsolatedDraft();double row=Math.Max(50,Document.Nodes.Select(n=>n.Position.Y).DefaultIfEmpty(0).Max()+360);
        Guid Node(string type,int col,string text="",Guid? id=null,int value=0,bool visible=true,string? operation=null,bool repeat=false,Guid? operand=null)
        {
            if(row>99500)throw WeatherAuthoring.Unavailable();
            Guid n=next.AddNode(type,40+col*290,row,type==GraphNodeTypes.CallFunction?id:null);
            if(type!=GraphNodeTypes.End&&type!=GraphNodeTypes.CallFunction&&type!=GraphNodeTypes.Start)
                next.SetProperties(n,text,id,value,visible:visible,sessionOperation:operation,repeat:repeat,operandVariable:operand);
            return n;
        }
        Guid Phase(int index,int col)=>Node(GraphNodeTypes.BranchSessionInt,col,settings.StateKey,value:index,operation:"eq");
        Guid Call(Guid fn,int col)=>Node(GraphNodeTypes.CallFunction,col,id:fn);
        Guid Show(Guid id,bool visible,int col)=>Node(GraphNodeTypes.SetVisible,col,id:id,visible:visible);
        void Link(Guid from,string port,Guid to)=>next.Connect(from,port,to);
        void Chain(params Guid[] ids){for(int i=1;i<ids.Length;i++)Link(ids[i-1],"out",ids[i]);}
        string root=WeatherAuthoring.L("Применить окружение","Apply environment"),name=root;
        for(int i=2;next.LocalFunctions().Any(f=>f.Name.Equals(name,StringComparison.OrdinalIgnoreCase));i++)name=root+" "+i;
        Guid entry=next.AddFunction(name,40,row,3400);
        Guid function=next.LocalFunctions().Single(f=>f.EntryNodeId==entry).Id;
        Guid result=next.Document.Connections.Single(e=>e.FromNodeId==entry&&e.FromPortId=="out").ToNodeId;
        Guid[] targets=settings.Targets;
        Guid Composition(IReadOnlyCollection<Guid> visible,string caption)
        {
            Guid first=Show(targets[0],visible.Contains(targets[0]),2),tail=first;int col=3;
            foreach(Guid id in targets.Skip(1))
            {
                Guid n=Show(id,visible.Contains(id),col++);Chain(tail,n);tail=n;
            }
            Chain(tail,Node(GraphNodeTypes.SetHudText,col,caption,plan.Caption),result);
            return first;
        }
        Guid prior=entry;string port="out";
        for(int i=0;i<settings.States.Length;i++)
        {
            var state=settings.States[i];Guid match=Phase(i,1);
            Link(prior,port,match);Link(match,"true",Composition(state.Visible,WeatherAuthoring.Caption(state.Name)));
            prior=match;port="false";row+=260;
        }
        // Unknown persistence is not reset to a valid state and never enables a decoration.
        Link(prior,port,Composition([],WeatherAuthoring.Unknown));row+=260;
        var existing=next.Document.Nodes.SingleOrDefault(n=>n.NodeTypeId==GraphNodeTypes.Start);
        Guid start=existing?.Id??Node(GraphNodeTypes.Start,0);
        Guid continuation=next.Document.Connections.SingleOrDefault(e=>e.FromNodeId==start&&e.FromPortId=="out")?.ToNodeId
            ??(existing is null?Node(GraphNodeTypes.End,6):throw WeatherAuthoring.Unavailable());
        Chain(start,Call(function,2),continuation);row+=260;
        Guid end=Node(GraphNodeTypes.End,12);row+=260;
        // Read-only observation can safely share a state key with existing quest or environment writers.
        Guid watch=Node(GraphNodeTypes.SessionIntChanged,0,settings.StateKey,operation:"0");
        Chain(watch,Call(function,2),end);row+=260;
        if(settings.CycleSeconds is int seconds)
        {
            Guid timer=Node(GraphNodeTypes.Timer,0,value:seconds*60,repeat:true);
            if(settings.RandomOrder)
            {
                // Pick uniformly from all states except the current one: draw in [0,N-2],
                // skip the current index, and commit only after confirming the old state is valid.
                string rollName="Weather random index";
                for(int i=2;next.Document.Variables.Any(v=>v.Name.Equals(rollName,StringComparison.OrdinalIgnoreCase));i++)rollName="Weather random index "+i;
                Guid roll=next.AddVariable(rollName,0);
                Guid lower=Node(GraphNodeTypes.BranchSessionInt,1,settings.StateKey,value:0,operation:"ge");
                Guid upper=Node(GraphNodeTypes.BranchSessionInt,2,settings.StateKey,value:settings.States.Length-1,operation:"le");
                Chain(timer,lower);Link(lower,"false",end);Link(lower,"true",upper);Link(upper,"false",end);
                Guid draw=Node(GraphNodeTypes.RandomInt,3,id:roll,value:settings.States.Length-1);
                Guid skip=Node(GraphNodeTypes.BranchSessionInt,4,settings.StateKey,operation:"le",operand:roll);
                Link(upper,"true",draw);Chain(draw,skip);
                Guid increment=Node(GraphNodeTypes.AddInt,5,id:roll,value:1);
                Guid store=Node(GraphNodeTypes.StoreSessionInt,6,settings.StateKey,id:roll);
                Link(skip,"true",increment);Chain(increment,store);Link(skip,"false",store);
                Chain(store,Call(function,7),end);
            }
            else
            {
                prior=timer;port="out";
                for(int i=0;i<settings.States.Length;i++)
                {
                    Guid match=Phase(i,1);
                    Link(prior,port,match);prior=match;port="false";
                    Guid advance=Node(GraphNodeTypes.CommandSessionInt,2,settings.StateKey,value:(i+1)%settings.States.Length,operation:"set");
                    Link(match,"true",advance);Chain(advance,Call(function,3),end);row+=260;
                }
                Link(prior,port,end);
            }
        }
        _=next.Compile();WeatherAuthoring.RequireActions(next.Document,plan);
        Change(next.Document);return entry;
    }
}

internal sealed partial class SceneGraphDraft
{
    /// <summary>Change reviewed literals in one Undo; all graph UUIDs and links are retained.</summary>
    internal void UpdateWeather(ForgeSceneManifest scene,WeatherEditShape shape,WeatherSettings settings)
    {
        if(!ReferenceEquals(shape.Source,Document)||!shape.Accepts(settings)||WeatherEdit.Recognize(shape.UpdateScene(scene,shape.Initial),Document) is not {} actual||actual.Entry!=shape.Entry)
            throw WeatherAuthoring.Unavailable();
        var next=CreateIsolatedDraft();var nodes=Document.Nodes.ToDictionary(n=>n.Id);
        for(int i=0;i<settings.States.Length;i++)
        {
            foreach(Guid id in actual.VisualNodes[i])
            {
                Guid target=ReadId(nodes[id],"entity_id")??throw WeatherAuthoring.Unavailable();
                next.SetProperties(id,"",target,0,visible:settings.States[i].Visible.Contains(target));
            }
            Guid caption=actual.CaptionNodes[i];
            next.SetProperties(caption,WeatherEditShape.NameText(ReadValue(nodes[caption],"text")??"",settings.States[i].Name),actual.Caption,0);
        }
        if(actual.Timer is Guid timer&&settings.CycleSeconds is int seconds)
            next.SetProperties(timer,"",null,seconds*60,repeat:true);
        _=next.Compile();
        if(WeatherEdit.Recognize(scene,next.Document) is not {} updated||updated.Entry!=actual.Entry||!WeatherEditShape.Same(updated.Initial,settings))
            throw WeatherAuthoring.Unavailable();
        Change(next.Document);
    }
}
