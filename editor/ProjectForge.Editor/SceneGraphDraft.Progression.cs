using ProjectForge.VisualLogic;

namespace ProjectForge.Editor;

internal sealed partial class SceneGraphDraft
{
    /// <summary>Derive level and unspent points from cumulative XP and bought ranks, never award points twice.</summary>
    internal Guid InsertProgression(ProgressionPlan plan)
    {
        var s=plan.Settings;
        if(!s.IsValid||!ConsumableRecipeSettings.HasPlayer(plan.Scene)||plan.Ranks.Length!=s.Attributes.Length||
            plan.Upgrade.Length!=s.Attributes.Length||plan.Elements.Distinct().Count()!=plan.Elements.Length||!plan.Elements.All(_hudElements.Contains)||
            !plan.Upgrade.Append(plan.Close).All(_sceneButtons.Contains)||!_hudTexts.Contains(plan.Status)||
            Document.Nodes.Any(n=>(n.NodeTypeId is GraphNodeTypes.CommandSessionInt or GraphNodeTypes.StoreSessionInt)&&s.Outputs.Contains(ReadValue(n,"key"))))
            throw ProgressionAuthoring.Unavailable();
        var hud=SceneHud.Read(plan.Scene);
        bool Bound(Guid id,string key)=>hud.Texts.Any(t=>t.Id==id&&t.Screen==ProgressionAuthoring.Screen&&
            t.HiddenAtStart&&t.Binding is {Source:ProjectForge.GameUI.HudValueSource.SessionInt,SessionKey:var actual}&&actual==key);
        if(!Bound(plan.Xp,s.ExperienceKey)||!Bound(plan.Level,s.LevelKey)||!Bound(plan.Points,s.PointsKey)||
            !s.Attributes.Select((a,i)=>Bound(plan.Ranks[i],a.Key)).All(valid=>valid)||
            !plan.Elements.All(id=>SceneHud.Elements(plan.Scene).Any(e=>e.Id==id&&e.Screen==ProgressionAuthoring.Screen&&e.HiddenAtStart)))
            throw ProgressionAuthoring.Unavailable();
        var next=CreateIsolatedDraft();_=next.InsertHudPanel(plan.Scene,new(plan.Elements,s.ToggleKey,null,plan.Close,false));
        double row=Math.Max(50,next.Document.Nodes.Select(n=>n.Position.Y).DefaultIfEmpty(0).Max()+360);
        Guid Local(string root)
        {
            string name=root;for(int i=2;next.Document.Variables.Any(v=>v.Name.Equals(name,StringComparison.OrdinalIgnoreCase));i++)name=root+" "+i;
            return next.AddVariable(name,0);
        }
        Guid level=Local("Progression · level"),points=Local("Progression · points"),rank=Local("Progression · rank");
        Guid Node(string type,int col,string text="",Guid? id=null,int value=0,Guid? operand=null,string? operation=null)
        {
            if(row>99500)throw ProgressionAuthoring.Unavailable();
            Guid n=next.AddNode(type,40+col*290,row,type==GraphNodeTypes.CallFunction?id:null);
            if(type!=GraphNodeTypes.End&&type!=GraphNodeTypes.CallFunction&&type!=GraphNodeTypes.Start)
                next.SetProperties(n,text,id,value,sessionOperation:operation,operandVariable:operand);
            return n;
        }
        Guid MathOp(string type,Guid variable,int value,int col,Guid? operand=null)=>Node(type,col,id:variable,value:value,operand:operand);
        Guid Read(string key,Guid variable,int col)=>Node(GraphNodeTypes.LoadSessionInt,col,key,variable);
        Guid Store(string key,Guid variable,int col)=>Node(GraphNodeTypes.StoreSessionInt,col,key,variable);
        Guid Shared(string type,string key,string op,int amount,int col)=>Node(type,col,key,value:amount,operation:op);
        Guid Caption(string value,int col)=>Node(GraphNodeTypes.SetHudText,col,value,plan.Status);
        void Link(Guid from,string port,Guid to)=>next.Connect(from,port,to);
        void Chain(params Guid[] ids){for(int i=1;i<ids.Length;i++)Link(ids[i-1],"out",ids[i]);}
        string root=ProgressionAuthoring.L("Пересчитать развитие","Recalculate progression"),name=root;
        for(int i=2;next.LocalFunctions().Any(f=>f.Name.Equals(name,StringComparison.OrdinalIgnoreCase));i++)name=root+" "+i;
        Guid entry=next.AddFunction(name,40,row,3400);
        Guid fn=next.LocalFunctions().Single(f=>f.EntryNodeId==entry).Id;
        Guid ret=next.Document.Connections.Single(e=>e.FromNodeId==entry&&e.FromPortId=="out").ToNodeId;
        Guid Call(int col)=>Node(GraphNodeTypes.CallFunction,col,id:fn);
        // Level is always 1..MaxLevel, even at int.MaxValue. Clamp gained levels BEFORE increasing by one.
        Guid load=Read(s.ExperienceKey,level,1),nonnegative=MathOp(GraphNodeTypes.BranchIntGe,level,0,2),
            divide=MathOp(GraphNodeTypes.DivideInt,level,s.XpPerLevel,3),cap=MathOp(GraphNodeTypes.BranchIntLe,level,s.MaxLevel-1,4),
            clamp=MathOp(GraphNodeTypes.SetInt,level,s.MaxLevel-1,5),add=MathOp(GraphNodeTypes.AddInt,level,1,6),
            storeLevel=Store(s.LevelKey,level,7);
        Chain(entry,load,nonnegative);Link(nonnegative,"true",divide);Chain(divide,cap);
        Link(cap,"true",add);Link(cap,"false",clamp);Chain(clamp,add,storeLevel);row+=260;
        Guid invalidXp=MathOp(GraphNodeTypes.SetInt,level,1,3),invalidXpStore=Store(s.LevelKey,level,4);
        Link(nonnegative,"false",invalidXp);Chain(invalidXp,invalidXpStore);
        Guid invalid=MathOp(GraphNodeTypes.SetInt,points,0,5),invalidStore=Store(s.PointsKey,points,6);
        Chain(invalidXpStore,invalid,invalidStore,Caption(ProgressionAuthoring.L("Некорректный опыт или ранг. Улучшения отключены.","Invalid XP or rank. Upgrades disabled."),7),ret);row+=260;
        // Points = (level - 1) * points per level - sum of exact rank costs. No mutable, duplicate point grant.
        Guid copy=MathOp(GraphNodeTypes.SetInt,points,0,1,level),subtract=MathOp(GraphNodeTypes.SubtractInt,points,1,2),
            earned=MathOp(GraphNodeTypes.MultiplyInt,points,s.PointsPerLevel,3);
        Chain(storeLevel,copy,subtract,earned);
        Guid prior=earned;
        foreach(var a in s.Attributes)
        {
            row+=260;Guid read=Read(a.Key,rank,1),lo=MathOp(GraphNodeTypes.BranchIntGe,rank,0,2),
                hi=MathOp(GraphNodeTypes.BranchIntLe,rank,a.Maximum,3),cost=MathOp(GraphNodeTypes.MultiplyInt,rank,a.Cost,4),
                spend=MathOp(GraphNodeTypes.SubtractInt,points,0,5,rank);
            Chain(prior,read,lo);Link(lo,"false",invalid);Link(lo,"true",hi);
            Link(hi,"false",invalid);Link(hi,"true",cost);Chain(cost,spend);prior=spend;
        }
        row+=260;Guid enough=MathOp(GraphNodeTypes.BranchIntGe,points,0,2),zero=MathOp(GraphNodeTypes.SetInt,points,0,3),
            store=Store(s.PointsKey,points,4);
        Chain(prior,enough);Link(enough,"true",store);Link(enough,"false",zero);Chain(zero,store,
            Caption(s.PanelTitle,5),ret);
        row+=260;Guid start=next.Document.Nodes.Single(n=>n.NodeTypeId==GraphNodeTypes.Start).Id;
        Guid continuation=next.Document.Connections.Single(e=>e.FromNodeId==start&&e.FromPortId=="out").ToNodeId;
        Chain(start,Call(2),continuation);row+=260;
        Guid end=Node(GraphNodeTypes.End,9);row+=260;
        // The XP observer writes derived Level and Points only. It never writes XP or ranks.
        Guid watch=Node(GraphNodeTypes.SessionIntChanged,0,s.ExperienceKey,operation:"0");Chain(watch,Call(2),end);row+=260;
        foreach(var a in s.Attributes)
        {
            // Rank reads may come from a loaded checkpoint; recalculation is safe and idempotent.
            watch=Node(GraphNodeTypes.SessionIntChanged,0,a.Key,operation:"0");Chain(watch,Call(2),end);row+=260;
        }
        for(int i=0;i<s.Attributes.Length;i++)
        {
            var a=s.Attributes[i];Guid click=Node(GraphNodeTypes.UiClick,0,id:plan.Upgrade[i]);
            Guid gatePrior=Call(1);Chain(click,gatePrior);
            string port="out";int column=2;
            void Require(string key,int threshold,string reason)
            {
                Guid gate=Shared(GraphNodeTypes.BranchSessionInt,key,"ge",threshold,column);
                Link(gatePrior,port,gate);
                // Keep the rejection off the successful path in the visual graph.
                row+=140;Guid rejection=Node(GraphNodeTypes.Message,column,reason);row-=140;
                Link(gate,"false",rejection);Chain(rejection,end);
                gatePrior=gate;port="true";column++;
            }
            if(a.MinimumLevel>0)Require(s.LevelKey,a.MinimumLevel,s.LevelRequirement(a)!);
            if(a.RequiredRankKey is {} requiredKey)Require(requiredKey,a.RequiredRank,s.RankRequirement(a)!);
            Guid check=Shared(GraphNodeTypes.BranchSessionInt,s.PointsKey,"ge",a.Cost,column),
                limit=Shared(GraphNodeTypes.BranchSessionInt,a.Key,"lt",a.Maximum,column+1),
                valid=Shared(GraphNodeTypes.BranchSessionInt,a.Key,"ge",0,column+2),
                buy=Shared(GraphNodeTypes.CommandSessionInt,a.Key,"add",1,column+3);
            // Both the optional prerequisites and existing exact balance/rank checks must pass before any write.
            row+=140;Guid reject=Node(GraphNodeTypes.Message,column+2,
                ProgressionAuthoring.L("Недостаточно очков или достигнут предел.","Not enough points or rank cap reached."));row-=140;
            Link(gatePrior,port,check);Link(check,"false",reject);Link(check,"true",limit);
            Link(limit,"false",reject);Link(limit,"true",valid);Link(valid,"false",reject);Link(valid,"true",buy);
            Chain(buy,Call(column+4),end);Chain(reject,end);row+=a.HasPrerequisite?400:260;
        }
        _=next.Compile();Change(next.Document);return entry;
    }
}
