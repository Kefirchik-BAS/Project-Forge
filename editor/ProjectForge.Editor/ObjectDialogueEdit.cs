using ProjectForge.VisualLogic;
using System.Text.Json;

namespace ProjectForge.Editor;

/// <summary>Recognized ordinary dialogue graph. Its existing page, reply, effect, event and HUD identities survive an edit.</summary>
internal sealed record ObjectDialogueEditShape(GraphDocument Source,Guid Owner,Guid Entry,DialoguePlan Initial,Guid Caption,
    Guid? Condition,Guid? Close,Guid[] Pages,ObjectDialogueEditPage[] Rows)
{
    internal bool Accepts(DialoguePlan plan)
    {
        try{plan.Check();}catch(InvalidOperationException){return false;}
        return plan.Pages.Count==Rows.Length&&(Condition.HasValue==(plan.Condition.Length>0))&&
            (!Close.HasValue||plan.Pages.SelectMany(p=>p.Answers).Any(a=>a.Next==0))&&
            plan.Pages.Select((p,i)=>p.Answers.Count==Rows[i].Answers.Length&&p.Answers.Select((a,j)=>
                a.Actions.Count==Rows[i].Answers[j].Effects.Length&&(a.Next!=0||Close.HasValue)).All(x=>x)).All(x=>x);
    }
}
internal sealed record ObjectDialogueEditPage(Guid CaptionNode,ObjectDialogueEditAnswer[] Answers);
internal sealed record ObjectDialogueEditAnswer(Guid LabelNode,Guid[] Effects,Guid DestinationEdge);

internal static class ObjectDialogueEdit
{
    /// <summary>Recognize only the complete known generated topology; customized or shared subgraphs stay in the regular graph editor.</summary>
    internal static ObjectDialogueEditShape? Recognize(ForgeSceneManifest scene,GraphDocument? graph,Guid owner)
    {
        if(graph is null)return null;
        try
        {
            void Require(bool ok){if(!ok)throw new InvalidDataException();}
            var nodes=graph.Nodes.ToDictionary(n=>n.Id);
            var visited=new HashSet<Guid>();var edges=new HashSet<Guid>();
            GraphNode One(IEnumerable<GraphNode> list)=>list.Take(2).ToArray() is [var n]?n:throw new InvalidDataException();
            GraphNode Shape(GraphNode n,string type,params string[] keys)
            {Require(n.NodeTypeId==type&&n.NodeVersion==1&&n.Properties.Keys.ToHashSet(StringComparer.Ordinal).SetEquals(keys));visited.Add(n.Id);return n;}
            GraphConnection Edge(GraphNode n,string port="out")
            {
                var links=graph.Connections.Where(e=>e.FromNodeId==n.Id&&e.FromPortId==port).Take(2).ToArray();
                Require(links.Length==1&&links[0].ToPortId=="in"&&nodes.ContainsKey(links[0].ToNodeId));
                edges.Add(links[0].Id);return links[0];
            }
            GraphNode Next(GraphNode n,string port="out")=>nodes[Edge(n,port).ToNodeId];
            Guid Ref(GraphNode n,string property)=>SceneGraphDraft.ReadId(n,property) is Guid id&&id!=Guid.Empty?id:throw new InvalidDataException();
            string Literal(GraphNode n,string property)=>n.Properties[property].ValueKind==JsonValueKind.String?
                n.Properties[property].GetString()??throw new InvalidDataException():throw new InvalidDataException();
            int Num(GraphNode n,string property)=>n.Properties[property].ValueKind==JsonValueKind.Number&&n.Properties[property].TryGetInt32(out int v)?v:throw new InvalidDataException();
            bool Flag(GraphNode n,string property)=>n.Properties[property].ValueKind is JsonValueKind.True or JsonValueKind.False?
                n.Properties[property].GetBoolean():throw new InvalidDataException();
            GraphNode Local(GraphNode n,string type,Guid variable,int value)
            {Shape(n,type,"variable_id","value");Require(Ref(n,"variable_id")==variable&&Num(n,"value")==value);return n;}
            GraphNode Visible(GraphNode n,Guid target,bool value)
            {Shape(n,GraphNodeTypes.SetHudVisible,"element_id","visible");Require(Ref(n,"element_id")==target&&Flag(n,"visible")==value);return n;}
            void Private(Guid variable)
            {
                var v=graph.Variables.Single(x=>x.Id==variable);
                Require(v.DataType=="Int32"&&v.Exposed!=true&&v.DefaultValue is {} value&&value.ValueKind==JsonValueKind.Number&&value.TryGetInt32(out int initial)&&initial==0);
            }
            var ownerMap=SceneGraphDraft.ObjectRuleOwners(graph);var owners=new HashSet<Guid>();
            GraphNode Event(string type,string property,Guid id)
            {
                var n=Shape(One(graph.Nodes.Where(n=>n.NodeTypeId==type&&SceneGraphDraft.ReadId(n,property)==id)),type,property);
                Require(ownerMap.GetValueOrDefault(n.Id)==owner&&graph.Events.Count(e=>e.EntryNodeId==n.Id)==1);
                owners.Add(n.Id);return n;
            }
            var hud=SceneHud.Read(scene);string screen="Dialogue "+owner.ToString("N");
            var texts=hud.Texts.Where(t=>t.Screen==screen).ToArray();var buttons=hud.Buttons.Where(b=>b.Screen==screen).ToArray();
            Require(texts.Length==1&&texts[0].HiddenAtStart&&buttons.Length is >=1 and <=10&&buttons.All(b=>b.HiddenAtStart));
            Guid caption=texts[0].Id;var buttonIds=buttons.Select(b=>b.Id).ToHashSet();
            // The generated scene uses only one caption and these buttons, no unrelated control on this screen.
            Require(SceneHud.Elements(scene).Count(e=>e.Screen==screen)==1+buttons.Length);
            var enter=Event(GraphNodeTypes.TriggerEnter,"entity_id",owner);var inSet=Shape(Next(enter),GraphNodeTypes.SetInt,"variable_id","value");
            Guid near=Ref(inSet,"variable_id");Private(near);Local(inSet,GraphNodeTypes.SetInt,near,1);
            var exit=Event(GraphNodeTypes.TriggerExit,"entity_id",owner);var outSet=Local(Next(exit),GraphNodeTypes.SetInt,near,0);
            var hideRoot=Shape(Next(outSet),GraphNodeTypes.SetInt,"variable_id","value");
            Guid stage=Ref(hideRoot,"variable_id");Require(stage!=near);Private(stage);Local(hideRoot,GraphNodeTypes.SetInt,stage,0);
            var opening=Next(inSet);Guid? prompt=null;GraphNode? end=null;
            void End(GraphNode n){Shape(n,GraphNodeTypes.End);if(end is null)end=n;else Require(end.Id==n.Id);}
            GraphNode? condition=null;string conditionKey="";int required=1;
            // Clicking a prompt or entering directly are both existing authoring modes.
            if(opening.NodeTypeId==GraphNodeTypes.SetHudVisible)
            {
                prompt=Ref(Shape(opening,GraphNodeTypes.SetHudVisible,"element_id","visible"),"element_id");
                Require(buttonIds.Contains(prompt.Value));Visible(opening,prompt.Value,true);End(Next(opening));
                var click=Event(GraphNodeTypes.UiClick,"button_id",prompt.Value);
                var inside=Local(Next(click),GraphNodeTypes.BranchIntEq,near,1);End(Next(inside,"false"));
                var idle=Local(Next(inside,"true"),GraphNodeTypes.BranchIntEq,stage,0);End(Next(idle,"false"));opening=Next(idle,"true");
            }
            if(opening.NodeTypeId==GraphNodeTypes.BranchSessionInt)
            {
                condition=Shape(opening,GraphNodeTypes.BranchSessionInt,"key","operation","value");
                Require(Literal(condition,"operation")=="eq");conditionKey=Literal(condition,"key");required=Num(condition,"value");
                End(Next(condition,"false"));opening=Next(condition,"true");
            }
            Local(opening,GraphNodeTypes.SetInt,stage,1);
            // The generator hides caption first, then replies in authored order and finally the prompt.
            var replies=new List<Guid>();var current=Next(Visible(Next(hideRoot),caption,false));
            while(current.NodeTypeId==GraphNodeTypes.SetHudVisible&&Ref(current,"element_id")!=prompt)
            {
                Guid id=Ref(current,"element_id");Require(buttonIds.Contains(id)&&!replies.Contains(id));
                Visible(current,id,false);replies.Add(id);current=Next(current);Require(replies.Count<=9);
            }
            Require(replies.Count>0&&replies.Count+(prompt.HasValue?1:0)==buttonIds.Count);
            if(prompt is Guid p)current=Next(Visible(current,p,false));End(current);
            // The stage variable uniquely identifies even an unreachable authored page; no raw layout guesses.
            var roots=graph.Nodes.Where(n=>n.NodeTypeId==GraphNodeTypes.SetInt&&SceneGraphDraft.ReadId(n,"variable_id")==stage&&
                n.Properties.TryGetValue("value",out var value)&&value.ValueKind==JsonValueKind.Number&&value.TryGetInt32(out int rank)&&rank>0)
                .OrderBy(n=>Num(n,"value")).ToArray();
            Require(roots.Length is >=1 and <=24&&roots[0].Id==opening.Id);
            var plan=new DialoguePlan{Condition=conditionKey,Required=required,Pages=[]};
            var rowNodes=new List<(Guid Caption,List<Guid> Labels)>();
            for(int i=0;i<roots.Length;i++)
            {
                var row=Local(roots[i],GraphNodeTypes.SetInt,stage,i+1);var cursor=Next(row);
                if(prompt is Guid p1)cursor=Next(Visible(cursor,p1,false));
                var textNode=Shape(cursor,GraphNodeTypes.SetHudText,"element_id","text");Require(Ref(textNode,"element_id")==caption);
                string text=Literal(textNode,"text");int split=text.IndexOf(" · ",StringComparison.Ordinal);
                var page=new DialoguePlan.Page{Speaker=split is >0 and <=64?text[..split]:"",Line=split is >0 and <=64?text[(split+3)..]:text,Answers=[]};
                cursor=Next(Visible(Next(textNode),caption,true));var labels=new List<Guid>();
                foreach(Guid id in replies)
                {
                    bool show=cursor.NodeTypeId==GraphNodeTypes.SetHudButtonText;
                    if(show)
                    {
                        Require(labels.Count==replies.IndexOf(id));var label=Shape(cursor,GraphNodeTypes.SetHudButtonText,"button_id","text");
                        Require(Ref(label,"button_id")==id);labels.Add(label.Id);page.Answers.Add(new(){Text=Literal(label,"text")});cursor=Next(label);
                    }
                    cursor=Next(Visible(cursor,id,show));
                }
                Require(labels.Count>0);End(cursor);rowNodes.Add((textNode.Id,labels));plan.Pages.Add(page);
            }
            Require(plan.Pages.Max(p2=>p2.Answers.Count)==replies.Count);
            Guid? close=null;
            void Close(GraphNode candidate)
            {
                if(close is Guid previous){Require(previous==candidate.Id);return;}
                Require(candidate.Id!=hideRoot.Id);close=candidate.Id;
                var c=Next(Local(candidate,GraphNodeTypes.SetInt,stage,0));
                foreach(Guid id in replies.Prepend(caption))c=Next(Visible(c,id,false));
                if(prompt is Guid p2)c=Next(Visible(c,p2,true));End(c);
            }
            var rows=rowNodes.Select(row=>new ObjectDialogueEditPage(row.Caption,new ObjectDialogueEditAnswer[row.Labels.Count])).ToArray();
            for(int slot=0;slot<replies.Count;slot++)
            {
                var click=Event(GraphNodeTypes.UiClick,"button_id",replies[slot]);
                var inside=Local(Next(click),GraphNodeTypes.BranchIntEq,near,1);End(Next(inside,"false"));
                var branch=Next(inside,"true");
                for(int i=0;i<roots.Length;i++)
                {
                    if(slot>=rows[i].Answers.Length)continue;
                    var test=Local(branch,GraphNodeTypes.BranchIntEq,stage,i+1);branch=Next(test,"false");
                    var edge=Edge(test,"true");var target=nodes[edge.ToNodeId];var action=plan.Pages[i].Answers[slot];var effects=new List<Guid>();
                    while(target.NodeTypeId==GraphNodeTypes.CommandSessionInt)
                    {
                        Require(effects.Count<6);Shape(target,GraphNodeTypes.CommandSessionInt,"key","operation","value");
                        action.Actions.Add(new(){Key=Literal(target,"key"),Operation=Literal(target,"operation"),Amount=Num(target,"value")});
                        effects.Add(target.Id);edge=Edge(target);target=nodes[edge.ToNodeId];
                    }
                    int idx=Array.FindIndex(roots,n=>n.Id==target.Id);
                    if(idx>=0)action.Next=idx+1;else Close(target);
                    rows[i].Answers[slot]=new(rowNodes[i].Labels[slot],effects.ToArray(),edge.Id);
                }
                End(branch);
            }
            // No extra flow, use of these two private locals, event owner or HUD use outside the recognized subgraph.
            Require(graph.Connections.Where(e=>visited.Contains(e.FromNodeId)||visited.Contains(e.ToNodeId)).All(e=>edges.Contains(e.Id)));
            Require(graph.Events.Where(e=>visited.Contains(e.EntryNodeId)).All(e=>owners.Contains(e.EntryNodeId)));
            Require(graph.Nodes.Where(n=>!visited.Contains(n.Id)).All(n=>
                !n.Properties.Any(p=>ContainsPrivate(p.Value))));
            bool ContainsPrivate(JsonElement value)=>value.ValueKind switch
            {
                JsonValueKind.String=>Guid.TryParse(value.GetString(),out Guid id)&&(id==near||id==stage||id==caption||buttonIds.Contains(id)),
                JsonValueKind.Array=>value.EnumerateArray().Any(ContainsPrivate),
                JsonValueKind.Object=>value.EnumerateObject().Any(p=>ContainsPrivate(p.Value)),
                _=>false
            };
            plan.Check();
            return new(graph,owner,enter.Id,plan,caption,condition?.Id,close,roots.Select(n=>n.Id).ToArray(),rows);
        }
        catch(Exception ex) when(ex is InvalidDataException or InvalidOperationException or ArgumentException or KeyNotFoundException or IndexOutOfRangeException){return null;}
    }
}

internal sealed partial class SceneGraphDraft
{
    /// <summary>Replace only identified literals and existing answer edge destinations, preserving all UUIDs and history.</summary>
    internal void UpdateObjectDialogue(ForgeSceneManifest scene,ObjectDialogueEditShape shape,DialoguePlan plan)
    {
        if(!ReferenceEquals(shape.Source,Document)||!shape.Accepts(plan)||
            ObjectDialogueEdit.Recognize(scene,Document,shape.Owner) is not {} actual||actual.Entry!=shape.Entry)
            throw ObjectDialogueAuthoring.Unavailable();
        var next=CreateIsolatedDraft();var destinations=new Dictionary<Guid,Guid>();
        if(actual.Condition is Guid condition)next.SetProperties(condition,plan.Condition,null,plan.Required,sessionOperation:"eq");
        for(int i=0;i<actual.Rows.Length;i++)
        {
            var row=actual.Rows[i];var page=plan.Pages[i];
            next.SetProperties(row.CaptionNode,(page.Speaker.Length>0?page.Speaker+" · ":"")+page.Line,actual.Caption,0);
            for(int j=0;j<row.Answers.Length;j++)
            {
                var field=row.Answers[j];var answer=page.Answers[j];
                var label=Document.Nodes.Single(n=>n.Id==field.LabelNode);
                next.SetProperties(field.LabelNode,answer.Text,ReadId(label,"button_id"),0);
                for(int k=0;k<field.Effects.Length;k++)
                {
                    var effect=answer.Actions[k];next.SetProperties(field.Effects[k],effect.Key,null,effect.Amount,sessionOperation:effect.Operation);
                }
                destinations.Add(field.DestinationEdge,answer.Next==0?actual.Close!.Value:actual.Pages[answer.Next-1]);
            }
        }
        var doc=next.Document with{Connections=next.Document.Connections.Select(e=>destinations.TryGetValue(e.Id,out Guid target)?e with{ToNodeId=target}:e).ToArray()};
        var edited=CreateIsolatedDraft(doc);_=edited.Compile();Change(doc);
    }
}
