using System.Text.Json;
using ProjectForge.GameUI;
using ProjectForge.VisualLogic;

namespace ProjectForge.Editor;

/// <summary>Exact mutable literals of one generated recipe transaction, including coupled captions.</summary>
internal sealed record CraftStationIngredientEdit(Guid Check,Guid Spend,Guid Notice);
internal sealed record CraftStationRecipeEdit(CraftStationRow Row,CraftStationIngredientEdit[] Inputs,Guid Capacity,Guid Give,
    Guid Success,Guid? GateCheck,Guid? GateNotice);
internal sealed record CraftStationEditShape(GraphDocument Source,CraftStationPlan Plan,CraftStationRecipeEdit[] Rows,Guid Entry,HashSet<Guid> Nodes)
{
    internal CraftStationSettings Settings=>Plan.Settings;
    internal bool Accepts(CraftStationSettings settings)=>CraftStationEdit.SameIdentity(Settings,settings);
    internal bool Matches(CraftStationSettings settings)=>CraftStationEdit.SameValues(Settings,settings);
}
internal sealed record CraftStationEditResult(CraftStationPlan Plan,SceneGraphDraft Draft,GraphDocument Baseline,GraphDocument Expected,Guid Entry);

internal static class CraftStationEdit
{
    internal static InvalidOperationException Unavailable()=>new(ProjectItems.L(
        "Мастерская изменена вручную либо потеряла исходные связи. Откройте её граф для произвольных изменений.",
        "The workshop has manual changes or missing original links. Open its graph for arbitrary edits."));
    private static void Require(bool ok){if(!ok)throw Unavailable();}
    private static string Word(GraphNode n,string field)=>n.Properties[field].ValueKind==JsonValueKind.String?
        n.Properties[field].GetString()??throw Unavailable():throw Unavailable();
    private static Guid Id(GraphNode n,string field)=>SceneGraphDraft.ReadId(n,field)??throw Unavailable();
    private static int Num(GraphNode n,string field)=>n.Properties[field].ValueKind==JsonValueKind.Number&&
        n.Properties[field].TryGetInt32(out int value)?value:throw Unavailable();
    private static bool Text(string actual,string ru,string en)=>actual==ru||actual==en;
    private static string Name(string value,int limit)=>value.Length<=limit?value:value[..(char.IsHighSurrogate(value[limit-1])?limit-1:limit)]+"…";
    private static string Ready(bool en)=>en?"Choose a recipe. Materials are spent only on success.":"Выберите рецепт. Материалы списываются только при успешном создании.";
    private static string Denied(SharedValueRequirement req,bool en)=>(en?"Requirement not met: ":"Требование не выполнено: ")+req.Caption;
    private static string Missing(CraftIngredient input,bool en)=>(en?"Not enough: ":"Недостаточно: ")+input.Item.Name+" × "+input.Amount;
    private static string Success(CraftStationRecipe recipe,bool en)=>(en?"Crafted: ":"Создано: ")+recipe.Output.Name+" × "+recipe.Amount;
    private static string Stock(CraftStationRecipe recipe,bool en)=>Name(recipe.Output.Name,24)+" × "+recipe.Amount+"\n"+(en?"Owned: ":"В наличии: ");
    private static string Material(CraftIngredient input,bool en)=>Name(input.Item.Name,26)+" × "+input.Amount+" / "+(en?"have: ":"есть: ");

    internal static bool SameIdentity(CraftStationSettings old,CraftStationSettings next)=>next.IsValid&&
        old.Recipes.Length==next.Recipes.Length&&old.Recipes.Zip(next.Recipes).All(p=>p.First.Output==p.Second.Output&&
            p.First.Inputs.Select(i=>i.Item).SequenceEqual(p.Second.Inputs.Select(i=>i.Item))&&
            p.First.Requirement?.Key==p.Second.Requirement?.Key);
    internal static bool SameValues(CraftStationSettings old,CraftStationSettings next)=>SameIdentity(old,next)&&
        old.Recipes.Zip(next.Recipes).All(p=>p.First.Amount==p.Second.Amount&&p.First.Inputs.Select(i=>i.Amount).SequenceEqual(p.Second.Inputs.Select(i=>i.Amount))&&
            p.First.Requirement==p.Second.Requirement);

    /// <summary>Recover the actual guarded state machine, ordered recipe rows and every incident wire.
    /// No label, note or coordinate is used to infer which recipe a button executes.</summary>
    internal static CraftStationEditShape? Recognize(ForgeSceneManifest scene,GraphDocument? graph,Guid owner,IReadOnlyList<ForgeItemDefinition> items)
    {
        if(graph is null)return null;
        try
        {
            Guid player=ScenePlayer.Read(scene).Id??throw Unavailable();
            var actor=scene.Entities.Single(e=>e.Id==player&&e.Enabled);
            var entity=scene.Entities.Single(e=>e.Id==owner&&e.Enabled);
            var zone=SceneTriggerZone2D.Read(entity) is {} independent?independent.SensorShape():ObjectiveGateSettings.PassiveShape(entity);
            Require(owner!=player&&entity.PrefabInstance is null&&SceneBox2D.Read(actor) is {IsTrigger:false} body&&
                zone is {} sensor&&body.CanCollide(sensor));
            var hud=SceneHud.Read(scene);string screen=CraftStationAuthoring.Screen(owner);
            var members=SceneHud.Elements(scene).Where(t=>t.Screen==screen).ToArray();
            Require(members.Length>0&&members.All(t=>t.HiddenAtStart&&t.ShowKey is null&&t.ShowValue==0&&t.QuestReference is null&&
                t.StateLabels is null&&t.StateGateKey is null&&t.StateGateLabel is null&&t.UnknownStateLabel is null)&&
                members.Select(t=>t.Id).Distinct().Count()==members.Length);
            var memberIds=members.Select(t=>t.Id).ToHashSet();
            var nodes=graph.Nodes.ToDictionary(n=>n.Id);var outgoing=graph.Connections.ToLookup(e=>e.FromNodeId);
            var owned=new HashSet<Guid>();var edges=new HashSet<GraphConnection>();var eventNodes=new HashSet<Guid>();
            var owners=SceneGraphDraft.ObjectRuleOwners(graph);
            GraphNode Own(GraphNode n,string type,params string[] fields)
            {
                Require(owned.Add(n.Id)&&n.NodeVersion==1&&n.NodeTypeId==type&&
                    n.Properties.Keys.ToHashSet(StringComparer.Ordinal).SetEquals(fields)&&
                    n.Ports is {} ports&&ports.SequenceEqual(GraphNodeTypes.Ports(type)));return n;
            }
            GraphNode Next(GraphNode n,string port="out")
            {
                var links=outgoing[n.Id].Where(e=>e.FromPortId==port).Take(2).ToArray();
                Require(links.Length==1&&links[0].ToPortId=="in");edges.Add(links[0]);return nodes[links[0].ToNodeId];
            }
            GraphNode Yes(GraphNode n)=>Next(n,"true");
            GraphNode No(GraphNode n)=>Next(n,"false");
            GraphNode Event(string type,string field,Guid id)
            {
                var n=Own(graph.Nodes.Single(n=>n.NodeTypeId==type&&SceneGraphDraft.ReadId(n,field)==id),type,field);
                var registered=graph.Events.Where(e=>e.EntryNodeId==n.Id).Take(2).ToArray();
                Require(registered.Length==1&&registered[0].EventTypeId==type&&registered[0].PayloadParameters is {Length:0}&&
                    owners.GetValueOrDefault(n.Id)==owner&&eventNodes.Add(n.Id));return n;
            }
            GraphNode Local(GraphNode n,string type,Guid id,int amount)
            {Own(n,type,"variable_id","value");Require(Id(n,"variable_id")==id&&Num(n,"value")==amount);return n;}
            void Private(Guid id)
            {
                var v=graph.Variables.Single(v=>v.Id==id);Require(v.DataType=="Int32"&&v.Exposed!=true&&v.DefaultValue is {} value&&
                    value.ValueKind==JsonValueKind.Number&&value.TryGetInt32(out int initial)&&initial==0);
            }
            GraphNode Visible(GraphNode n,Guid id,bool shown)
            {
                Own(n,GraphNodeTypes.SetHudVisible,"element_id","visible");Require(Id(n,"element_id")==id&&
                    n.Properties["visible"].ValueKind==(shown?JsonValueKind.True:JsonValueKind.False));return n;
            }
            var enter=Event(GraphNodeTypes.TriggerEnter,"entity_id",owner);var nearSet=Next(enter);
            Guid near=Id(nearSet,"variable_id");Private(near);Local(nearSet,GraphNodeTypes.SetInt,near,1);
            var closed=Next(nearSet);Guid open=Id(closed,"variable_id");Private(open);Require(near!=open);Local(closed,GraphNodeTypes.BranchIntEq,open,0);
            var end=Own(No(closed),GraphNodeTypes.End);Require(!outgoing[end.Id].Any());
            void End(GraphNode n)=>Require(n.Id==end.Id);
            var promptOn=Yes(closed);Guid prompt=Id(promptOn,"element_id");Visible(promptOn,prompt,true);End(Next(promptOn));
            var promptButton=hud.Buttons.Single(b=>b.Id==prompt);
            Require(promptButton.Binding is null&&!promptButton.DisabledAtStart&&promptButton.FocusPolicy==HudFocusPolicy.HideWhileModal&&
                Text(promptButton.Text,"Мастерская: "+Name(entity.Name,32),"Workshop: "+Name(entity.Name,32)));
            var exit=Event(GraphNodeTypes.TriggerExit,"entity_id",owner);
            var exitSet=Local(Next(exit),GraphNodeTypes.SetInt,near,0);
            var hide=Local(Next(exitSet),GraphNodeTypes.SetInt,open,0);var cursor=Next(hide);var panel=new List<Guid>();
            while(cursor.NodeTypeId==GraphNodeTypes.SetHudVisible)
            {
                Guid id=Id(cursor,"element_id");Require(id!=prompt&&memberIds.Contains(id)&&!panel.Contains(id)&&panel.Count<members.Length);
                panel.Add(id);cursor=Next(Visible(cursor,id,false));
            }
            var closeNear=Local(cursor,GraphNodeTypes.BranchIntEq,near,1);Require(Yes(closeNear).Id==promptOn.Id);
            var promptOff=Visible(No(closeNear),prompt,false);End(Next(promptOff));
            Require(panel.Count>=7&&panel.Append(prompt).ToHashSet().SetEquals(memberIds)&&
                members.Where(t=>t.Id!=prompt).All(t=>t.FocusPolicy==HudFocusPolicy.ModalPanelMember));
            Guid heading=panel[^3],status=panel[^2],close=panel[^1];
            var headingText=hud.Texts.Single(t=>t.Id==heading);var statusText=hud.Texts.Single(t=>t.Id==status);
            var closeButton=hud.Buttons.Single(b=>b.Id==close);
            Require(headingText.Binding is null&&Text(headingText.Text,"Мастерская: "+Name(entity.Name,40),"Workshop: "+Name(entity.Name,40))&&
                statusText.Binding is null&&Text(statusText.Text,Ready(false),Ready(true))&&
                closeButton.Binding is null&&!closeButton.DisabledAtStart&&Text(closeButton.Text,"Закрыть","Close"));
            Guid Notice(GraphNode n,string ru,string en)
            {Own(n,GraphNodeTypes.SetHudText,"element_id","text");Require(Id(n,"element_id")==status&&Text(Word(n,"text"),ru,en));End(Next(n));return n.Id;}
            var click=Event(GraphNodeTypes.UiClick,"button_id",prompt);
            var inZone=Local(Next(click),GraphNodeTypes.BranchIntEq,near,1);End(No(inZone));
            var isClosed=Local(Yes(inZone),GraphNodeTypes.BranchIntEq,open,0);End(No(isClosed));
            var opening=Local(Yes(isClosed),GraphNodeTypes.SetInt,open,1);
            cursor=Next(Visible(Next(opening),prompt,false));
            foreach(Guid id in panel)cursor=Next(Visible(cursor,id,true));
            _=Notice(cursor,Ready(false),Ready(true));
            var closeClick=Event(GraphNodeTypes.UiClick,"button_id",close);
            var opened=Local(Next(closeClick),GraphNodeTypes.BranchIntEq,open,1);End(No(opened));Require(Yes(opened).Id==hide.Id);

            GraphNode Shared(GraphNode n,string type,string key,string op,int amount)
            {Own(n,type,"key","operation","value");Require(Word(n,"key")==key&&Word(n,"operation")==op&&Num(n,"value")==amount);return n;}
            GraphNode Branch(GraphNode n,string key,string op,int amount)=>Shared(n,GraphNodeTypes.BranchSessionInt,key,op,amount);
            GraphNode Command(GraphNode n,string key,string op,int amount)=>Shared(n,GraphNodeTypes.CommandSessionInt,key,op,amount);
            ForgeItemDefinition BoundItem(HudText text)
            {
                Require(text.Binding is {Source:HudValueSource.SessionInt,VariableId:null,SessionKey:not null});
                return items.Single(i=>i.QuantityKey==text.Binding!.SessionKey);
            }
            var rows=new List<CraftStationRecipeEdit>();int index=0,limit=panel.Count-3;
            while(index<limit)
            {
                Require(rows.Count<4);
                var materials=new List<HudText>();
                while(index<limit&&hud.Texts.SingleOrDefault(t=>t.Id==panel[index]) is {} text&&text.Binding is not null)
                {Require(materials.Count<3);materials.Add(text);index++;}
                Require(materials.Count>0&&index+3<=limit);
                Guid iconId=panel[index++],stockId=panel[index++],craftId=panel[index++];
                var icon=hud.Images.Single(t=>t.Id==iconId);var stock=hud.Texts.Single(t=>t.Id==stockId);
                var craft=hud.Buttons.Single(t=>t.Id==craftId);var output=BoundItem(stock);
                Require(icon.Binding is null&&icon.AssetPath==output.Icon&&icon.Text==output.Name&&craft.Binding is null&&
                    !craft.DisabledAtStart&&Text(craft.Text,"Создать","Craft"));
                HudText? gateText=null;
                if(index<limit&&hud.Texts.SingleOrDefault(t=>t.Id==panel[index]) is {} gateCandidate&&gateCandidate.Binding is null)
                {gateText=gateCandidate;index++;}
                var craftClick=Event(GraphNodeTypes.UiClick,"button_id",craft.Id);
                var nearCraft=Local(Next(craftClick),GraphNodeTypes.BranchIntEq,near,1);End(No(nearCraft));
                var active=Local(Yes(nearCraft),GraphNodeTypes.BranchIntEq,open,1);End(No(active));
                cursor=Yes(active);SharedValueRequirement? requirement=null;Guid? gateCheck=null,gateNotice=null;
                if(gateText is not null)
                {
                    requirement=new(Word(cursor,"key"),Num(cursor,"value"));Require(requirement.IsValid);
                    Branch(cursor,requirement.Key,"ge",requirement.Minimum);
                    Require(gateText.Text==Name(requirement.Caption,54));
                    gateCheck=cursor.Id;gateNotice=Notice(No(cursor),Denied(requirement,false),Denied(requirement,true));cursor=Yes(cursor);
                }
                var inputs=new List<CraftIngredient>();var checks=new List<(Guid Check,Guid Notice)>();
                foreach(var material in materials)
                {
                    var item=BoundItem(material);var input=new CraftIngredient(item,Num(cursor,"value"));Require(input.IsValid);
                    Branch(cursor,item.QuantityKey,"ge",input.Amount);
                    Require(Text(material.Text,Material(input,false),Material(input,true)));
                    checks.Add((cursor.Id,Notice(No(cursor),Missing(input,false),Missing(input,true))));inputs.Add(input);cursor=Yes(cursor);
                }
                var nonnegative=Branch(cursor,output.QuantityKey,"ge",0);
                _=Notice(No(nonnegative),"Некорректный остаток результата.","Invalid output stock.");
                var capacity=Yes(nonnegative);long amount=(long)(output.Capacity??int.MaxValue)-Num(capacity,"value");
                Require(amount is >=1 and <=1_000_000);int count=(int)amount;
                Branch(capacity,output.QuantityKey,"le",(output.Capacity??int.MaxValue)-count);
                _=Notice(No(capacity),"Нет места для результата.","Not enough output capacity.");
                var fields=new List<CraftStationIngredientEdit>();cursor=Yes(capacity);
                for(int i=0;i<inputs.Count;i++)
                {
                    var input=inputs[i];var spend=Command(cursor,input.Item.QuantityKey,"subtract",input.Amount);
                    fields.Add(new(checks[i].Check,spend.Id,checks[i].Notice));cursor=Next(spend);
                }
                var give=Command(cursor,output.QuantityKey,"add",count);
                var recipe=new CraftStationRecipe(inputs.ToArray(),output,count,requirement);Require(recipe.IsValid&&Text(stock.Text,Stock(recipe,false),Stock(recipe,true)));
                Guid success=Notice(Next(give),Success(recipe,false),Success(recipe,true));
                rows.Add(new(new(recipe,icon.Id,stock.Id,materials.Select(m=>m.Id).ToArray(),gateText?.Id,craft.Id),
                    fields.ToArray(),capacity.Id,give.Id,success,gateCheck,gateNotice));
            }
            var settings=new CraftStationSettings(rows.Select(r=>r.Row.Recipe).ToArray());Require(index==limit&&settings.IsValid);
            var plan=new CraftStationPlan(scene,owner,settings,prompt,close,heading,status,rows.Select(r=>r.Row).ToArray());
            Require(plan.PanelElements.SequenceEqual(panel)&&graph.Connections.Where(e=>owned.Contains(e.FromNodeId)||owned.Contains(e.ToNodeId)).All(edges.Contains)&&
                graph.Events.Where(e=>owned.Contains(e.EntryNodeId)).Select(e=>e.EntryNodeId).ToHashSet().SetEquals(eventNodes)&&
                graph.Events.Count(e=>owned.Contains(e.EntryNodeId))==eventNodes.Count&&
                SceneGraphDraft.CraftStationOwnsPrivateState(graph,scene,owned,eventNodes,owner,near,open,memberIds));
            Require(!graph.Nodes.Any(n=>!owned.Contains(n.Id)&&(n.NodeTypeId is GraphNodeTypes.TriggerEnter or GraphNodeTypes.TriggerExit or GraphNodeTypes.SensorEnter or GraphNodeTypes.SensorExit)&&
                SceneGraphDraft.ReadId(n,"entity_id")==owner));
            return new(graph,plan,rows.ToArray(),enter.Id,owned);
        }
        catch(Exception e) when(e is InvalidOperationException or InvalidDataException or ArgumentException or KeyNotFoundException or
            IndexOutOfRangeException or OverflowException or FormatException or JsonException or GraphDiagnosticException){return null;}
    }

    internal static bool SourcesAvailable(CraftStationEditShape shape,ProjectSharedKeyReport report,IReadOnlyList<ForgeItemDefinition> items)=>
        shape.Settings.SourcesAvailable(report,items);

    /// <summary>Only replace captions whose current contents match the original generated recipe, preserving language and layout.</summary>
    internal static CraftStationPlan Preview(CraftStationEditShape shape,CraftStationSettings settings)
    {
        Require(shape.Accepts(settings));var hud=SceneHud.Read(shape.Plan.Scene);var labels=new Dictionary<Guid,string>();
        HudText TextBy(Guid id)=>hud.Texts.Single(t=>t.Id==id);
        var rows=shape.Rows.Select((r,i)=>{
            var old=r.Row.Recipe;var next=settings.Recipes[i];var stock=TextBy(r.Row.Stock);
            labels.Add(stock.Id,Stock(next,stock.Text==Stock(old,true)));
            for(int j=0;j<r.Row.Materials.Length;j++)
            {
                var text=TextBy(r.Row.Materials[j]);labels.Add(text.Id,Material(next.Inputs[j],text.Text==Material(old.Inputs[j],true)));
            }
            if(r.Row.Gate is Guid gate&&next.Requirement is {} requirement)labels.Add(gate,Name(requirement.Caption,54));
            return r.Row with{Recipe=next};
        }).ToArray();
        var scene=SceneHud.Write(shape.Plan.Scene,hud with{Texts=hud.Texts.Select(t=>labels.TryGetValue(t.Id,out var text)&&t.Text!=text?
            t with{Text=text}:t).ToArray()});
        return shape.Plan with{Scene=scene,Settings=settings,Rows=rows};
    }

    internal static CraftStationEditResult Apply(CraftStationEditShape shape,CraftStationSettings settings,ForgeSceneManifest[] catalog,IReadOnlyList<ForgeItemDefinition> items)
    {
        Require(shape.Accepts(settings));var verified=Recognize(shape.Plan.Scene,shape.Source,shape.Plan.Owner,items)??throw Unavailable();
        Require(verified.Accepts(settings)&&verified.Entry==shape.Entry&&verified.Nodes.SetEquals(shape.Nodes));shape=verified;
        var plan=Preview(shape,settings);var replacements=new Dictionary<Guid,GraphNode>();
        GraphNode Original(Guid id)=>shape.Source.Nodes.Single(n=>n.Id==id);
        void Number(Guid id,int amount)
        {var n=Original(id);if(Num(n,"value")!=amount)replacements.Add(id,n with{Properties=new(n.Properties){["value"]=JsonSerializer.SerializeToElement(amount)}});}
        void Caption(Guid id,string text)
        {var n=Original(id);if(Word(n,"text")!=text)replacements.Add(id,n with{Properties=new(n.Properties){["text"]=JsonSerializer.SerializeToElement(text)}});}
        for(int i=0;i<shape.Rows.Length;i++)
        {
            var row=shape.Rows[i];var old=row.Row.Recipe;var next=settings.Recipes[i];
            for(int j=0;j<row.Inputs.Length;j++)
            {
                var field=row.Inputs[j];var input=next.Inputs[j];Number(field.Check,input.Amount);Number(field.Spend,input.Amount);
                Caption(field.Notice,Missing(input,Word(Original(field.Notice),"text")==Missing(old.Inputs[j],true)));
            }
            Number(row.Capacity,(next.Output.Capacity??int.MaxValue)-next.Amount);Number(row.Give,next.Amount);
            Caption(row.Success,Success(next,Word(Original(row.Success),"text")==Success(old,true)));
            if(row.GateCheck is Guid check&&row.GateNotice is Guid notice&&next.Requirement is {} req&&old.Requirement is {} prior)
            {Number(check,req.Minimum);Caption(notice,Denied(req,Word(Original(notice),"text")==Denied(prior,true)));}
        }
        var document=replacements.Count==0?shape.Source:shape.Source with{Nodes=shape.Source.Nodes.Select(n=>replacements.GetValueOrDefault(n.Id,n)).ToArray()};
        var post=Recognize(plan.Scene,document,plan.Owner,items)??throw Unavailable();
        Require(post.Matches(settings)&&post.Entry==shape.Entry&&post.Nodes.SetEquals(shape.Nodes));
        var draft=QuestJournalAuthoring.MakeDraft(plan.Scene,catalog,new(shape.Source,GraphJson.Serialize(shape.Source)));
        SceneHud.ValidateBindings(plan.Scene,document);draft.ApplyCraftStationDocument(shape.Source,document);
        return new(plan,draft,shape.Source,document,shape.Entry);
    }

    internal static void RequireActions(GraphDocument document,CraftStationEditResult result,IReadOnlyList<ForgeItemDefinition> items)
    {
        var actual=Recognize(result.Plan.Scene,document,result.Plan.Owner,items)??throw Unavailable();
        var expected=Recognize(result.Plan.Scene,result.Expected,result.Plan.Owner,items)??throw Unavailable();
        var nodes=document.Nodes.ToDictionary(n=>n.Id);
        Require(actual.Entry==expected.Entry&&actual.Matches(expected.Settings)&&actual.Nodes.SetEquals(expected.Nodes)&&
            actual.Plan.PanelElements.SequenceEqual(expected.Plan.PanelElements)&&actual.Plan.Prompt==expected.Plan.Prompt&&
            result.Expected.Nodes.Where(n=>expected.Nodes.Contains(n.Id)).All(n=>nodes.TryGetValue(n.Id,out var current)&&
                current.NodeTypeId==n.NodeTypeId&&current.NodeVersion==n.NodeVersion&&current.Properties.Count==n.Properties.Count&&
                n.Properties.All(p=>current.Properties.TryGetValue(p.Key,out var value)&&value.GetRawText()==p.Value.GetRawText()))&&
            result.Expected.Connections.Where(e=>expected.Nodes.Contains(e.FromNodeId)||expected.Nodes.Contains(e.ToNodeId)).ToHashSet()
                .SetEquals(document.Connections.Where(e=>expected.Nodes.Contains(e.FromNodeId)||expected.Nodes.Contains(e.ToNodeId)))&&
            result.Expected.Events.Where(e=>expected.Nodes.Contains(e.EntryNodeId)).Select(e=>(e.Id,e.EntryNodeId,e.EventTypeId,e.Name)).ToHashSet()
                .SetEquals(document.Events.Where(e=>expected.Nodes.Contains(e.EntryNodeId)).Select(e=>(e.Id,e.EntryNodeId,e.EventTypeId,e.Name))));
    }
}

internal sealed partial class SceneGraphDraft
{
    internal static bool CraftStationOwnsPrivateState(GraphDocument graph,ForgeSceneManifest scene,HashSet<Guid> owned,HashSet<Guid> events,
        Guid owner,Guid near,Guid open,HashSet<Guid> hud)
    {
        if(!TryReadObjectRuleOwners(graph,out var owners)||!owners.Keys.Where(owned.Contains).ToHashSet().SetEquals(events)||
            events.Any(id=>owners.GetValueOrDefault(id)!=owner)||ParameterOwners(graph).Keys.Any(id=>id==near||id==open)||
            ReadLinks(graph).Any(link=>link.Nodes.Values.Any(owned.Contains)||link.Defaults?.Values.Any(v=>v.Local==near||v.Local==open)==true)||
            SceneHud.Elements(scene).Any(t=>t.Binding is {Source:HudValueSource.GraphInt,VariableId:var id}&&(id==near||id==open)))return false;
        var reserved=hud.Concat(owned).Append(near).Append(open).ToHashSet();
        bool References(JsonElement value)=>value.ValueKind switch
        {
            JsonValueKind.String=>Guid.TryParse(value.GetString(),out Guid id)&&reserved.Contains(id),
            JsonValueKind.Array=>value.EnumerateArray().Any(References),
            JsonValueKind.Object=>value.EnumerateObject().Any(p=>References(p.Value)),_=>false
        };
        return !graph.Nodes.Any(n=>!owned.Contains(n.Id)&&n.Properties.Values.Any(References))&&
            !graph.Functions.Any(References)&&!graph.ExposedParameters.Any(References);
    }

    internal void ApplyCraftStationDocument(GraphDocument source,GraphDocument document)
    {
        if(!ReferenceEquals(source,Document))throw CraftStationEdit.Unavailable();
        _=CreateIsolatedDraft(document).Compile();if(!ReferenceEquals(source,document))Change(document);
    }
}
