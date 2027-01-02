using ProjectForge.GameUI;
using ProjectForge.VisualLogic;

namespace ProjectForge.Editor;

/// <summary>A catalogue ingredient and exact number consumed by one crafting transaction.</summary>
internal sealed record CraftIngredient(ForgeItemDefinition Item,int Amount)
{
    internal bool IsValid=>Item is {Valid:true}&&Amount is >=1 and <=1_000_000&&Amount<=(Item.Capacity??int.MaxValue);
}
/// <summary>One to three different inputs, one catalogue output and an optional shared minimum.</summary>
internal sealed record CraftStationRecipe(CraftIngredient[] Inputs,ForgeItemDefinition Output,int Amount,SharedValueRequirement? Requirement=null)
{
    internal bool IsValid=>Inputs is {Length:>=1 and <=3}&&Inputs.All(i=>i.IsValid)&&Output is {Valid:true}&&
        Amount is >=1 and <=1_000_000&&Amount<=(Output.Capacity??int.MaxValue)&&
        Inputs.Select(i=>i.Item.QuantityKey).Append(Output.QuantityKey).Distinct(StringComparer.Ordinal).Count()==Inputs.Length+1&&
        (Requirement is null||Requirement.IsValid);
    internal IEnumerable<ForgeItemDefinition> Items()=>Inputs.Select(i=>i.Item).Append(Output);
}
internal sealed record CraftStationSettings(CraftStationRecipe[] Recipes)
{
    internal bool IsValid=>Recipes is {Length:>=1 and <=4}&&Recipes.All(r=>r.IsValid)&&
        Recipes.Select(r=>r.Output.Id).Distinct().Count()==Recipes.Length;
    internal bool SourcesAvailable(ProjectSharedKeyReport report,IReadOnlyList<ForgeItemDefinition> items)=>
        IsValid&&!report.Incomplete&&Recipes.All(r=>r.Items().All(i=>items.Contains(i)&&report.Rows.Any(row=>row.Key==i.QuantityKey))&&
        (r.Requirement is null||r.Requirement.Known(report)));
}
internal sealed record CraftStationRow(CraftStationRecipe Recipe,Guid Icon,Guid Stock,Guid[] Materials,Guid? Gate,Guid Craft)
{
    internal IEnumerable<Guid> Elements()=>Materials.Concat([Icon,Stock,Craft]).Concat(Gate.HasValue?[Gate.Value]:Array.Empty<Guid>());
}
internal sealed record CraftStationPlan(ForgeSceneManifest Scene,Guid Owner,CraftStationSettings Settings,
    Guid Prompt,Guid Close,Guid Heading,Guid Status,CraftStationRow[] Rows)
{
    internal Guid[] PanelElements=>Rows.SelectMany(r=>r.Elements()).Concat([Heading,Status,Close]).ToArray();
    internal Guid[] Buttons=>Rows.Select(r=>r.Craft).Prepend(Close).Prepend(Prompt).ToArray();
}
internal static class CraftStationAuthoring
{
    internal sealed record Prepared(SceneGraphDraft Draft,GraphDocument Baseline,Guid Entry,GraphDocument Expected);
    internal static string L(string ru,string en)=>ProjectItems.L(ru,en);
    internal static string Screen(Guid owner)=>"Craft "+owner.ToString("N");
    internal static string Ready=>L("Выберите рецепт. Материалы списываются только при успешном создании.","Choose a recipe. Materials are spent only on success.");
    internal static InvalidOperationException Unavailable()=>new(L("Мастерская недоступна: проверьте свободную зону, предметы, рецепты и лимиты графа/HUD.",
        "Workshop unavailable: check the unused zone, items, recipes and graph/HUD limits."));
    /// <summary>Generate a real modal HUD on the existing zoned object, preserving prior screen identities.</summary>
    internal static CraftStationPlan Create(ForgeSceneManifest scene,Guid owner,CraftStationSettings settings)
    {
        if(!settings.IsValid||ScenePlayer.Read(scene).Id is not Guid player||owner==player||
            scene.Entities.SingleOrDefault(e=>e.Id==owner&&e.Enabled) is not {} entity||
            !ProjectService.GraphColliderTargets(scene).Triggers.Contains(owner)||SceneHud.Elements(scene).Any(e=>e.Screen==Screen(owner)))throw Unavailable();
        var hud=SceneHud.Read(scene);string screen=Screen(owner);
        int count=settings.Recipes.Length;
        if(hud.Buttons.Length+count+2>HudLayout.MaxButtons||hud.Images.Length+count>HudLayout.MaxImages||
            hud.Texts.Length+2+count+settings.Recipes.Sum(r=>r.Inputs.Length+(r.Requirement is null?0:1))>HudLayout.MaxTexts)throw Unavailable();
        var texts=hud.Texts.ToList();var images=hud.Images.ToList();var buttons=hud.Buttons.ToList();
        string Name(string value,int limit)=>value.Length<=limit?value:value[..(char.IsHighSurrogate(value[limit-1])?limit-1:limit)]+"…";
        HudText Text(string text,double x,double y,double w,double h,double font=17,string? key=null)
        {
            var item=new HudText{Id=Guid.NewGuid(),Text=text,Binding=key is null?null:new HudBinding{Source=HudValueSource.SessionInt,SessionKey=key},
                Anchor=HudAnchor.Center,OffsetX=x,OffsetY=y,Width=w,Height=h,FontSize=font,Color="#FFFFFF",Screen=screen,
                HiddenAtStart=true,FocusPolicy=HudFocusPolicy.ModalPanelMember};
            texts.Add(item);return item;
        }
        HudButton Button(string text,double x,double y,double w,double h,HudFocusPolicy focus=HudFocusPolicy.ModalPanelMember)
        {
            var item=new HudButton{Id=Guid.NewGuid(),Text=text,Anchor=HudAnchor.Center,OffsetX=x,OffsetY=y,Width=w,Height=h,FontSize=17,
                Color="#FFFFFF",Background="#354457",Screen=screen,HiddenAtStart=true,FocusPolicy=focus};
            buttons.Add(item);return item;
        }
        var prompt=Button(L("Мастерская: ","Workshop: ")+Name(entity.Name,32),0,180,360,42,HudFocusPolicy.HideWhileModal);
        var heading=Text(L("Мастерская: ","Workshop: ")+Name(entity.Name,40),0,-230,840,36,23);
        var status=Text(Ready,0,190,850,40,17);
        var close=Button(L("Закрыть","Close"),0,238,200,35);
        var rows=new List<CraftStationRow>();
        for(int i=0;i<count;i++)
        {
            var recipe=settings.Recipes[i];double y=-154+i*90;
            var icon=new HudImage{Id=Guid.NewGuid(),Text=recipe.Output.Name,AssetPath=recipe.Output.Icon,Anchor=HudAnchor.Center,OffsetX=-394,
                OffsetY=y,Width=64,Height=64,Color="#FFFFFF",FontSize=16,Screen=screen,HiddenAtStart=true,FocusPolicy=HudFocusPolicy.ModalPanelMember};images.Add(icon);
            var stock=Text(Name(recipe.Output.Name,24)+" × "+recipe.Amount+"\n"+L("В наличии: ","Owned: "),-236,y,226,60,17,recipe.Output.QuantityKey);
            var materials=recipe.Inputs.Select((input,j)=>Text(Name(input.Item.Name,26)+" × "+input.Amount+" / "+L("есть: ","have: "),
                66,y-25+j*22,352,21,15,input.Item.QuantityKey).Id).ToArray();
            Guid? gate=recipe.Requirement is {} requirement?Text(Name(requirement.Caption,54),66,y+41,352,20,13).Id:null;
            var craft=Button(L("Создать","Craft"),348,y,160,40);
            rows.Add(new(recipe,icon.Id,stock.Id,materials,gate,craft.Id));
        }
        var result=hud with{Texts=texts.ToArray(),Images=images.ToArray(),Buttons=buttons.ToArray()};
        HudLayout.Validate(result);
        return new(SceneHud.Write(scene,result),owner,settings,prompt.Id,close.Id,heading.Id,status.Id,rows.ToArray());
    }
    internal static Prepared Prepare(CraftStationPlan plan,ForgeSceneManifest[] catalog,SceneGraphSource? source)
    {
        var draft=QuestJournalAuthoring.MakeDraft(plan.Scene,catalog,source);var baseline=draft.Document;
        Guid entry=draft.InsertCraftStation(plan);_=draft.Compile();SceneHud.ValidateBindings(plan.Scene,draft.Document);
        return new(draft,baseline,entry,draft.Document);
    }
    /// <summary>Reject saving an incomplete generated station after an Undo or hand-edit of its routes.
    /// Editor coordinates and notes may be customized, but every generated executable identity and edge must remain intact.</summary>
    internal static void RequireActions(GraphDocument graph,Prepared prepared)
    {
        var old=prepared.Baseline.Nodes.Select(n=>n.Id).ToHashSet();
        var expected=prepared.Expected.Nodes.Where(n=>!old.Contains(n.Id)).ToArray();
        var ids=expected.Select(n=>n.Id).ToHashSet();var actual=graph.Nodes.ToDictionary(n=>n.Id);
        if(expected.Any(n=>!actual.TryGetValue(n.Id,out var current)||current.NodeTypeId!=n.NodeTypeId||current.NodeVersion!=n.NodeVersion||
            current.Properties.Count!=n.Properties.Count||n.Properties.Any(p=>!current.Properties.TryGetValue(p.Key,out var value)||value.GetRawText()!=p.Value.GetRawText()))||
            !prepared.Expected.Connections.Where(e=>ids.Contains(e.FromNodeId)||ids.Contains(e.ToNodeId)).ToHashSet()
                .SetEquals(graph.Connections.Where(e=>ids.Contains(e.FromNodeId)||ids.Contains(e.ToNodeId))))throw Unavailable();
        var expectedOwners=SceneGraphDraft.ObjectRuleOwners(prepared.Expected);
        var actualOwners=SceneGraphDraft.ObjectRuleOwners(graph);
        if(ids.Any(id=>expectedOwners.GetValueOrDefault(id)!=actualOwners.GetValueOrDefault(id)))throw Unavailable();
        var oldVars=prepared.Baseline.Variables.Select(v=>v.Id).ToHashSet();
        foreach(var v in prepared.Expected.Variables.Where(v=>!oldVars.Contains(v.Id)))
        {
            var current=graph.Variables.SingleOrDefault(x=>x.Id==v.Id);
            if(current is null||current.DataType!=v.DataType||current.Exposed!=v.Exposed||
                current.DefaultValue?.GetRawText()!=v.DefaultValue?.GetRawText())throw Unavailable();
        }
        foreach(var e in prepared.Expected.Events.Where(e=>ids.Contains(e.EntryNodeId)))
            if(graph.Events.Count(x=>x.Id==e.Id&&x.EntryNodeId==e.EntryNodeId&&x.EventTypeId==e.EventTypeId)==0)throw Unavailable();
    }
}

internal sealed partial class SceneGraphDraft
{
    /// <summary>Generate ordinary owned routes. Every ingredient and output guard executes before any subtraction.</summary>
    internal Guid InsertCraftStation(CraftStationPlan plan)
    {
        if(!plan.Settings.IsValid||!plan.Rows.Select(r=>r.Recipe).SequenceEqual(plan.Settings.Recipes)||
            !_triggers.Contains(plan.Owner)||!_sceneEntities.Contains(plan.Owner)||!plan.Buttons.All(_sceneButtons.Contains)||
            !plan.PanelElements.Append(plan.Prompt).All(_hudElements.Contains)||!_hudTexts.Contains(plan.Status)||
            Document.Nodes.Any(n=>((n.NodeTypeId is GraphNodeTypes.TriggerEnter or GraphNodeTypes.TriggerExit or GraphNodeTypes.SensorEnter or GraphNodeTypes.SensorExit)&&
                ReadId(n,"entity_id")==plan.Owner)||(n.NodeTypeId==GraphNodeTypes.UiClick&&ReadId(n,"button_id") is Guid b&&plan.Buttons.Contains(b))))
            throw CraftStationAuthoring.Unavailable();
        var next=CreateIsolatedDraft();double y=Math.Max(50,Document.Nodes.Select(n=>n.Position.Y).DefaultIfEmpty(0).Max()+320);
        var roots=new List<Guid>();
        string L(string ru,string en)=>CraftStationAuthoring.L(ru,en);
        Guid Local(string prefix)
        {
            string root=prefix+" "+plan.Owner.ToString("N")[..8],name=root;
            for(int i=2;next.Document.Variables.Any(v=>v.Name.Equals(name,StringComparison.OrdinalIgnoreCase));i++)name=root+" "+i;
            return next.AddVariable(name,0);
        }
        Guid near=Local("Craft near"),open=Local("Craft open");
        Guid Node(string type,int col,string text="",Guid? id=null,int value=0,bool visible=true,string? operation=null)
        {
            if(y>99500)throw CraftStationAuthoring.Unavailable();
            Guid n=next.AddNode(type,40+col*290,y);
            if(type!=GraphNodeTypes.End)next.SetProperties(n,text,id,value,visible:visible,sessionOperation:operation);
            return n;
        }
        Guid Event(string type,Guid id){var n=Node(type,0,id:id);roots.Add(n);return n;}
        Guid Set(Guid id,int value,int col)=>Node(GraphNodeTypes.SetInt,col,id:id,value:value);
        Guid Is(Guid id,int value,int col)=>Node(GraphNodeTypes.BranchIntEq,col,id:id,value:value);
        Guid Show(Guid id,bool visible,int col)=>Node(GraphNodeTypes.SetHudVisible,col,id:id,visible:visible);
        void Link(Guid from,string port,Guid to)=>next.Connect(from,port,to);
        void Chain(params Guid[] ids){for(int i=1;i<ids.Length;i++)Link(ids[i-1],"out",ids[i]);}
        Guid end=Node(GraphNodeTypes.End,30);y+=250;
        Guid Notice(string text,int col){Guid n=Node(GraphNodeTypes.SetHudText,col,text,plan.Status);Chain(n,end);return n;}
        Guid hide=Set(open,0,0),tail=hide;int column=1;
        foreach(Guid id in plan.PanelElements){var n=Show(id,false,column++);Chain(tail,n);tail=n;}
        var closeNear=Is(near,1,column++);Chain(tail,closeNear);
        Guid promptOn=Show(plan.Prompt,true,column),promptOff=Show(plan.Prompt,false,column+1);
        Link(closeNear,"true",promptOn);Link(closeNear,"false",promptOff);Chain(promptOn,end);Chain(promptOff,end);y+=250;
        var entry=Event(GraphNodeTypes.TriggerEnter,plan.Owner);var closed=Is(open,0,2);
        Chain(entry,Set(near,1,1),closed);Link(closed,"true",promptOn);Link(closed,"false",end);y+=250;
        var exit=Event(GraphNodeTypes.TriggerExit,plan.Owner);Chain(exit,Set(near,0,1),hide);y+=250;
        var prompt=Event(GraphNodeTypes.UiClick,plan.Prompt);var inZone=Is(near,1,1);var isClosed=Is(open,0,2);
        Chain(prompt,inZone);Link(inZone,"false",end);Link(inZone,"true",isClosed);Link(isClosed,"false",end);
        var opening=Set(open,1,3);Link(isClosed,"true",opening);tail=Show(plan.Prompt,false,4);Chain(opening,tail);column=5;
        foreach(Guid id in plan.PanelElements){var n=Show(id,true,column++);Chain(tail,n);tail=n;}
        Chain(tail,Notice(CraftStationAuthoring.Ready,column));y+=250;
        var close=Event(GraphNodeTypes.UiClick,plan.Close);var opened=Is(open,1,1);Chain(close,opened);
        Link(opened,"true",hide);Link(opened,"false",end);y+=250;
        foreach(var row in plan.Rows)
        {
            var recipe=row.Recipe;var button=Event(GraphNodeTypes.UiClick,row.Craft);var closeEnough=Is(near,1,1);var active=Is(open,1,2);
            Chain(button,closeEnough);Link(closeEnough,"false",end);Link(closeEnough,"true",active);Link(active,"false",end);
            Guid prior=active;string port="true";int col=3;
            void Guard(string key,int amount,string op,string message)
            {
                var node=Node(GraphNodeTypes.BranchSessionInt,col++,key,value:amount,operation:op);
                Link(prior,port,node);Link(node,"false",Notice(message,col));prior=node;port="true";y+=250;
            }
            if(recipe.Requirement is {} gate)Guard(gate.Key,gate.Minimum,"ge",gate.Denied);
            foreach(var input in recipe.Inputs)Guard(input.Item.QuantityKey,input.Amount,"ge",L("Недостаточно: ","Not enough: ")+input.Item.Name+" × "+input.Amount);
            Guard(recipe.Output.QuantityKey,0,"ge",L("Некорректный остаток результата.","Invalid output stock."));
            Guard(recipe.Output.QuantityKey,(recipe.Output.Capacity??int.MaxValue)-recipe.Amount,"le",L("Нет места для результата.","Not enough output capacity."));
            foreach(var input in recipe.Inputs)
            {
                var spend=Node(GraphNodeTypes.CommandSessionInt,col++,input.Item.QuantityKey,value:input.Amount,operation:"subtract");
                Link(prior,port,spend);prior=spend;port="out";
            }
            var give=Node(GraphNodeTypes.CommandSessionInt,col++,recipe.Output.QuantityKey,value:recipe.Amount,operation:"add");
            Link(prior,port,give);Chain(give,Notice(L("Создано: ","Crafted: ")+recipe.Output.Name+" × "+recipe.Amount,col));y+=250;
        }
        var owned=WithObjectRuleOwners(next.Document,roots.Select(id=>new KeyValuePair<Guid,Guid>(id,plan.Owner)));
        _=CreateIsolatedDraft(owned).Compile();Change(owned);return entry;
    }
}
