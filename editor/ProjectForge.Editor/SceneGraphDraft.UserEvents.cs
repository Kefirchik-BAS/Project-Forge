using System.Text.Json;
using ProjectForge.VisualLogic;

namespace ProjectForge.Editor;

internal sealed partial class SceneGraphDraft
{
    internal GraphEvent[] UserEvents()=>Document.Events.Where(e=>e.EventTypeId==GraphNodeTypes.UserEvent&&Find(e.EntryNodeId)?.NodeTypeId==GraphNodeTypes.UserEvent).ToArray();
    private static InvalidOperationException UserEventInvalid()=>new(EditorLocalization.Get("GraphUserEventInvalid"));

    private string NextUserEventName()
    {
        var names=UserEvents().Select(e=>e.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
        for(int i=1;i<=GraphCompiler.MaxEvents+1;i++)
        {
            string name=EditorLocalization.Get("GraphUserEventDefault")+" "+i.ToString(System.Globalization.CultureInfo.InvariantCulture);
            if(!names.Contains(name))return name;
        }
        throw UserEventInvalid();
    }

    /// <summary>Rename a receiver without changing the address used by its senders.</summary>
    internal void RenameUserEvent(Guid entry,string name)
    {
        name=(name??"").Trim();var events=UserEvents();
        var old=events.SingleOrDefault(e=>e.EntryNodeId==entry)??throw UserEventInvalid();
        if(!GraphNodeTypes.ValidUserEventName(name)||events.Any(e=>e.EntryNodeId!=entry&&string.Equals(e.Name,name,StringComparison.OrdinalIgnoreCase)))throw UserEventInvalid();
        if(name!=old.Name)Change(Document with{Events=Document.Events.Select(e=>e.EntryNodeId==entry?e with{Name=name}:e).ToArray()});
    }
    internal void SetUserEventTarget(Guid node,Guid receiver)
    {
        if(Find(node) is not {NodeTypeId:GraphNodeTypes.EmitUserEvent} emitter||!UserEvents().Any(e=>e.EntryNodeId==receiver))throw UserEventInvalid();
        if(ReadId(emitter,"event_id")==receiver)return;
        Change(Document with{Nodes=Document.Nodes.Select(n=>n.Id==node?n with{Properties=new(){["event_id"]=JsonSerializer.SerializeToElement(receiver)}}:n).ToArray()});
    }
    internal Guid AddUserEventEmitter(Guid receiver,double x,double y)
    {
        if(!UserEvents().Any(e=>e.EntryNodeId==receiver))throw UserEventInvalid();
        var (next,id)=BuildAddedNode(GraphNodeTypes.EmitUserEvent,x,y,null);
        Change(next with{Nodes=next.Nodes.Select(n=>n.Id==id?n with{Properties=new(){["event_id"]=JsonSerializer.SerializeToElement(receiver)}}:n).ToArray()});return id;
    }
    /// <summary>Create a complete empty receiver route in one Undo operation.</summary>
    internal Guid AddUserEventReceiver(double x,double y,double endX)
    {
        var next=CreateIsolatedDraft(); Guid entry=next.AddNode(GraphNodeTypes.UserEvent,x,y), end=next.AddNode(GraphNodeTypes.End,endX,y);
        next.Connect(entry,"out",end);Change(next.Document);return entry;
    }
    internal int UserEventReferences(Guid entry)=>Document.Nodes.Count(n=>n.NodeTypeId==GraphNodeTypes.EmitUserEvent&&ReadId(n,"event_id")==entry);
}
