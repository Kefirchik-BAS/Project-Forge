using System.Text.Json;
using ProjectForge.VisualLogic;
using ProjectForge.GameSdk;

namespace ProjectForge.Editor;

/// <summary>Immutable-snapshot editing of a scene graph, isolated from the saved source until compilation.</summary>
internal sealed partial class SceneGraphDraft
{
    internal static readonly string[] Types =
    [
        GraphNodeTypes.Start, GraphNodeTypes.MovementStart, GraphNodeTypes.MovementStop, GraphNodeTypes.AnimationCompleted, GraphNodeTypes.AnimationMarker, GraphNodeTypes.BehaviourIntEvent, GraphNodeTypes.TriggerEnter, GraphNodeTypes.Message, GraphNodeTypes.MessageInt, GraphNodeTypes.ClearMessage, GraphNodeTypes.SetInt, GraphNodeTypes.RandomInt,
        GraphNodeTypes.AddInt, GraphNodeTypes.SubtractInt, GraphNodeTypes.MultiplyInt, GraphNodeTypes.DivideInt, GraphNodeTypes.ModuloInt,
        GraphNodeTypes.BranchIntGe, GraphNodeTypes.BranchIntGt, GraphNodeTypes.BranchIntLe, GraphNodeTypes.BranchIntLt,
        GraphNodeTypes.BranchIntEq, GraphNodeTypes.BranchIntNe, GraphNodeTypes.BranchTileRoute2D, GraphNodeTypes.ReadTileRouteLength2D, GraphNodeTypes.BranchDistance2D, GraphNodeTypes.BranchRay2D, GraphNodeTypes.BranchRay3D, GraphNodeTypes.BranchLastContact3D, GraphNodeTypes.BranchPersistentContact3D, GraphNodeTypes.BranchSensorContact3D, GraphNodeTypes.BranchGround3D, GraphNodeTypes.BranchSphere3D, GraphNodeTypes.ReadSphereCount3D, GraphNodeTypes.BranchArea2D, GraphNodeTypes.BranchJointLength2D, GraphNodeTypes.BranchBodySpeed2D, GraphNodeTypes.BranchLinearSpeed3D, GraphNodeTypes.BranchAngularSpeed3D, GraphNodeTypes.ReadLinearSpeed3D, GraphNodeTypes.ReadAngularSpeed3D, GraphNodeTypes.BreakJoint2D, GraphNodeTypes.CreateJoint2D, GraphNodeTypes.End,
        GraphNodeTypes.ChangeHealth, GraphNodeTypes.PlayerSpeed, GraphNodeTypes.ApplyImpulse2D, GraphNodeTypes.SetVelocity2D, GraphNodeTypes.SetAngularVelocity2D, GraphNodeTypes.ApplyAngularImpulse2D, GraphNodeTypes.ReadGameInt, GraphNodeTypes.Win, GraphNodeTypes.Lose, GraphNodeTypes.TriggerExit, GraphNodeTypes.Timer, GraphNodeTypes.SessionIntChanged, GraphNodeTypes.ChangeScene, GraphNodeTypes.KeyDown, GraphNodeTypes.KeyUp, GraphNodeTypes.SetVisible, GraphNodeTypes.SetOpacity, GraphNodeTypes.SetMirror, GraphNodeTypes.SetTint, GraphNodeTypes.SetColor3D, GraphNodeTypes.SetVisible3D, GraphNodeTypes.SetVelocity3D, GraphNodeTypes.SetAngularVelocity3D, GraphNodeTypes.ApplyImpulse3D, GraphNodeTypes.ApplyAngularImpulse3D, GraphNodeTypes.ParticleBurst, GraphNodeTypes.SetLightIntensity, GraphNodeTypes.SetLightCone, GraphNodeTypes.SetLightRadius, GraphNodeTypes.SetLightColor, GraphNodeTypes.SetLightTint, GraphNodeTypes.SetAmbientLight, GraphNodeTypes.SetPosition2D, GraphNodeTypes.SetRotation2D, GraphNodeTypes.Translate2D, GraphNodeTypes.Rotate2D, GraphNodeTypes.SetScale2D, GraphNodeTypes.ReadTransform2D, GraphNodeTypes.ReadPosition3D, GraphNodeTypes.ReadPose3D, GraphNodeTypes.SetPosition3D, GraphNodeTypes.Translate3D, GraphNodeTypes.SetScale3D, GraphNodeTypes.SetRotation3D, GraphNodeTypes.Rotate3D, GraphNodeTypes.UiClick, GraphNodeTypes.SetHudVisible, GraphNodeTypes.SetHudText, GraphNodeTypes.SetHudButtonText, GraphNodeTypes.SetHudButtonEnabled, GraphNodeTypes.StoreSessionInt, GraphNodeTypes.LoadSessionInt, GraphNodeTypes.CommandSessionInt, GraphNodeTypes.BranchSessionInt, GraphNodeTypes.SendBehaviourInt, GraphNodeTypes.PlayAudio, GraphNodeTypes.PlayMaterialAudio, GraphNodeTypes.StopAudio, GraphNodeTypes.SetAudioVolume,
        GraphNodeTypes.FollowCamera, GraphNodeTypes.ZoomCamera, GraphNodeTypes.ResetCamera, GraphNodeTypes.ControlAnimation, GraphNodeTypes.SelectAnimation, GraphNodeTypes.BranchAnimationClip, GraphNodeTypes.ReadAnimationState, GraphNodeTypes.ContactEnter, GraphNodeTypes.ContactExit, GraphNodeTypes.ContactEnter3D, GraphNodeTypes.ContactExit3D, GraphNodeTypes.SensorEnter3D, GraphNodeTypes.SensorExit3D, GraphNodeTypes.SensorEnter, GraphNodeTypes.SensorExit, GraphNodeTypes.FunctionEntry, GraphNodeTypes.CallFunction, GraphNodeTypes.ReturnFunction, GraphNodeTypes.UserEvent, GraphNodeTypes.EmitUserEvent
    ];
    private readonly HashSet<Guid> _triggers, _nativeSensors;
    private readonly HashSet<Guid> _sceneTargets;
    private readonly HashSet<Guid> _sceneEntities;
    private readonly HashSet<Guid> _sceneButtons;
    private readonly HashSet<Guid> _hudElements;
    private readonly HashSet<Guid> _hudTexts;
    private readonly IReadOnlyDictionary<Guid,string> _behaviourKinds;
    private readonly HashSet<Guid> _sceneAnimations;
    private HashSet<Guid>? _destructionTargets;
    internal void SetDestructionTargets(IEnumerable<Guid> targets)=>_destructionTargets=targets.ToHashSet();
    private readonly HashSet<Guid> _dynamicBodies;
    private readonly HashSet<Guid> _angularBodies;
    private readonly HashSet<Guid> _transformTargets;
    private readonly HashSet<Guid> _sceneLights;
    private readonly HashSet<Guid> _sceneEmitters;
    private readonly HashSet<Guid> _sceneObjects3D;
    private readonly HashSet<Guid> _dynamicBodies3D;
    private readonly HashSet<Guid> _physicalBodies3D;
    private readonly HashSet<Guid> _positionTargets3D;
    private readonly HashSet<Guid> _solidBodies;
    private readonly IReadOnlyDictionary<Guid, IReadOnlySet<Guid>> _animationClips;
    private readonly IReadOnlyDictionary<Guid, IReadOnlySet<Guid>> _animationMarkers;
    private readonly EditHistory<GraphDocument> _history = new();
    private GraphDocument? _notesDocument;
    private Dictionary<Guid,string>? _nodeNotes;

    /// <summary>Cache only the immutable current snapshot; undo/redo and every edit invalidate by identity.</summary>
    private Dictionary<Guid,string>? Notes()
    {
        if(!ReferenceEquals(_notesDocument,Document))
        {
            _notesDocument=Document;
            _nodeNotes=GraphNodeNotes.Read(Document);
        }
        return _nodeNotes;
    }

    internal bool NotesEditable => Notes() is not null;
    internal string? NodeNote(Guid id) => Notes()?.GetValueOrDefault(id);

    /// <summary>Change one editor-only note in one undo step; blank input removes it.</summary>
    internal void SetNodeNote(Guid id,string text)
    {
        if(Find(id) is null || Notes() is not { } original || !GraphNodeNotes.Valid(text))
            throw new InvalidOperationException(EditorLocalization.Get("GraphNoteInvalid"));
        string normalized=text.Replace("\r\n","\n").Replace('\r','\n').Trim();
        if((original.GetValueOrDefault(id)??"")==normalized)return;
        var notes=new Dictionary<Guid,string>(original);
        if(normalized.Length==0)notes.Remove(id);
        else notes[id]=normalized;
        Change(GraphNodeNotes.Write(Document,notes));
    }

    internal GraphDocument Document { get; private set; }
    internal bool CanUndo => _history.CanUndo;
    internal bool CanRedo => _history.CanRedo;

    /// <summary>Rejects unsupported source versions without changing their files. Known incomplete graphs can be repaired.</summary>
    internal SceneGraphDraft(GraphDocument document, HashSet<Guid> triggers, HashSet<Guid>? sceneTargets = null, HashSet<Guid>? sceneEntities = null, HashSet<Guid>? sceneButtons = null, HashSet<Guid>? hudElements = null, HashSet<Guid>? sceneAnimations = null, IReadOnlyDictionary<Guid, IReadOnlySet<Guid>>? animationClips = null, HashSet<Guid>? dynamicBodies = null, HashSet<Guid>? solidBodies = null, HashSet<Guid>? angularBodies = null, HashSet<Guid>? transformTargets = null, HashSet<Guid>? sceneLights = null, HashSet<Guid>? sceneEmitters = null, HashSet<Guid>? sceneObjects3D = null, HashSet<Guid>? dynamicBodies3D = null, HashSet<Guid>? physicalBodies3D = null, HashSet<Guid>? positionTargets3D = null, IReadOnlyDictionary<Guid, IReadOnlySet<Guid>>? animationMarkers = null, HashSet<Guid>? hudTexts = null, IReadOnlyDictionary<Guid,string>? behaviourKinds = null, HashSet<Guid>? nativeSensors = null)
    {
        if (document.Format != "forge-graph" || document.SchemaVersion != 1 || document.GraphId == Guid.Empty ||
            document.Nodes is null || document.Nodes.Length > GraphCompiler.MaxGraphNodes ||
            document.Variables is null || document.Variables.Length > 32 ||
            document.Events is null || document.Events.Length > 64 ||
            document.Connections is null || document.Connections.Length > GraphCompiler.MaxGraphConnections ||
            !SupportedFunctions(document.Functions) || document.ExposedParameters is not { Length: 0 } ||
            document.Nodes.Any(n => n is null || n.NodeVersion != 1 || !Types.Contains(n.NodeTypeId) ||
                n.Id == Guid.Empty || n.Position is null || !double.IsFinite(n.Position.X) || !double.IsFinite(n.Position.Y) ||
                Math.Abs(n.Position.X) > 100000 || Math.Abs(n.Position.Y) > 100000 || n.Properties is null) ||
            document.Nodes.Select(n => n.Id).Distinct().Count() != document.Nodes.Length ||
            document.Variables.Any(v => v is null || v.DataType != "Int32" || v.Exposed == true) ||
            document.Events.Any(e => e is null || e.PayloadParameters is not { Length: 0 }) ||
            document.Connections.Any(e => e is null))
            throw new InvalidDataException(EditorLocalization.Get("GraphUnsupported"));
        Document = document;
        _triggers = triggers;
        _nativeSensors=nativeSensors??triggers;
        _sceneTargets = sceneTargets ?? [];
        _sceneEntities = sceneEntities ?? [];
        _sceneButtons = sceneButtons ?? [];
        _hudElements = hudElements ?? [];
        _hudTexts = hudTexts ?? [];
        _behaviourKinds = behaviourKinds ?? new Dictionary<Guid,string>();
        _sceneAnimations = sceneAnimations ?? [];
        _animationClips = animationClips ?? new Dictionary<Guid, IReadOnlySet<Guid>>();
        _animationMarkers = animationMarkers ?? new Dictionary<Guid, IReadOnlySet<Guid>>();
        _dynamicBodies = dynamicBodies ?? [];
        _angularBodies = angularBodies ?? [];
        _transformTargets = transformTargets ?? [];
        _sceneLights = sceneLights ?? [];
        _sceneEmitters = sceneEmitters ?? [];
        _sceneObjects3D = sceneObjects3D ?? [];
        _dynamicBodies3D = dynamicBodies3D ?? [];
        _physicalBodies3D = physicalBodies3D ?? [];
        _positionTargets3D=positionTargets3D??[];
        _solidBodies = solidBodies ?? [];
    }

    /// <summary>Accept only supported declarations with distinct identities, names and entry nodes.</summary>
    internal static bool SupportedFunctions(JsonElement[]? source)
    {
        if (source is null || source.Length > GraphFunction.MaxFunctions) return false;
        var ids = new HashSet<Guid>(); var entries = new HashSet<Guid>();
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        return source.All(item => GraphFunction.TryRead(item,out var f) && f is not null &&
            ids.Add(f.Id) && entries.Add(f.EntryNodeId) && names.Add(f.Name));
    }

    /// <summary>Read local declarations from the current immutable draft.</summary>
    internal GraphFunction[] LocalFunctions() => Document.Functions.Select(item =>
        GraphFunction.TryRead(item,out var f) && f is not null ? f : throw new InvalidDataException()).ToArray();

    /// <summary>Validate a unique function name before editing the declaration.</summary>
    private string FunctionName(string name,Guid except = default)
    {
        name=name.Trim();
        if(name.Length is < 1 or > 80 || LocalFunctions().Any(f=>f.Id!=except && string.Equals(f.Name,name,StringComparison.OrdinalIgnoreCase)))
            throw new InvalidOperationException(EditorLocalization.Get("GraphFunctionInvalid"));
        return name;
    }

    /// <summary>Create an independent entry and return connected in a single undoable edit.</summary>
    internal Guid AddFunction(string name,double x,double y,double returnX)
    {
        name=FunctionName(name);
        if(Document.Functions.Length>=GraphFunction.MaxFunctions || Document.Nodes.Length>GraphCompiler.MaxGraphNodes-2)
            throw new InvalidOperationException(EditorLocalization.Get("GraphNodeUnavailable"));
        GraphNode CreateNode(string type,double left)=>new() { Id=Guid.NewGuid(), NodeVersion=1,
            NodeTypeId=type, Position=Position(left,y), Properties=new(), Ports=GraphNodeTypes.Ports(type) };
        var entry=CreateNode(GraphNodeTypes.FunctionEntry,x);
        var exit=CreateNode(GraphNodeTypes.ReturnFunction,returnX);
        var function=new GraphFunction(Guid.NewGuid(),name,entry.Id);
        Change(Document with {
            Functions=Document.Functions.Append(function.Write()).ToArray(),
            Nodes=Document.Nodes.Concat([entry,exit]).ToArray(),
            Connections=Document.Connections.Append(new GraphConnection { Id=Guid.NewGuid(), FromNodeId=entry.Id,
                FromPortId="out", ToNodeId=exit.Id, ToPortId="in" }).ToArray() });
        return entry.Id;
    }

    /// <summary>Rename a declaration without changing call references or authored body.</summary>
    internal void RenameFunction(Guid id,string name)
    {
        name=FunctionName(name,id);
        var functions=LocalFunctions();
        var original=functions.Single(f=>f.Id==id);
        if(original.Name==name)return;
        Change(Document with { Functions=functions.Select(f=>f.Id==id?(f with { Name=name }).Write():f.Write()).ToArray() });
    }

    /// <summary>Remove an exclusively owned function body. Refuse external calls and shared flow.</summary>
    internal void RemoveFunction(Guid id)
    {
        var functions=LocalFunctions();
        var function=functions.Single(f=>f.Id==id);
        var body=new HashSet<Guid>();var pending=new Queue<Guid>();pending.Enqueue(function.EntryNodeId);
        while(pending.TryDequeue(out var node))
            if(body.Add(node))
                foreach(var edge in Document.Connections.Where(e=>e.FromNodeId==node))pending.Enqueue(edge.ToNodeId);
        if (functions.Any(f=>f.Id!=id && body.Contains(f.EntryNodeId)) ||
            Document.Events.Any(e=>body.Contains(e.EntryNodeId)) ||
            Document.Connections.Any(e=>!body.Contains(e.FromNodeId)&&body.Contains(e.ToNodeId)) ||
            Document.Nodes.Any(n=>!body.Contains(n.Id)&&n.NodeTypeId==GraphNodeTypes.CallFunction&&ReadId(n,"function_id")==id))
            throw new InvalidOperationException(EditorLocalization.Get("GraphFunctionReferenced"));
        var next=Document with {
            Functions=functions.Where(f=>f.Id!=id).Select(f=>f.Write()).ToArray(),
            Nodes=Document.Nodes.Where(n=>!body.Contains(n.Id)).ToArray(),
            Connections=Document.Connections.Where(e=>!body.Contains(e.FromNodeId)&&!body.Contains(e.ToNodeId)).ToArray() };
        if(Notes() is { } original)
            next=GraphNodeNotes.Write(next,original.Where(p=>!body.Contains(p.Key)).ToDictionary());
        Change(next);
    }

    /// <summary>Creates a complete, runnable first draft with a start event and a visible message.</summary>
    internal static SceneGraphDraft Create(string name, HashSet<Guid> triggers, HashSet<Guid>? sceneTargets = null, HashSet<Guid>? sceneEntities = null, HashSet<Guid>? sceneButtons = null, HashSet<Guid>? hudElements = null, HashSet<Guid>? sceneAnimations = null, IReadOnlyDictionary<Guid, IReadOnlySet<Guid>>? animationClips = null, HashSet<Guid>? dynamicBodies = null, HashSet<Guid>? solidBodies = null, HashSet<Guid>? angularBodies = null, HashSet<Guid>? transformTargets = null, HashSet<Guid>? sceneLights = null, HashSet<Guid>? sceneEmitters = null, HashSet<Guid>? sceneObjects3D = null, HashSet<Guid>? dynamicBodies3D = null, HashSet<Guid>? physicalBodies3D = null, HashSet<Guid>? positionTargets3D = null, IReadOnlyDictionary<Guid, IReadOnlySet<Guid>>? animationMarkers = null, HashSet<Guid>? hudTexts = null, IReadOnlyDictionary<Guid,string>? behaviourKinds = null, bool explicitEnd = true, HashSet<Guid>? nativeSensors = null)
    {
        var label = string.IsNullOrWhiteSpace(name) ? "Logic" : name[..Math.Min(name.Length, 120)];
        var draft = new SceneGraphDraft(new GraphDocument
        {
            Format = "forge-graph", SchemaVersion = 1, GraphId = Guid.NewGuid(), Name = label,
            Variables = [], Functions = [], Events = [], Nodes = [], Connections = [], ExposedParameters = []
        }, triggers, sceneTargets, sceneEntities, sceneButtons, hudElements, sceneAnimations, animationClips, dynamicBodies, solidBodies, angularBodies, transformTargets, sceneLights, sceneEmitters, sceneObjects3D, dynamicBodies3D, physicalBodies3D, positionTargets3D, animationMarkers, hudTexts, behaviourKinds,nativeSensors);
        var start = draft.AddNode(GraphNodeTypes.Start, 40, 50);
        var message = draft.AddNode(GraphNodeTypes.Message, 360, 50);
        draft.Connect(start, "out", message);
        // Template builders may still need a shared target for multiple branches.
        if (explicitEnd) draft.Connect(message, "out", draft.AddNode(GraphNodeTypes.End, 680, 50));
        draft._history.Clear();
        return draft;
    }

    /// <summary>Share all scene capabilities while isolating speculative changes and undo history.</summary>
    private SceneGraphDraft CreateIsolatedDraft(GraphDocument? candidate=null) => new SceneGraphDraft(candidate??Document, _triggers, _sceneTargets, _sceneEntities, _sceneButtons, _hudElements, _sceneAnimations, _animationClips,
        _dynamicBodies, _solidBodies, _angularBodies, _transformTargets, _sceneLights, _sceneEmitters,
        _sceneObjects3D, _dynamicBodies3D, _physicalBodies3D, _positionTargets3D, _animationMarkers, _hudTexts, _behaviourKinds,_nativeSensors)
        { _destructionTargets = _destructionTargets };

    /// <summary>Records a complete undoable document edit, never mutating an existing snapshot.</summary>
    private void Change(GraphDocument next)
    {
        _history.Record(Document);
        Document = next;
    }

    internal void Undo(bool redo) => Document = _history.Move(Document, redo);
    internal GraphNode? Find(Guid id) => Document.Nodes.FirstOrDefault(n => n.Id == id);
    internal CompiledGraph Compile() => CompileDocument(Document);
    private CompiledGraph CompileDocument(GraphDocument source) => GraphCompiler.Compile(source, _triggers, _sceneTargets, _sceneEntities, _sceneButtons, _hudElements, _sceneAnimations, _animationClips, _dynamicBodies, _solidBodies, _angularBodies, _transformTargets, _sceneLights, _sceneEmitters, _sceneObjects3D, _dynamicBodies3D, _physicalBodies3D, _positionTargets3D, _animationMarkers, _hudTexts, behaviourKinds:_behaviourKinds,sceneNativeSensors:_nativeSensors,sceneDestructionTargets:_destructionTargets);

    /// <summary>Creates a bounded local Int32 declaration with a stable identity.</summary>
    internal Guid AddVariable(string name, int value) => AddVariableWithIdentity(name,value,Guid.NewGuid());

    /// <summary>Declare a reviewed rule result with its exact provisional identity.</summary>
    private Guid AddVariableWithIdentity(string name,int value,Guid id)
    {
        name = name.Trim();
        if (name.Length is < 1 or > 80 || Document.Variables.Length >= 32 ||
            id==Guid.Empty || Document.Variables.Any(v => v.Id==id || string.Equals(v.Name, name, StringComparison.OrdinalIgnoreCase)))
            throw new InvalidOperationException(EditorLocalization.Get("GraphVariableInvalid"));
        var variable = new GraphVariable { Id = id, Name = name, DataType = "Int32", DefaultValue = JsonSerializer.SerializeToElement(value) };
        Change(Document with { Variables = Document.Variables.Append(variable).ToArray() });
        return variable.Id;
    }

    /// <summary>Updates the name and initial value while preserving every stable variable reference.</summary>
    internal void UpdateVariable(Guid id, string name, int value)
    {
        name = name.Trim();
        if (!Document.Variables.Any(v => v.Id == id) || name.Length is < 1 or > 80 ||
            Document.Variables.Any(v => v.Id != id && string.Equals(v.Name, name, StringComparison.OrdinalIgnoreCase)))
            throw new InvalidOperationException(EditorLocalization.Get("GraphVariableInvalid"));
        Change(Document with
        {
            Variables = Document.Variables.Select(v => v.Id == id
                ? v with { Name = name, DefaultValue = JsonSerializer.SerializeToElement(value) } : v).ToArray()
        });
    }

    /// <summary>Removes an unused declaration; existing node references must be reassigned first.</summary>
    internal void RemoveVariable(Guid id)
    {
        if (Document.Nodes.Any(n => UsesVariable(n,id)))
            throw new InvalidOperationException(EditorLocalization.Get("GraphVariableUsed"));
        if (Document.Variables.Any(v => v.Id == id))
            Change(Document with { Variables = Document.Variables.Where(v => v.Id != id).ToArray() });
    }

    internal static bool IsInteger(string type) => GraphNodeTypes.IsInteger(type);
    internal static bool IsTrigger(string type) => type is GraphNodeTypes.TriggerEnter or GraphNodeTypes.TriggerExit;
    internal static bool IsContactEvent(string type) => GraphNodeTypes.IsPairEvent(type);
    internal static bool IsKeyEvent(string type) => type is GraphNodeTypes.KeyDown or GraphNodeTypes.KeyUp;
    internal static bool IsMovementEvent(string type) => type is GraphNodeTypes.MovementStart or GraphNodeTypes.MovementStop;
    internal static bool IsEvent(string type) => type is GraphNodeTypes.Start or GraphNodeTypes.Timer or GraphNodeTypes.SessionIntChanged or GraphNodeTypes.UserEvent or GraphNodeTypes.UiClick or GraphNodeTypes.AnimationCompleted or GraphNodeTypes.AnimationMarker or GraphNodeTypes.BehaviourIntEvent || IsMovementEvent(type) || IsTrigger(type) || IsContactEvent(type) || GraphNodeTypes.IsContactEvent3D(type) || IsKeyEvent(type);
    internal static Guid? ReadId(GraphNode node, string key) =>
        node.Properties.TryGetValue(key, out var item) && item.ValueKind == JsonValueKind.String && item.TryGetGuid(out var id) ? id : null;
    internal static string ReadValue(GraphNode node, string key) =>
        node.Properties.TryGetValue(key, out var item) ? item.ToString() : "";

    /// <summary>Checks pair uniqueness even when both bodies are dynamic and authoring direction is reversed.</summary>
    private bool ContactPairUsed(string type, Guid first, Guid second, Guid? except = null)
    {
        var pair = GraphContactPair.Create(first, second, GraphNodeTypes.IsSensorEvent(type));
        return Document.Nodes.Any(node => node.Id != except && node.NodeTypeId == type &&
            ReadId(node, "entity_id") is Guid a && ReadId(node, "other_entity_id") is Guid b &&
            GraphContactPair.Create(a, b, GraphNodeTypes.IsSensorEvent(type)) == pair);
    }

    /// <summary>Reject an event of the same type for the reversed 3D pair, independently of 2D.</summary>
    private bool ContactPairUsed3D(string type,Guid first,Guid second,Guid? except=null)
    {
        var pair=GraphContactPair.Create(first,second);
        return Document.Nodes.Any(node=>node.Id!=except&&node.NodeTypeId==type&&
            ReadId(node,"from_3d_id") is Guid a&&ReadId(node,"to_3d_id") is Guid b&&GraphContactPair.Create(a,b)==pair);
    }

    /// <summary>Completion subscriptions are unique for each entity-scoped clip identity.</summary>
    private bool AnimationCompletionUsed(Guid entity, Guid clip, Guid? except = null) =>
        Document.Nodes.Any(node => node.Id != except && node.NodeTypeId == GraphNodeTypes.AnimationCompleted &&
            ReadId(node, "entity_id") == entity && ReadId(node, "clip_id") == clip);

    /// <summary>One event listener per stable marker on the entity.</summary>
    /// <summary>Each C# event name may have one handler per exact source; distinct names can coexist.</summary>
    internal bool BehaviourEventUsed(Guid entity,string name,Guid? except=null)=>Document.Nodes.Any(n=>n.Id!=except&&
        n.NodeTypeId==GraphNodeTypes.BehaviourIntEvent&&ReadId(n,"entity_id")==entity&&ReadValue(n,"signal")==name);

    private bool AnimationMarkerUsed(Guid entity, Guid marker, Guid? except = null) =>
        Document.Nodes.Any(node => node.Id != except && node.NodeTypeId == GraphNodeTypes.AnimationMarker &&
            ReadId(node, "entity_id") == entity && ReadId(node, "marker_id") == marker);

    /// <summary>Creates a node with its exact version-one ports and an event entry when appropriate.</summary>
    internal Guid AddNode(string type, double x, double y, Guid? functionId = null,Guid? eventOwner=null)
    {
        var (next, id) = BuildAddedNode(type, x, y, functionId,eventOwner);
        Change(next);
        return id;
    }

    /// <summary>Prepare identical default properties without committing an intermediate history state.</summary>
    private (GraphDocument Document, Guid Id) BuildAddedNode(string type, double x, double y, Guid? functionId,Guid? eventOwner=null)
    {
        if(eventOwner is Guid selectedInputOwner&&(!_sceneEntities.Contains(selectedInputOwner)||!IsKeyEvent(type)&&!IsMovementEvent(type)))
            throw new InvalidOperationException(EditorLocalization.Get("GraphNodeUnavailable"));
        if (functionId.HasValue && type != GraphNodeTypes.CallFunction || !Types.Contains(type) || type == GraphNodeTypes.FunctionEntry || Document.Nodes.Length >= GraphCompiler.MaxGraphNodes ||
            (IsEvent(type) && Document.Events.Length >= 64) ||
            (type == GraphNodeTypes.Start && Document.Nodes.Any(n => n.NodeTypeId == type))||
            (IsMovementEvent(type)&&!InputEventAvailable(eventOwner,type)))
            throw new InvalidOperationException(EditorLocalization.Get("GraphNodeUnavailable"));
        var properties = new Dictionary<string, JsonElement>();
        var variables = Document.Variables;
        if (type == GraphNodeTypes.CallFunction)
        {
            var function=LocalFunctions().FirstOrDefault(f=>!functionId.HasValue||f.Id==functionId.Value) ??
                throw new InvalidOperationException(EditorLocalization.Get("GraphFunctionMissing"));
            properties["function_id"]=JsonSerializer.SerializeToElement(function.Id);
        }
        else if(type==GraphNodeTypes.EmitUserEvent)
        {
            var receiver=UserEvents().FirstOrDefault()??throw UserEventInvalid();
            properties["event_id"]=JsonSerializer.SerializeToElement(receiver.EntryNodeId);
        }
        else if (type == GraphNodeTypes.Message)
            properties["text"] = JsonSerializer.SerializeToElement(EditorLocalization.Get("GraphDefaultMessage"));
        else if (type == GraphNodeTypes.PlayMaterialAudio)
        {
            var target = _sceneEntities.OrderBy(id => id).FirstOrDefault();
            if (target == Guid.Empty) throw new InvalidOperationException(EditorLocalization.Get("GraphVisualTargetInvalid"));
            properties["entity_id"] = JsonSerializer.SerializeToElement(target);
        }
        else if (type is GraphNodeTypes.PlayAudio or GraphNodeTypes.StopAudio or GraphNodeTypes.SetAudioVolume)
        {
            properties["asset_path"] = JsonSerializer.SerializeToElement("");
            if (type is GraphNodeTypes.PlayAudio or GraphNodeTypes.SetAudioVolume) properties["volume"] = JsonSerializer.SerializeToElement(100);
            if (type == GraphNodeTypes.PlayAudio) properties["loop"] = JsonSerializer.SerializeToElement(false);
        }
        else if (GraphNodeTypes.IsSpeedRead3D(type))
        {
            var target=_dynamicBodies3D.OrderBy(id=>id).FirstOrDefault();
            if(target==Guid.Empty)throw new InvalidOperationException(EditorLocalization.Get("GraphSpeedRead3DInvalid"));
            if(variables.Length==0)
                variables=[new GraphVariable{Id=Guid.NewGuid(),Name=EditorLocalization.Get("GraphCounter"),DataType="Int32",DefaultValue=JsonSerializer.SerializeToElement(0)}];
            properties["object_3d_id"]=JsonSerializer.SerializeToElement(target);
            properties["variable_id"]=JsonSerializer.SerializeToElement(variables[0].Id);
        }
        else if(type is GraphNodeTypes.ReadPosition3D or GraphNodeTypes.ReadPose3D)
        {
            var target=_sceneObjects3D.OrderBy(id=>id).FirstOrDefault();
            if(target==Guid.Empty)throw new InvalidOperationException(EditorLocalization.Get(type==GraphNodeTypes.ReadPose3D?"GraphPose3DInvalid":"GraphPosition3DInvalid"));
            if(variables.Length==0)
                variables=[new GraphVariable{Id=Guid.NewGuid(),Name=EditorLocalization.Get("GraphCounter"),DataType="Int32",DefaultValue=JsonSerializer.SerializeToElement(0)}];
            properties["object_3d_id"]=JsonSerializer.SerializeToElement(target);
            properties["variable_id"]=JsonSerializer.SerializeToElement(variables[0].Id);
            properties["source"]=JsonSerializer.SerializeToElement(type==GraphNodeTypes.ReadPose3D?"rotation_x_degrees":"position_x");
        }
        else if (type == GraphNodeTypes.ReadTransform2D)
        {
            var entity=_sceneEntities.OrderBy(id=>id).FirstOrDefault();
            if (entity==Guid.Empty) throw new InvalidOperationException(EditorLocalization.Get("GraphPoseReadInvalid"));
            if (variables.Length==0)
                variables=[new GraphVariable { Id=Guid.NewGuid(),Name=EditorLocalization.Get("GraphCounter"),DataType="Int32",DefaultValue=JsonSerializer.SerializeToElement(0) }];
            properties["entity_id"]=JsonSerializer.SerializeToElement(entity);
            properties["variable_id"]=JsonSerializer.SerializeToElement(variables[0].Id);
            properties["source"]=JsonSerializer.SerializeToElement("position_x");
        }
        else if (type == GraphNodeTypes.ReadAnimationState)
        {
            var entity=_sceneAnimations.Order().FirstOrDefault();
            if(entity==Guid.Empty) throw new InvalidOperationException(EditorLocalization.Get("GraphAnimationReadInvalid"));
            if(variables.Length==0)
                variables=[new GraphVariable { Id=Guid.NewGuid(),Name=EditorLocalization.Get("GraphCounter"),DataType="Int32",DefaultValue=JsonSerializer.SerializeToElement(0) }];
            properties["entity_id"]=JsonSerializer.SerializeToElement(entity);
            properties["variable_id"]=JsonSerializer.SerializeToElement(variables[0].Id);
            properties["source"]=JsonSerializer.SerializeToElement("frame");
        }
        else if (type == GraphNodeTypes.ReadGameInt)
        {
            if (variables.Length == 0)
                variables = [new GraphVariable { Id = Guid.NewGuid(), Name = EditorLocalization.Get("GraphCounter"), DataType = "Int32", DefaultValue = JsonSerializer.SerializeToElement(0) }];
            properties["variable_id"] = JsonSerializer.SerializeToElement(variables[0].Id);
            properties["source"] = JsonSerializer.SerializeToElement("health");
        }
        else if(type==GraphNodeTypes.BehaviourIntEvent)
        {
            var selected=_behaviourKinds.OrderBy(pair=>pair.Key).SelectMany(pair=>GraphIntEndpointCatalog.ForBehaviour(pair.Value,GraphIntEndpointDirection.Event)
                .Select(endpoint=>(Entity:pair.Key,Name:endpoint.Id))).FirstOrDefault(pair=>!BehaviourEventUsed(pair.Entity,pair.Name));
            if(selected.Entity==Guid.Empty)throw new InvalidOperationException(EditorLocalization.Get("GraphBehaviourIntEventInvalid"));
            if(variables.Length==0)variables=[new GraphVariable{Id=Guid.NewGuid(),Name=EditorLocalization.Get("GraphCounter"),DataType="Int32",DefaultValue=JsonSerializer.SerializeToElement(0)}];
            properties["entity_id"]=JsonSerializer.SerializeToElement(selected.Entity);
            properties["signal"]=JsonSerializer.SerializeToElement(selected.Name);
            properties["variable_id"]=JsonSerializer.SerializeToElement(variables[0].Id);
        }
        else if(type==GraphNodeTypes.SendBehaviourInt)
        {
            var selected=_behaviourKinds.OrderBy(pair=>pair.Key).SelectMany(pair=>GraphIntEndpointCatalog.ForBehaviour(pair.Value,GraphIntEndpointDirection.Command)
                .Select(endpoint=>(Entity:pair.Key,Name:endpoint.Id))).FirstOrDefault();
            if(selected.Entity==Guid.Empty)throw new InvalidOperationException(EditorLocalization.Get("GraphSignalUnavailable"));
            properties["entity_id"]=JsonSerializer.SerializeToElement(selected.Entity);
            properties["signal"]=JsonSerializer.SerializeToElement(selected.Name);
            properties["value"]=JsonSerializer.SerializeToElement(0);
        }
        else if (GraphNodeTypes.IsSessionDirect(type))
        {
            properties["key"] = JsonSerializer.SerializeToElement("Счёт");
            properties["operation"] = JsonSerializer.SerializeToElement(type==GraphNodeTypes.CommandSessionInt?"set":"eq");
            properties["value"] = JsonSerializer.SerializeToElement(0);
        }
        else if (GraphNodeTypes.IsSession(type))
        {
            if (variables.Length == 0)
                variables = [new GraphVariable { Id = Guid.NewGuid(), Name = EditorLocalization.Get("GraphCounter"), DataType = "Int32", DefaultValue = JsonSerializer.SerializeToElement(0) }];
            properties["variable_id"] = JsonSerializer.SerializeToElement(variables[0].Id);
            properties["key"] = JsonSerializer.SerializeToElement("Счёт");
        }
        else if (type == GraphNodeTypes.MessageInt)
        {
            if (variables.Length == 0)
                variables = [new GraphVariable { Id = Guid.NewGuid(), Name = EditorLocalization.Get("GraphCounter"), DataType = "Int32", DefaultValue = JsonSerializer.SerializeToElement(0) }];
            properties["text"] = JsonSerializer.SerializeToElement(EditorLocalization.Get("GraphCountPrefix"));
            properties["variable_id"] = JsonSerializer.SerializeToElement(variables[0].Id);
        }
        else if (GraphNodeTypes.IsTileRoute2D(type))
        {
            var endpoints=_sceneEntities.OrderBy(id=>id).Take(2).ToArray();
            if(endpoints.Length!=2)throw new InvalidOperationException(EditorLocalization.Get("GraphTileRouteInvalid"));
            properties["entity_id"]=JsonSerializer.SerializeToElement(endpoints[0]);
            properties["other_entity_id"]=JsonSerializer.SerializeToElement(endpoints[1]);
            properties["padding_cells"]=JsonSerializer.SerializeToElement(4);
            if(type==GraphNodeTypes.ReadTileRouteLength2D)
            {
                if(variables.Length==0)variables=[new GraphVariable{Id=Guid.NewGuid(),Name=EditorLocalization.Get("GraphCounter"),DataType="Int32",DefaultValue=JsonSerializer.SerializeToElement(0)}];
                properties["variable_id"]=JsonSerializer.SerializeToElement(variables[0].Id);
            }

        }
        else if (type == GraphNodeTypes.BranchDistance2D)
        {
            var endpoints=_sceneEntities.OrderBy(id=>id).Take(2).ToArray();
            if(endpoints.Length!=2)throw new InvalidOperationException(EditorLocalization.Get("GraphDistanceInvalid"));
            properties["entity_id"]=JsonSerializer.SerializeToElement(endpoints[0]);
            properties["other_entity_id"]=JsonSerializer.SerializeToElement(endpoints[1]);
            properties["radius"]=JsonSerializer.SerializeToElement(50);
        }
        else if (type == GraphNodeTypes.BranchRay2D)
        {
            var endpoints = _sceneEntities.OrderBy(id => id).Take(2).ToArray();
            if (endpoints.Length != 2) throw new InvalidOperationException(EditorLocalization.Get("GraphRayInvalid"));
            properties["entity_id"] = JsonSerializer.SerializeToElement(endpoints[0]);
            properties["other_entity_id"] = JsonSerializer.SerializeToElement(endpoints[1]);
            properties["layer"] = JsonSerializer.SerializeToElement(1);
            properties["mask"] = JsonSerializer.SerializeToElement(255);
            properties["include_sensors"] = JsonSerializer.SerializeToElement(false);
        }
        else if (type == GraphNodeTypes.BranchRay3D)
        {
            var endpoints = _sceneObjects3D.OrderBy(id => id).Take(2).ToArray();
            if (endpoints.Length != 2) throw new InvalidOperationException(EditorLocalization.Get("GraphRay3DInvalid"));
            properties["from_3d_id"] = JsonSerializer.SerializeToElement(endpoints[0]);
            properties["to_3d_id"] = JsonSerializer.SerializeToElement(endpoints[1]);
            properties["mask"] = JsonSerializer.SerializeToElement(3);
        }
        else if(type==GraphNodeTypes.BranchGround3D)
        {
            var source=_physicalBodies3D.OrderBy(id=>id).FirstOrDefault();
            if(source==Guid.Empty)throw new InvalidOperationException(EditorLocalization.Get("GraphGround3DInvalid"));
            properties["object_3d_id"]=JsonSerializer.SerializeToElement(source);
            properties["mask"]=JsonSerializer.SerializeToElement(3);
            properties["distance_mm"]=JsonSerializer.SerializeToElement(120);
            properties["normal_percent"]=JsonSerializer.SerializeToElement(65);
        }
        else if(GraphNodeTypes.IsContactEvent3D(type))
        {
            var ids=_physicalBodies3D.OrderBy(id=>id).ToArray();
            var candidate=(from first in ids from second in ids where first.CompareTo(second)<0&&!ContactPairUsed3D(type,first,second)
                select (first,second)).FirstOrDefault();
            if(candidate.first==Guid.Empty||candidate.second==Guid.Empty)
                throw new InvalidOperationException(EditorLocalization.Get("GraphContactEvent3DInvalid"));
            properties["from_3d_id"]=JsonSerializer.SerializeToElement(candidate.first);
            properties["to_3d_id"]=JsonSerializer.SerializeToElement(candidate.second);
        }
        else if(type is GraphNodeTypes.BranchLastContact3D or GraphNodeTypes.BranchPersistentContact3D or GraphNodeTypes.BranchSensorContact3D)
        {
            var endpoints=_physicalBodies3D.OrderBy(id=>id).Take(2).ToArray();
            if(endpoints.Length!=2)throw new InvalidOperationException(EditorLocalization.Get("GraphContact3DInvalid"));
            properties["from_3d_id"]=JsonSerializer.SerializeToElement(endpoints[0]);
            properties["to_3d_id"]=JsonSerializer.SerializeToElement(endpoints[1]);
            if(type is GraphNodeTypes.BranchPersistentContact3D or GraphNodeTypes.BranchSensorContact3D)properties["contact_set"]=JsonSerializer.SerializeToElement(0);
        }
        else if (GraphNodeTypes.IsSphere3D(type))
        {
            var center=_sceneObjects3D.OrderBy(id=>id).FirstOrDefault();
            if(center==Guid.Empty)throw new InvalidOperationException(EditorLocalization.Get("GraphSphere3DInvalid"));
            properties["object_3d_id"]=JsonSerializer.SerializeToElement(center);
            properties["mask"]=JsonSerializer.SerializeToElement(3);
            properties["radius_tenths"]=JsonSerializer.SerializeToElement(10);
            if(type==GraphNodeTypes.ReadSphereCount3D)
            {
                if(variables.Length==0)
                    variables=[new GraphVariable{Id=Guid.NewGuid(),Name=EditorLocalization.Get("GraphCounter"),DataType="Int32",DefaultValue=JsonSerializer.SerializeToElement(0)}];
                properties["variable_id"]=JsonSerializer.SerializeToElement(variables[0].Id);
            }
        }
        else if (type == GraphNodeTypes.BranchArea2D)
        {
            var center = _sceneEntities.OrderBy(id => id).FirstOrDefault();
            if (center == Guid.Empty) throw new InvalidOperationException(EditorLocalization.Get("GraphAreaInvalid"));
            properties["entity_id"] = JsonSerializer.SerializeToElement(center);
            properties["half_width"] = JsonSerializer.SerializeToElement(50);
            properties["half_height"] = JsonSerializer.SerializeToElement(50);
            properties["layer"] = JsonSerializer.SerializeToElement(1);
            properties["mask"] = JsonSerializer.SerializeToElement(255);
            properties["include_sensors"] = JsonSerializer.SerializeToElement(false);
        }
        else if (type == GraphNodeTypes.CreateJoint2D)
        {
            var bodies = _solidBodies.Where(_sceneEntities.Contains).OrderBy(id=>id).ToArray();
            var owner = bodies.FirstOrDefault(_dynamicBodies.Contains);
            var target = bodies.FirstOrDefault(id=>id!=owner);
            if (owner == Guid.Empty || target == Guid.Empty) throw new InvalidOperationException(EditorLocalization.Get("GraphCreateJointInvalid"));
            properties["entity_id"] = JsonSerializer.SerializeToElement(owner);
            properties["other_entity_id"] = JsonSerializer.SerializeToElement(target);
            properties["length"] = JsonSerializer.SerializeToElement(100);
            properties["spring"] = JsonSerializer.SerializeToElement(false);
            properties["hertz_tenths"] = JsonSerializer.SerializeToElement(40);
            properties["damping_percent"] = JsonSerializer.SerializeToElement(70);
            properties["collide_connected"] = JsonSerializer.SerializeToElement(false);
        }
        else if (GraphNodeTypes.IsSpeed3D(type))
        {
            var target=_dynamicBodies3D.OrderBy(id=>id).FirstOrDefault();
            if(target==Guid.Empty)throw new InvalidOperationException(EditorLocalization.Get("GraphMotion3DTargetInvalid"));
            properties["object_3d_id"]=JsonSerializer.SerializeToElement(target);
            properties["speed_tenths"]=JsonSerializer.SerializeToElement(10);
        }
        else if (type == GraphNodeTypes.BranchBodySpeed2D)
        {
            var target=_dynamicBodies.OrderBy(id=>id).FirstOrDefault();
            if(target==Guid.Empty) throw new InvalidOperationException(EditorLocalization.Get("GraphBodySpeedInvalid"));
            properties["entity_id"]=JsonSerializer.SerializeToElement(target);
            properties["speed_tenths"]=JsonSerializer.SerializeToElement(10);
        }
        else if (type is GraphNodeTypes.BranchJointLength2D or GraphNodeTypes.BreakJoint2D)
        {
            var owner = _solidBodies.Where(_sceneEntities.Contains).OrderBy(id => id).FirstOrDefault();
            if (owner == Guid.Empty) throw new InvalidOperationException(EditorLocalization.Get("GraphJointInvalid"));
            properties["entity_id"] = JsonSerializer.SerializeToElement(owner);
            if (type == GraphNodeTypes.BranchJointLength2D) properties["length"] = JsonSerializer.SerializeToElement(100);
        }
        else if (IsContactEvent(type))
        {
            bool sensor = GraphNodeTypes.IsSensorEvent(type);
            var firstIds = sensor ? _triggers.Where(_sceneEntities.Contains) : _dynamicBodies.Where(_solidBodies.Contains);
            var secondIds = sensor ? _dynamicBodies.Where(_solidBodies.Contains) : _solidBodies;
            var candidate = (from first in firstIds.OrderBy(id => id)
                             from second in secondIds.OrderBy(id => id)
                             where first != second && !ContactPairUsed(type, first, second)
                             select (first, second)).FirstOrDefault();
            if (candidate.first == Guid.Empty || candidate.second == Guid.Empty)
                throw new InvalidOperationException(EditorLocalization.Get(sensor ? "GraphSensorInvalid" : "GraphContactInvalid"));
            properties["entity_id"] = JsonSerializer.SerializeToElement(candidate.first);
            properties["other_entity_id"] = JsonSerializer.SerializeToElement(candidate.second);
        }
        else if (IsTrigger(type))
        {
            var used = Document.Nodes.Where(n => n.NodeTypeId == type).Select(n => ReadId(n, "entity_id")).ToHashSet();
            var trigger = _triggers.OrderBy(id => id).FirstOrDefault(id => !used.Contains(id));
            if (trigger == Guid.Empty) throw new InvalidOperationException(EditorLocalization.Get("GraphNoTrigger"));
            properties["entity_id"] = JsonSerializer.SerializeToElement(trigger);
        }
        else if (type == GraphNodeTypes.UiClick)
        {
            var used = Document.Nodes.Where(n => n.NodeTypeId == type).Select(n => ReadId(n, "button_id")).ToHashSet();
            var button = _sceneButtons.OrderBy(id => id).FirstOrDefault(id => !used.Contains(id));
            if (button == Guid.Empty) throw new InvalidOperationException(EditorLocalization.Get("GraphUiInvalid"));
            properties["button_id"] = JsonSerializer.SerializeToElement(button);
        }
        else if (IsKeyEvent(type))
        {
            var key = FreeInputKeys(eventOwner,type).FirstOrDefault();
            if (key is null) throw new InvalidOperationException(EditorLocalization.Get("GraphKeyInvalid"));
            properties["key"] = JsonSerializer.SerializeToElement(key);
        }
        else if (type == GraphNodeTypes.SetHudVisible)
        {
            var element = _hudElements.OrderBy(id => id).FirstOrDefault();
            if (element == Guid.Empty) throw new InvalidOperationException(EditorLocalization.Get("GraphHudTargetInvalid"));
            properties["element_id"] = JsonSerializer.SerializeToElement(element);
            properties["visible"] = JsonSerializer.SerializeToElement(false);
        }
        else if (type == GraphNodeTypes.SetHudButtonEnabled)
        {
            var button = _sceneButtons.OrderBy(id => id).FirstOrDefault();
            if (button == Guid.Empty) throw new InvalidOperationException(EditorLocalization.Get("GraphUiInvalid"));
            properties["button_id"] = JsonSerializer.SerializeToElement(button);
            properties["enabled"] = JsonSerializer.SerializeToElement(false);
        }
        else if (type is GraphNodeTypes.SetHudText or GraphNodeTypes.SetHudButtonText)
        {
            bool button = type == GraphNodeTypes.SetHudButtonText;
            var element = (button ? _sceneButtons : _hudTexts).OrderBy(id => id).FirstOrDefault();
            if (element == Guid.Empty) throw new InvalidOperationException(EditorLocalization.Get(button ? "GraphHudButtonTextTargetInvalid" : "GraphHudTextTargetInvalid"));
            properties[button ? "button_id" : "element_id"] = JsonSerializer.SerializeToElement(element);
            properties["text"] = JsonSerializer.SerializeToElement(EditorLocalization.Get("GraphHudTextDefault"));
        }
        else if (type is GraphNodeTypes.SelectAnimation or GraphNodeTypes.AnimationCompleted or GraphNodeTypes.BranchAnimationClip)
        {
            var pair = _animationClips.OrderBy(item => item.Key)
                .SelectMany(item => item.Value.Order().Select(clip => (Entity: item.Key, Clip: clip)))
                .FirstOrDefault(pair => type != GraphNodeTypes.AnimationCompleted || !AnimationCompletionUsed(pair.Entity, pair.Clip));
            if (pair.Entity == Guid.Empty) throw new InvalidOperationException(EditorLocalization.Get("GraphAnimationClipInvalid"));
            properties["entity_id"] = JsonSerializer.SerializeToElement(pair.Entity);
            properties["clip_id"] = JsonSerializer.SerializeToElement(pair.Clip);
        }
        else if (type == GraphNodeTypes.AnimationMarker)
        {
            var pair = _animationMarkers.OrderBy(item=>item.Key)
                .SelectMany(item=>item.Value.Order().Select(marker=>(Entity:item.Key, Marker:marker)))
                .FirstOrDefault(pair=>!AnimationMarkerUsed(pair.Entity,pair.Marker));
            if(pair.Entity==Guid.Empty) throw new InvalidOperationException(EditorLocalization.Get("GraphAnimationMarkerInvalid"));
            properties["entity_id"]=JsonSerializer.SerializeToElement(pair.Entity);
            properties["marker_id"]=JsonSerializer.SerializeToElement(pair.Marker);
        }
        else if (type == GraphNodeTypes.ControlAnimation)
        {
            var entity = _sceneAnimations.OrderBy(id => id).FirstOrDefault();
            if (entity == Guid.Empty) throw new InvalidOperationException(EditorLocalization.Get("GraphAnimationInvalid"));
            properties["entity_id"] = JsonSerializer.SerializeToElement(entity);
            properties["action"] = JsonSerializer.SerializeToElement("restart");
        }
        else if (type == GraphNodeTypes.SetAmbientLight) properties["percent"] = JsonSerializer.SerializeToElement(100);
        else if(GraphNodeTypes.IsFreeTransform3DCommand(type))
        {
            var target=_positionTargets3D.OrderBy(id=>id).FirstOrDefault();
            if(target==Guid.Empty)throw new InvalidOperationException(EditorLocalization.Get("GraphPosition3DTargetInvalid"));
            properties["object_3d_id"]=JsonSerializer.SerializeToElement(target);
            bool scale=type==GraphNodeTypes.SetScale3D;
            properties[scale?"x_percent":"x_tenths"]=JsonSerializer.SerializeToElement(scale?100:type is GraphNodeTypes.Translate3D or GraphNodeTypes.Rotate3D?1:0);
            properties[scale?"y_percent":"y_tenths"]=JsonSerializer.SerializeToElement(scale?100:0);
            properties[scale?"z_percent":"z_tenths"]=JsonSerializer.SerializeToElement(scale?100:0);
        }
        else if (GraphNodeTypes.IsMotion3D(type))
        {
            var target = _dynamicBodies3D.OrderBy(id => id).FirstOrDefault();
            if (target == Guid.Empty) throw new InvalidOperationException(EditorLocalization.Get("GraphMotion3DTargetInvalid"));
            properties["object_3d_id"] = JsonSerializer.SerializeToElement(target);
            properties["x_tenths"] = JsonSerializer.SerializeToElement(10);
            properties["y_tenths"] = JsonSerializer.SerializeToElement(0);
            properties["z_tenths"] = JsonSerializer.SerializeToElement(0);
        }
        else if (type is GraphNodeTypes.SetColor3D or GraphNodeTypes.SetVisible3D)
        {
            var target = _sceneObjects3D.OrderBy(id => id).FirstOrDefault();
            if (target == Guid.Empty) throw new InvalidOperationException(EditorLocalization.Get("GraphColor3DInvalid"));
            properties["object_3d_id"] = JsonSerializer.SerializeToElement(target);
            if (type == GraphNodeTypes.SetVisible3D) properties["visible"] = JsonSerializer.SerializeToElement(false);
            else properties["rgb"] = JsonSerializer.SerializeToElement(GraphNodeTypes.MaxSpriteTint);
        }
        else if (type is GraphNodeTypes.SetVisible or GraphNodeTypes.SetOpacity or GraphNodeTypes.SetMirror or GraphNodeTypes.SetTint or GraphNodeTypes.ParticleBurst or GraphNodeTypes.SetLightIntensity or GraphNodeTypes.SetLightCone or GraphNodeTypes.SetLightRadius or GraphNodeTypes.SetLightColor or GraphNodeTypes.SetLightTint or GraphNodeTypes.FollowCamera)
        {
            var entity = (type is GraphNodeTypes.SetLightIntensity or GraphNodeTypes.SetLightCone or GraphNodeTypes.SetLightRadius or GraphNodeTypes.SetLightColor or GraphNodeTypes.SetLightTint ? _sceneLights : type == GraphNodeTypes.ParticleBurst ? _sceneEmitters : _sceneEntities).OrderBy(id => id).FirstOrDefault();
            if (entity == Guid.Empty) throw new InvalidOperationException(EditorLocalization.Get("GraphVisualTargetInvalid"));
            properties["entity_id"] = JsonSerializer.SerializeToElement(entity);
            if (type == GraphNodeTypes.SetVisible) properties["visible"] = JsonSerializer.SerializeToElement(false);
            if (type is GraphNodeTypes.SetOpacity or GraphNodeTypes.SetLightIntensity or GraphNodeTypes.SetLightTint) properties["percent"] = JsonSerializer.SerializeToElement(100);
            if (type == GraphNodeTypes.SetLightCone) properties["degrees"] = JsonSerializer.SerializeToElement(360);
            if (type == GraphNodeTypes.SetLightRadius) properties["radius"] = JsonSerializer.SerializeToElement(180);
            if (type == GraphNodeTypes.SetMirror) properties["mode"] = JsonSerializer.SerializeToElement(0);
            if (type is GraphNodeTypes.SetTint or GraphNodeTypes.SetLightColor) properties["rgb"] = JsonSerializer.SerializeToElement(GraphNodeTypes.MaxSpriteTint);
            if (type == GraphNodeTypes.ParticleBurst) properties["count"] = JsonSerializer.SerializeToElement(24);
        }
        else if (type == GraphNodeTypes.ChangeScene)
        {
            var target = _sceneTargets.OrderBy(id => id).FirstOrDefault();
            if (target == Guid.Empty) throw new InvalidOperationException(EditorLocalization.Get("GraphSceneInvalid"));
            properties["scene_id"] = JsonSerializer.SerializeToElement(target);
        }
        else if (type == GraphNodeTypes.SessionIntChanged)
        {
            properties["key"] = JsonSerializer.SerializeToElement("Счёт");
            properties["change_direction"] = JsonSerializer.SerializeToElement(0);
        }
        else if (type == GraphNodeTypes.Timer)
        {
            properties["interval_ticks"] = JsonSerializer.SerializeToElement(60);
            properties["repeat"] = JsonSerializer.SerializeToElement(true);
        }
        else if (type == GraphNodeTypes.ZoomCamera)
            properties["percent"] = JsonSerializer.SerializeToElement(150);
        else if (type == GraphNodeTypes.ChangeHealth)
            properties["value"] = JsonSerializer.SerializeToElement(-10);
        else if (type is GraphNodeTypes.ApplyImpulse2D or GraphNodeTypes.SetVelocity2D)
        {
            var entity = _dynamicBodies.OrderBy(id => id).FirstOrDefault();
            if (entity == Guid.Empty) throw new InvalidOperationException(EditorLocalization.Get("GraphImpulseTargetInvalid"));
            properties["entity_id"] = JsonSerializer.SerializeToElement(entity);
            properties["x_tenths"] = JsonSerializer.SerializeToElement(10);
            properties["y_tenths"] = JsonSerializer.SerializeToElement(0);
        }
        else if (type is GraphNodeTypes.SetAngularVelocity2D or GraphNodeTypes.ApplyAngularImpulse2D)
        {
            var entity=_angularBodies.OrderBy(id=>id).FirstOrDefault();
            if(entity==Guid.Empty) throw new InvalidOperationException(EditorLocalization.Get("GraphAngularTargetInvalid"));
            properties["entity_id"]=JsonSerializer.SerializeToElement(entity);
            properties["angular_units"]=JsonSerializer.SerializeToElement(10);
        }
        else if (GraphNodeTypes.IsTransformCommand(type))
        {
            var entity = _transformTargets.OrderBy(id => id).FirstOrDefault();
            if (entity == Guid.Empty) throw new InvalidOperationException(EditorLocalization.Get("GraphTransformTargetInvalid"));
            properties["entity_id"] = JsonSerializer.SerializeToElement(entity);
            if (GraphNodeTypes.IsPairTransformCommand(type))
            {
                properties["x"] = JsonSerializer.SerializeToElement(type == GraphNodeTypes.SetScale2D ? 100 : type == GraphNodeTypes.Translate2D ? 10 : 0);
                properties["y"] = JsonSerializer.SerializeToElement(type == GraphNodeTypes.SetScale2D ? 100 : 0);
            }
            else properties["degrees"] = JsonSerializer.SerializeToElement(type == GraphNodeTypes.Rotate2D ? 10 : 0);
        }
        else if (type == GraphNodeTypes.PlayerSpeed)
            properties["percent"] = JsonSerializer.SerializeToElement(100);
        else if (IsInteger(type)||type==GraphNodeTypes.RandomInt)
        {
            if (variables.Length == 0)
                variables = [new GraphVariable { Id = Guid.NewGuid(), Name = EditorLocalization.Get("GraphCounter"), DataType = "Int32", DefaultValue = JsonSerializer.SerializeToElement(0) }];
            properties["variable_id"] = JsonSerializer.SerializeToElement(variables[0].Id);
            properties["value"] = JsonSerializer.SerializeToElement(1);
        }
        var node = new GraphNode { Id = Guid.NewGuid(), NodeVersion = 1, NodeTypeId = type, Position = Position(x, y), Properties = properties, Ports = GraphNodeTypes.Ports(type) };
        var events = Document.Events;
        if (IsEvent(type))
            events = events.Append(new GraphEvent { Id = Guid.NewGuid(), EntryNodeId = node.Id, EventTypeId = type, Name = type==GraphNodeTypes.UserEvent?NextUserEventName():type, PayloadParameters = [] }).ToArray();
        var next=Document with { Nodes = Document.Nodes.Append(node).ToArray(), Variables = variables, Events = events };
        if(eventOwner is Guid exactOwner)next=WithObjectRuleOwners(next,[new(node.Id,exactOwner)]);
        return (next,node.Id);
    }

    /// <summary>Stage both wiring and binding off-document so validation failures never leave a partial node.</summary>
    internal Guid AddVariableOperation(Guid variable,string type,int value,Guid? operand,GraphPosition position,
        (Guid Id,string Port)? output)
    {
        if(!Document.Variables.Any(v=>v.Id==variable)||!(IsInteger(type)||type==GraphNodeTypes.MessageInt))
            throw new InvalidOperationException(EditorLocalization.Get("GraphVariableInvalid"));
        var step=PrepareStep(type,position,output,new StepValues("",variable,value,operand));
        return ApplyStep(step);
    }

    internal sealed record StepValues(string Text, Guid? Reference, int Value, Guid? Operand=null, bool Repeat=true, bool Visible=true);
    internal sealed record PreparedStep(GraphDocument Original,GraphDocument Result,Guid Id);

    // Keep creation, automatic counter creation, wiring and property validation outside live history.
    internal PreparedStep PrepareStep(string type,GraphPosition position,(Guid Id,string Port)? output,StepValues values)
    {
        var next=CreateIsolatedDraft();
        Guid id;
        if(output is { } source)
        {
            bool linked=Document.Connections.Any(e=>e.FromNodeId==source.Id&&e.FromPortId==source.Port);
            id=linked?next.InsertOnConnection(source.Id,source.Port,type,position.X,position.Y):
                next.AppendOnOutput(source.Id,source.Port,type,position.X,position.Y);
        }
        else id=next.AddNode(type,position.X,position.Y);
        var reference=values.Reference;
        if(reference is null&&(IsInteger(type)||type==GraphNodeTypes.MessageInt))
            reference=ReadId(next.Find(id)!,"variable_id");
        next.SetProperties(id,values.Text,reference,values.Value,repeat:values.Repeat,
            operandVariable:values.Operand,visible:values.Visible);
        return new PreparedStep(Document,next.Document,id);
    }

    // Reject a preview if anything changed while its picker was closing.
    internal Guid ApplyStep(PreparedStep step)
    {
        if(!ReferenceEquals(Document,step.Original))
            throw new InvalidOperationException(EditorLocalization.Get("GraphQuickAddStale"));
        Change(step.Result);
        return step.Id;
    }

    internal string[] QuickKeys(string type)=>FreeInputKeys(null,type).ToArray();
    // Filter the picker with the same component sets used when committing an action.
    internal bool IsQuickTarget(Guid id,string type)=>_sceneEntities.Contains(id)&&(type switch
    {
        GraphNodeTypes.ParticleBurst=>_sceneEmitters.Contains(id),
        GraphNodeTypes.SetLightIntensity or GraphNodeTypes.SetLightColor or GraphNodeTypes.SetLightTint or
            GraphNodeTypes.SetLightRadius or GraphNodeTypes.SetLightCone=>_sceneLights.Contains(id),
        _=>true
    });

    /// <summary>Only an unconnected Flow output can append a new compatible node without replacing any edge.</summary>
    internal bool CanAppendOnOutput(Guid source,string port,string type)
    {
        if(type==GraphNodeTypes.EmitUserEvent&&UserEvents().Length==0)return false;
        if(!Types.Contains(type)||Document.Nodes.Length>=GraphCompiler.MaxGraphNodes||
            Document.Connections.Length>=GraphCompiler.MaxGraphConnections||Find(source) is not { } origin||
            Document.Connections.Any(edge=>edge.FromNodeId==source&&edge.FromPortId==port)||
            !GraphNodeTypes.Ports(origin.NodeTypeId).Any(p=>p.Id==port&&p.Direction=="output"&&p.DataType=="Flow")||
            !GraphNodeTypes.Ports(type).Any(p=>p is {Id:"in",Direction:"input",DataType:"Flow"}))return false;
        // A known function uses Return; an authored event uses End. Ambiguous/unowned draft regions
        // still allow ordinary nodes and retain the standard compiler diagnostics.
        var function=FunctionScope(source);
        return type!=GraphNodeTypes.ReturnFunction?type!=GraphNodeTypes.End||function is null:function is not null;
    }

    /// <summary>Create the new node and its sole incoming edge in one authored history transaction.</summary>
    internal Guid AppendOnOutput(Guid source,string port,string type,double x,double y,Guid? functionId=null)
    {
        if(!CanAppendOnOutput(source,port,type))
            throw new InvalidOperationException(EditorLocalization.Get("GraphQuickConnectStale"));
        var (next,id)=BuildAddedNode(type,x,y,functionId);
        var edge=new GraphConnection{Id=Guid.NewGuid(),FromNodeId=source,FromPortId=port,ToNodeId=id,ToPortId="in"};
        Change(next with{Connections=Document.Connections.Append(edge).ToArray()});
        return id;
    }

    /// <summary>Only a single Flow input and single Flow output can preserve an existing route.</summary>
    internal bool CanInsertOnConnection(Guid source, string port, string type)
    {
        if(type==GraphNodeTypes.EmitUserEvent&&UserEvents().Length==0)return false;
        if (!Types.Contains(type) || Document.Nodes.Length >= GraphCompiler.MaxGraphNodes ||
            Document.Connections.Length >= GraphCompiler.MaxGraphConnections) return false;
        var ports = GraphNodeTypes.Ports(type);
        if (ports.Length != 2 || !ports.Any(p => p is { Id: "in", Direction: "input", DataType: "Flow" }) ||
            !ports.Any(p => p is { Id: "out", Direction: "output", DataType: "Flow" })) return false;
        var outgoing = Document.Connections.Where(edge => edge.FromNodeId == source && edge.FromPortId == port).ToArray();
        return outgoing.Length == 1 && outgoing[0].Id != Guid.Empty && outgoing[0].ToNodeId != source &&
            outgoing[0].ToPortId == "in" && Find(source) is { } from && Find(outgoing[0].ToNodeId) is { } to &&
            GraphNodeTypes.Ports(from.NodeTypeId).Any(p => p.Id == port && p.Direction == "output" && p.DataType == "Flow") &&
            GraphNodeTypes.Ports(to.NodeTypeId).Any(p => p is { Id: "in", Direction: "input", DataType: "Flow" });
    }

    /// <summary>Insert a new ordinary node into one exact edge in one undoable operation.
    /// Preserve the source edge UUID and every other branch; reject incomplete prerequisites before any change.</summary>
    internal Guid InsertOnConnection(Guid source, string port, string type, double x, double y, Guid? functionId = null)
    {
        if (!CanInsertOnConnection(source, port, type))
            throw new InvalidOperationException(EditorLocalization.Get("GraphInsertConnectionUnavailable"));
        var edge = Document.Connections.Single(e => e.FromNodeId == source && e.FromPortId == port);
        var (next, id) = BuildAddedNode(type, x, y, functionId);
        var replacement = edge with { ToNodeId = id };
        var continuation = new GraphConnection { Id = Guid.NewGuid(), FromNodeId = id, FromPortId = "out",
            ToNodeId = edge.ToNodeId, ToPortId = edge.ToPortId };
        Change(next with { Connections = Document.Connections.SelectMany(e => ReferenceEquals(e, edge)
            ? new[] { replacement, continuation } : new[] { e }).ToArray() });
        return id;
    }

    /// <summary>Checks and replaces the editable properties of one supported node.</summary>
    internal void SetProperties(Guid id, string text, Guid? reference, int value, bool repeat = true, Guid? operandVariable = null, bool visible = true, bool loopAudio = false, Guid? animationClipId = null, int secondaryValue = 0, Guid? otherEntity = null, int areaHalfWidth = 0, int areaHalfHeight = 0, int jointHertzTenths = 40, int jointDampingPercent = 70, bool jointCollideConnected = false, Guid? secondaryOperandVariable = null, int tertiaryValue = 0, Guid? tertiaryOperandVariable = null, Guid? animationMarkerId = null, string? sessionOperation = null,Guid? watchVariable=null,int watchDirection=0,int? watchThreshold=null,bool rayCoincidentClear=false)
    {
        var node = Find(id) ?? throw new InvalidOperationException();
        if(node.NodeTypeId==GraphNodeTypes.UserEvent){RenameUserEvent(id,text);return;}
        if(node.NodeTypeId==GraphNodeTypes.EmitUserEvent){SetUserEventTarget(id,reference??Guid.Empty);return;}
        var properties = new Dictionary<string, JsonElement>();
        if (node.NodeTypeId == GraphNodeTypes.CallFunction)
        {
            if(reference is not Guid function || !LocalFunctions().Any(f=>f.Id==function))
                throw new InvalidOperationException(EditorLocalization.Get("GraphFunctionMissing"));
            if(ReadId(node,"function_id")==function)return;
            properties["function_id"]=JsonSerializer.SerializeToElement(function);
        }
        else if (node.NodeTypeId == GraphNodeTypes.Message)
        {
            if (text.Length is < 1 or > 300) throw new InvalidOperationException(EditorLocalization.Get("GraphMessageInvalid"));
            properties["text"] = JsonSerializer.SerializeToElement(text);
        }
        else if (node.NodeTypeId == GraphNodeTypes.PlayMaterialAudio)
        {
            if (reference is not Guid target || !_sceneEntities.Contains(target))
                throw new InvalidOperationException(EditorLocalization.Get("GraphVisualTargetInvalid"));
            properties["entity_id"] = JsonSerializer.SerializeToElement(target);
        }
        else if (node.NodeTypeId is GraphNodeTypes.PlayAudio or GraphNodeTypes.StopAudio or GraphNodeTypes.SetAudioVolume)
        {
            if (!GraphCompiler.IsAudioAssetPath(text) || value is < 0 or > 100)
                throw new InvalidOperationException(EditorLocalization.Get("GraphAudioInvalid"));
            properties["asset_path"] = JsonSerializer.SerializeToElement(text);
            if (node.NodeTypeId is GraphNodeTypes.PlayAudio or GraphNodeTypes.SetAudioVolume) properties["volume"] = JsonSerializer.SerializeToElement(value);
            if (node.NodeTypeId == GraphNodeTypes.PlayAudio) properties["loop"] = JsonSerializer.SerializeToElement(loopAudio);
        }
        else if (GraphNodeTypes.IsSpeedRead3D(node.NodeTypeId))
        {
            if(reference is not Guid target || !_dynamicBodies3D.Contains(target) ||
                otherEntity is not Guid destination || !VariablesForNode(id).Any(v=>v.Id==destination))
                throw new InvalidOperationException(EditorLocalization.Get("GraphSpeedRead3DInvalid"));
            properties["object_3d_id"]=JsonSerializer.SerializeToElement(target);
            properties["variable_id"]=JsonSerializer.SerializeToElement(destination);
        }
        else if(node.NodeTypeId is GraphNodeTypes.ReadPosition3D or GraphNodeTypes.ReadPose3D)
        {
            if(reference is not Guid target||!_sceneObjects3D.Contains(target)||
                otherEntity is not Guid destination||!VariablesForNode(id).Any(v=>v.Id==destination)||
                !(node.NodeTypeId==GraphNodeTypes.ReadPose3D?GraphNodeTypes.IsPose3DSource(text):GraphNodeTypes.IsPosition3DSource(text)))
                throw new InvalidOperationException(EditorLocalization.Get(node.NodeTypeId==GraphNodeTypes.ReadPose3D?"GraphPose3DInvalid":"GraphPosition3DInvalid"));
            properties["object_3d_id"]=JsonSerializer.SerializeToElement(target);
            properties["variable_id"]=JsonSerializer.SerializeToElement(destination);
            properties["source"]=JsonSerializer.SerializeToElement(text);
        }
        else if (node.NodeTypeId == GraphNodeTypes.ReadTransform2D)
        {
            if (reference is not Guid entity || !_sceneEntities.Contains(entity) ||
                otherEntity is not Guid destination || !VariablesForNode(id).Any(v=>v.Id==destination) ||
                !GraphNodeTypes.IsTransformReadSource(text))
                throw new InvalidOperationException(EditorLocalization.Get("GraphPoseReadInvalid"));
            properties["entity_id"]=JsonSerializer.SerializeToElement(entity);
            properties["variable_id"]=JsonSerializer.SerializeToElement(destination);
            properties["source"]=JsonSerializer.SerializeToElement(text);
        }
        else if (node.NodeTypeId == GraphNodeTypes.ReadAnimationState)
        {
            if(reference is not Guid entity || !_sceneAnimations.Contains(entity) ||
                otherEntity is not Guid destination || !VariablesForNode(id).Any(v=>v.Id==destination) ||
                !GraphNodeTypes.IsAnimationReadSource(text))
                throw new InvalidOperationException(EditorLocalization.Get("GraphAnimationReadInvalid"));
            properties["entity_id"]=JsonSerializer.SerializeToElement(entity);
            properties["variable_id"]=JsonSerializer.SerializeToElement(destination);
            properties["source"]=JsonSerializer.SerializeToElement(text);
        }
        else if (node.NodeTypeId == GraphNodeTypes.ReadGameInt)
        {
            if (!GraphNodeTypes.IsGameReadSource(text) || reference is not Guid variable || !VariablesForNode(id).Any(v => v.Id == variable))
                throw new InvalidOperationException(EditorLocalization.Get("GraphGameReadInvalid"));
            properties["variable_id"] = JsonSerializer.SerializeToElement(variable);
            properties["source"] = JsonSerializer.SerializeToElement(text);
        }
        else if(node.NodeTypeId==GraphNodeTypes.BehaviourIntEvent)
        {
            string endpoint=string.IsNullOrEmpty(text)?ReadValue(node,"signal"):text;
            if(reference is not Guid entity||!_behaviourKinds.TryGetValue(entity,out var mode)||
                !GraphIntEndpointCatalog.Supports(mode,endpoint,GraphIntEndpointDirection.Event)||
                otherEntity is not Guid variable||!VariablesForNode(id).Any(v=>v.Id==variable)||BehaviourEventUsed(entity,endpoint,id))
                throw new InvalidOperationException(EditorLocalization.Get("GraphBehaviourIntEventInvalid"));
            properties["entity_id"]=JsonSerializer.SerializeToElement(entity);
            properties["signal"]=JsonSerializer.SerializeToElement(endpoint);
            properties["variable_id"]=JsonSerializer.SerializeToElement(variable);
        }
        else if(node.NodeTypeId==GraphNodeTypes.SendBehaviourInt)
        {
            string endpoint=string.IsNullOrEmpty(text)?ReadValue(node,"signal"):text;
            if(reference is not Guid entity||!_behaviourKinds.TryGetValue(entity,out var mode)||
                !GraphIntEndpointCatalog.Supports(mode,endpoint,GraphIntEndpointDirection.Command))
                throw new InvalidOperationException(EditorLocalization.Get("GraphSignalUnavailable"));
            properties["entity_id"]=JsonSerializer.SerializeToElement(entity);
            properties["signal"]=JsonSerializer.SerializeToElement(endpoint);
            if(operandVariable is Guid operand)
            {
                if(!VariablesForNode(id).Any(v=>v.Id==operand))throw new InvalidOperationException(EditorLocalization.Get("GraphVariableInvalid"));
                properties["operand_variable_id"]=JsonSerializer.SerializeToElement(operand);
            }
            else properties["value"]=JsonSerializer.SerializeToElement(value);
        }
        else if (GraphNodeTypes.IsSessionDirect(node.NodeTypeId))
        {
            if (!GraphSessionState.IsValidKey(text) || !GraphNodeTypes.IsSessionOperation(node.NodeTypeId,sessionOperation))
                throw new InvalidOperationException(EditorLocalization.Get("GraphSessionDirectInvalid"));
            properties["key"] = JsonSerializer.SerializeToElement(text);
            properties["operation"] = JsonSerializer.SerializeToElement(sessionOperation);
            if (operandVariable is Guid operand)
            {
                if (!VariablesForNode(id).Any(v => v.Id == operand))
                    throw new InvalidOperationException(EditorLocalization.Get("GraphVariableInvalid"));
                properties["operand_variable_id"] = JsonSerializer.SerializeToElement(operand);
            }
            else properties["value"] = JsonSerializer.SerializeToElement(value);
        }
        else if (GraphNodeTypes.IsSession(node.NodeTypeId))
        {
            if (!GraphSessionState.IsValidKey(text) || reference is not Guid variable || !VariablesForNode(id).Any(v => v.Id == variable))
                throw new InvalidOperationException(EditorLocalization.Get("GraphSessionInvalid"));
            properties["variable_id"] = JsonSerializer.SerializeToElement(variable);
            properties["key"] = JsonSerializer.SerializeToElement(text);
        }
        else if (node.NodeTypeId == GraphNodeTypes.MessageInt)
        {
            if (text.Length > 280 || reference is not Guid variable || !VariablesForNode(id).Any(v => v.Id == variable))
                throw new InvalidOperationException(EditorLocalization.Get("GraphIntMessageInvalid"));
            properties["text"] = JsonSerializer.SerializeToElement(text);
            properties["variable_id"] = JsonSerializer.SerializeToElement(variable);
        }
        else if (GraphNodeTypes.IsTileRoute2D(node.NodeTypeId))
        {
            if(reference is not Guid from||otherEntity is not Guid to||from==to||
                !_sceneEntities.Contains(from)||!_sceneEntities.Contains(to)||!GraphNodeTypes.ValidTileRoutePadding(value))
                throw new InvalidOperationException(EditorLocalization.Get("GraphTileRouteInvalid"));
            properties["entity_id"]=JsonSerializer.SerializeToElement(from);
            properties["other_entity_id"]=JsonSerializer.SerializeToElement(to);
            properties["padding_cells"]=JsonSerializer.SerializeToElement(value);
            if(node.NodeTypeId==GraphNodeTypes.ReadTileRouteLength2D)
            {
                if(secondaryOperandVariable is not Guid destination||!VariablesForNode(id).Any(v=>v.Id==destination))
                    throw new InvalidOperationException(EditorLocalization.Get("GraphVariableInvalid"));
                properties["variable_id"]=JsonSerializer.SerializeToElement(destination);
            }

        }
        else if (node.NodeTypeId == GraphNodeTypes.BranchDistance2D)
        {
            if(reference is not Guid from||otherEntity is not Guid to||from==to||
                !_sceneEntities.Contains(from)||!_sceneEntities.Contains(to)||!GraphNodeTypes.ValidDistance2D(value))
                throw new InvalidOperationException(EditorLocalization.Get("GraphDistanceInvalid"));
            properties["entity_id"]=JsonSerializer.SerializeToElement(from);
            properties["other_entity_id"]=JsonSerializer.SerializeToElement(to);
            properties["radius"]=JsonSerializer.SerializeToElement(value);
        }
        else if (node.NodeTypeId == GraphNodeTypes.BranchRay2D)
        {
            if (reference is not Guid from || otherEntity is not Guid to || from == to ||
                !_sceneEntities.Contains(from) || !_sceneEntities.Contains(to) || !GraphNodeTypes.ValidRayFilter(value, secondaryValue))
                throw new InvalidOperationException(EditorLocalization.Get("GraphRayInvalid"));
            properties["entity_id"] = JsonSerializer.SerializeToElement(from);
            properties["other_entity_id"] = JsonSerializer.SerializeToElement(to);
            properties["layer"] = JsonSerializer.SerializeToElement(value);
            properties["mask"] = JsonSerializer.SerializeToElement(secondaryValue);
            properties["include_sensors"] = JsonSerializer.SerializeToElement(visible);
            if(rayCoincidentClear||node.Properties.ContainsKey("coincident_clear"))
                properties["coincident_clear"]=JsonSerializer.SerializeToElement(true);
        }
        else if (node.NodeTypeId == GraphNodeTypes.BranchRay3D)
        {
            if (reference is not Guid from || otherEntity is not Guid to || from == to ||
                !_sceneObjects3D.Contains(from) || !_sceneObjects3D.Contains(to) || !GraphNodeTypes.ValidRay3DMask(value))
                throw new InvalidOperationException(EditorLocalization.Get("GraphRay3DInvalid"));
            properties["from_3d_id"] = JsonSerializer.SerializeToElement(from);
            properties["to_3d_id"] = JsonSerializer.SerializeToElement(to);
            properties["mask"] = JsonSerializer.SerializeToElement(value);
        }
        else if(node.NodeTypeId==GraphNodeTypes.BranchGround3D)
        {
            if(reference is not Guid source||!_physicalBodies3D.Contains(source)||
                !GraphNodeTypes.ValidGround3D(secondaryValue,tertiaryValue,value))
                throw new InvalidOperationException(EditorLocalization.Get("GraphGround3DInvalid"));
            properties["object_3d_id"]=JsonSerializer.SerializeToElement(source);
            properties["mask"]=JsonSerializer.SerializeToElement(value);
            properties["distance_mm"]=JsonSerializer.SerializeToElement(secondaryValue);
            properties["normal_percent"]=JsonSerializer.SerializeToElement(tertiaryValue);
        }
        else if(GraphNodeTypes.IsContactEvent3D(node.NodeTypeId))
        {
            if(reference is not Guid first||otherEntity is not Guid second||first==second||!_physicalBodies3D.Contains(first)||
                !_physicalBodies3D.Contains(second)||ContactPairUsed3D(node.NodeTypeId,first,second,id))
                throw new InvalidOperationException(EditorLocalization.Get("GraphContactEvent3DInvalid"));
            properties["from_3d_id"]=JsonSerializer.SerializeToElement(first);
            properties["to_3d_id"]=JsonSerializer.SerializeToElement(second);
        }
        else if(node.NodeTypeId is GraphNodeTypes.BranchLastContact3D or GraphNodeTypes.BranchPersistentContact3D or GraphNodeTypes.BranchSensorContact3D)
        {
            if(reference is not Guid from||otherEntity is not Guid to||from==to||!_physicalBodies3D.Contains(from)||!_physicalBodies3D.Contains(to))
                throw new InvalidOperationException(EditorLocalization.Get("GraphContact3DInvalid"));
            properties["from_3d_id"]=JsonSerializer.SerializeToElement(from);
            properties["to_3d_id"]=JsonSerializer.SerializeToElement(to);
            if(node.NodeTypeId is GraphNodeTypes.BranchPersistentContact3D or GraphNodeTypes.BranchSensorContact3D)
            {
                if(!GraphNodeTypes.ValidPersistentContactSet(value))
                    throw new InvalidOperationException(EditorLocalization.Get("GraphPersistentContact3DInvalid"));
                properties["contact_set"]=JsonSerializer.SerializeToElement(value);
            }
        }
        else if (GraphNodeTypes.IsSphere3D(node.NodeTypeId))
        {
            if(reference is not Guid center||!_sceneObjects3D.Contains(center)||
                !GraphNodeTypes.ValidRay3DMask(value)||!GraphNodeTypes.ValidSphere3DRadius(secondaryValue)||
                (node.NodeTypeId==GraphNodeTypes.ReadSphereCount3D&&
                    (otherEntity is not Guid variable||!VariablesForNode(id).Any(v=>v.Id==variable))))
                throw new InvalidOperationException(EditorLocalization.Get("GraphSphere3DInvalid"));
            properties["object_3d_id"]=JsonSerializer.SerializeToElement(center);
            properties["mask"]=JsonSerializer.SerializeToElement(value);
            properties["radius_tenths"]=JsonSerializer.SerializeToElement(secondaryValue);
            if(node.NodeTypeId==GraphNodeTypes.ReadSphereCount3D)
                properties["variable_id"]=JsonSerializer.SerializeToElement(otherEntity!.Value);
        }
        else if (node.NodeTypeId == GraphNodeTypes.BranchArea2D)
        {
            if (reference is not Guid center || !_sceneEntities.Contains(center) ||
                !GraphNodeTypes.ValidRayFilter(value, secondaryValue) || !GraphNodeTypes.ValidAreaExtents(areaHalfWidth, areaHalfHeight))
                throw new InvalidOperationException(EditorLocalization.Get("GraphAreaInvalid"));
            properties["entity_id"] = JsonSerializer.SerializeToElement(center);
            properties["half_width"] = JsonSerializer.SerializeToElement(areaHalfWidth);
            properties["half_height"] = JsonSerializer.SerializeToElement(areaHalfHeight);
            properties["layer"] = JsonSerializer.SerializeToElement(value);
            properties["mask"] = JsonSerializer.SerializeToElement(secondaryValue);
            properties["include_sensors"] = JsonSerializer.SerializeToElement(visible);
        }
        else if (node.NodeTypeId == GraphNodeTypes.CreateJoint2D)
        {
            if (reference is not Guid owner || otherEntity is not Guid target || !_sceneEntities.Contains(owner) ||
                !_sceneEntities.Contains(target) || !_solidBodies.Contains(owner) || !_solidBodies.Contains(target) ||
                !(_dynamicBodies.Contains(owner) || _dynamicBodies.Contains(target)) ||
                !new GraphJointCreation(owner,target,value,visible,jointHertzTenths,jointDampingPercent,jointCollideConnected).IsValid)
                throw new InvalidOperationException(EditorLocalization.Get("GraphCreateJointInvalid"));
            properties["entity_id"] = JsonSerializer.SerializeToElement(owner);
            properties["other_entity_id"] = JsonSerializer.SerializeToElement(target);
            properties["length"] = JsonSerializer.SerializeToElement(value);
            properties["spring"] = JsonSerializer.SerializeToElement(visible);
            properties["hertz_tenths"] = JsonSerializer.SerializeToElement(jointHertzTenths);
            properties["damping_percent"] = JsonSerializer.SerializeToElement(jointDampingPercent);
            properties["collide_connected"] = JsonSerializer.SerializeToElement(jointCollideConnected);
        }
        else if (GraphNodeTypes.IsSpeed3D(node.NodeTypeId))
        {
            if(reference is not Guid target || !_dynamicBodies3D.Contains(target) ||
                !GraphNodeTypes.ValidSpeed3DThreshold(node.NodeTypeId,value))
                throw new InvalidOperationException(EditorLocalization.Get("GraphSpeed3DInvalid"));
            properties["object_3d_id"]=JsonSerializer.SerializeToElement(target);
            properties["speed_tenths"]=JsonSerializer.SerializeToElement(value);
        }
        else if (node.NodeTypeId == GraphNodeTypes.BranchBodySpeed2D)
        {
            if(reference is not Guid target || !_dynamicBodies.Contains(target) || !GraphNodeTypes.ValidBodySpeedThreshold(value))
                throw new InvalidOperationException(EditorLocalization.Get("GraphBodySpeedInvalid"));
            properties["entity_id"]=JsonSerializer.SerializeToElement(target);
            properties["speed_tenths"]=JsonSerializer.SerializeToElement(value);
        }
        else if (node.NodeTypeId is GraphNodeTypes.BranchJointLength2D or GraphNodeTypes.BreakJoint2D)
        {
            if (reference is not Guid owner || !_sceneEntities.Contains(owner) || !_solidBodies.Contains(owner) ||
                node.NodeTypeId == GraphNodeTypes.BranchJointLength2D && !GraphNodeTypes.ValidJointThreshold(value))
                throw new InvalidOperationException(EditorLocalization.Get("GraphJointInvalid"));
            properties["entity_id"] = JsonSerializer.SerializeToElement(owner);
            if (node.NodeTypeId == GraphNodeTypes.BranchJointLength2D) properties["length"] = JsonSerializer.SerializeToElement(value);
        }
        else if (IsContactEvent(node.NodeTypeId))
        {
            bool sensor = GraphNodeTypes.IsSensorEvent(node.NodeTypeId);
            if (reference is not Guid first || otherEntity is not Guid second || first == second ||
                !_dynamicBodies.Contains(sensor ? second : first) || !_solidBodies.Contains(second) ||
                (sensor ? !_triggers.Contains(first) || !_sceneEntities.Contains(first) : !_solidBodies.Contains(first)) ||
                ContactPairUsed(node.NodeTypeId, first, second, id))
                throw new InvalidOperationException(EditorLocalization.Get(sensor ? "GraphSensorInvalid" : "GraphContactInvalid"));
            properties["entity_id"] = JsonSerializer.SerializeToElement(first);
            properties["other_entity_id"] = JsonSerializer.SerializeToElement(second);
        }
        else if (IsTrigger(node.NodeTypeId))
        {
            if (reference is not Guid trigger || !_triggers.Contains(trigger) ||
                Document.Nodes.Any(n => n.Id != id && n.NodeTypeId == node.NodeTypeId && ReadId(n, "entity_id") == trigger))
                throw new InvalidOperationException(EditorLocalization.Get("GraphNoTrigger"));
            properties["entity_id"] = JsonSerializer.SerializeToElement(trigger);
        }
        else if (node.NodeTypeId == GraphNodeTypes.UiClick)
        {
            if (reference is not Guid button || !_sceneButtons.Contains(button) ||
                Document.Nodes.Any(n => n.Id != id && n.NodeTypeId == node.NodeTypeId && ReadId(n, "button_id") == button))
                throw new InvalidOperationException(EditorLocalization.Get("GraphUiInvalid"));
            properties["button_id"] = JsonSerializer.SerializeToElement(button);
        }
        else if (IsKeyEvent(node.NodeTypeId))
        {
            var owners=ObjectRuleOwners(Document);
            Guid? owner=owners.TryGetValue(id,out var exactOwner)?exactOwner:null;
            if(!InputEventAvailable(owner,node.NodeTypeId,text,id))
                throw new InvalidOperationException(EditorLocalization.Get("GraphKeyInvalid"));
            properties["key"] = JsonSerializer.SerializeToElement(text);
        }
        else if (node.NodeTypeId == GraphNodeTypes.SetHudVisible)
        {
            if (reference is not Guid element || !_hudElements.Contains(element))
                throw new InvalidOperationException(EditorLocalization.Get("GraphHudTargetInvalid"));
            properties["element_id"] = JsonSerializer.SerializeToElement(element);
            properties["visible"] = JsonSerializer.SerializeToElement(visible);
        }
        else if (node.NodeTypeId == GraphNodeTypes.SetHudButtonEnabled)
        {
            if (reference is not Guid button || !_sceneButtons.Contains(button))
                throw new InvalidOperationException(EditorLocalization.Get("GraphUiInvalid"));
            properties["button_id"] = JsonSerializer.SerializeToElement(button);
            properties["enabled"] = JsonSerializer.SerializeToElement(visible);
        }
        else if (node.NodeTypeId is GraphNodeTypes.SetHudText or GraphNodeTypes.SetHudButtonText)
        {
            bool button = node.NodeTypeId == GraphNodeTypes.SetHudButtonText;
            if (reference is not Guid element || !(button ? _sceneButtons : _hudTexts).Contains(element) || !GraphNodeTypes.ValidHudText(text))
                throw new InvalidOperationException(EditorLocalization.Get(button ? "GraphHudButtonTextTargetInvalid" : "GraphHudTextTargetInvalid"));
            properties[button ? "button_id" : "element_id"] = JsonSerializer.SerializeToElement(element);
            properties["text"] = JsonSerializer.SerializeToElement(text);
        }
        else if (node.NodeTypeId is GraphNodeTypes.SelectAnimation or GraphNodeTypes.AnimationCompleted or GraphNodeTypes.BranchAnimationClip)
        {
            if (reference is not Guid entity || animationClipId is not Guid clip || !_animationClips.TryGetValue(entity, out var clips) || !clips.Contains(clip) ||
                (node.NodeTypeId == GraphNodeTypes.AnimationCompleted && AnimationCompletionUsed(entity, clip, id)))
                throw new InvalidOperationException(EditorLocalization.Get("GraphAnimationClipInvalid"));
            properties["entity_id"] = JsonSerializer.SerializeToElement(entity);
            properties["clip_id"] = JsonSerializer.SerializeToElement(clip);
        }
        else if (node.NodeTypeId == GraphNodeTypes.AnimationMarker)
        {
            if(reference is not Guid entity || animationMarkerId is not Guid marker || !_animationMarkers.TryGetValue(entity,out var markers) ||
                !markers.Contains(marker) || AnimationMarkerUsed(entity,marker,id))
                throw new InvalidOperationException(EditorLocalization.Get("GraphAnimationMarkerInvalid"));
            properties["entity_id"]=JsonSerializer.SerializeToElement(entity);
            properties["marker_id"]=JsonSerializer.SerializeToElement(marker);
        }
        else if (node.NodeTypeId == GraphNodeTypes.ControlAnimation)
        {
            if (reference is not Guid entity || !_sceneAnimations.Contains(entity) || !GraphNodeTypes.TryAnimationAction(text, out _))
                throw new InvalidOperationException(EditorLocalization.Get("GraphAnimationInvalid"));
            properties["entity_id"] = JsonSerializer.SerializeToElement(entity);
            properties["action"] = JsonSerializer.SerializeToElement(text);
        }
        else if(GraphNodeTypes.IsFreeTransform3DCommand(node.NodeTypeId))
        {
            if(reference is not Guid target||!_positionTargets3D.Contains(target))
                throw new InvalidOperationException(EditorLocalization.Get("GraphPosition3DTargetInvalid"));
            bool relative=node.NodeTypeId is GraphNodeTypes.Translate3D or GraphNodeTypes.Rotate3D;
            bool rotation=GraphNodeTypes.IsRotation3DCommand(node.NodeTypeId);
            bool scale=node.NodeTypeId==GraphNodeTypes.SetScale3D;
            if(new[]{operandVariable,secondaryOperandVariable,tertiaryOperandVariable}.Any(v=>v.HasValue&&!VariablesForNode(id).Any(d=>d.Id==v.Value)))
                throw new InvalidOperationException(EditorLocalization.Get("GraphVariableInvalid"));
            int? x=operandVariable.HasValue?null:value,y=secondaryOperandVariable.HasValue?null:secondaryValue,z=tertiaryOperandVariable.HasValue?null:tertiaryValue;
            if(scale?!GraphNodeTypes.ValidScale3DConstants(x,y,z):rotation?!GraphNodeTypes.ValidRotation3DConstants(relative,x,y,z):!GraphNodeTypes.ValidPosition3DConstants(relative,x,y,z))
                throw new InvalidOperationException(EditorLocalization.Get(scale?"GraphScale3DRangeInvalid":rotation?relative?"GraphRotate3DRangeInvalid":"GraphRotation3DRangeInvalid":relative?"GraphTranslate3DRangeInvalid":"GraphPosition3DRangeInvalid"));
            properties["object_3d_id"]=JsonSerializer.SerializeToElement(target);
            void Axis(string constantKey,string variableKey,int constant,Guid? variable)
            {
                if(variable is Guid local)properties[variableKey]=JsonSerializer.SerializeToElement(local);
                else properties[constantKey]=JsonSerializer.SerializeToElement(constant);
            }
            Axis(scale?"x_percent":"x_tenths","operand_variable_id",value,operandVariable);
            Axis(scale?"y_percent":"y_tenths","secondary_operand_variable_id",secondaryValue,secondaryOperandVariable);
            Axis(scale?"z_percent":"z_tenths","tertiary_operand_variable_id",tertiaryValue,tertiaryOperandVariable);
        }
        else if (GraphNodeTypes.IsMotion3D(node.NodeTypeId))
        {
            if (reference is not Guid target || !_dynamicBodies3D.Contains(target))
                throw new InvalidOperationException(EditorLocalization.Get("GraphMotion3DTargetInvalid"));
            if (!GraphNodeTypes.ValidMotion3D(node.NodeTypeId, value, secondaryValue, tertiaryValue))
                throw new InvalidOperationException(EditorLocalization.Get("GraphMotion3DRangeInvalid"));
            properties["object_3d_id"] = JsonSerializer.SerializeToElement(target);
            properties["x_tenths"] = JsonSerializer.SerializeToElement(value);
            properties["y_tenths"] = JsonSerializer.SerializeToElement(secondaryValue);
            properties["z_tenths"] = JsonSerializer.SerializeToElement(tertiaryValue);
        }
        else if (node.NodeTypeId is GraphNodeTypes.SetColor3D or GraphNodeTypes.SetVisible3D)
        {
            if (reference is not Guid target || !_sceneObjects3D.Contains(target))
                throw new InvalidOperationException(EditorLocalization.Get("GraphColor3DInvalid"));
            properties["object_3d_id"] = JsonSerializer.SerializeToElement(target);
            if (node.NodeTypeId == GraphNodeTypes.SetVisible3D)
                properties["visible"] = JsonSerializer.SerializeToElement(visible);
            else if (operandVariable is Guid variable)
            {
                if (!VariablesForNode(id).Any(entry => entry.Id == variable))
                    throw new InvalidOperationException(EditorLocalization.Get("GraphVariableInvalid"));
                properties["operand_variable_id"] = JsonSerializer.SerializeToElement(variable);
            }
            else
            {
                if (value is < 0 or > GraphNodeTypes.MaxSpriteTint)
                    throw new InvalidOperationException(EditorLocalization.Get("GraphTintInvalid"));
                properties["rgb"] = JsonSerializer.SerializeToElement(value);
            }
        }
        else if (node.NodeTypeId is GraphNodeTypes.SetVisible or GraphNodeTypes.SetOpacity or GraphNodeTypes.SetMirror or GraphNodeTypes.SetTint or GraphNodeTypes.ParticleBurst or GraphNodeTypes.SetLightIntensity or GraphNodeTypes.SetLightCone or GraphNodeTypes.SetLightRadius or GraphNodeTypes.SetLightColor or GraphNodeTypes.SetLightTint or GraphNodeTypes.SetAmbientLight or GraphNodeTypes.FollowCamera)
        {
            if (node.NodeTypeId != GraphNodeTypes.SetAmbientLight)
            {
                if (reference is not Guid entity || !_sceneEntities.Contains(entity) ||
                    (node.NodeTypeId is GraphNodeTypes.SetLightIntensity or GraphNodeTypes.SetLightCone or GraphNodeTypes.SetLightRadius or GraphNodeTypes.SetLightColor or GraphNodeTypes.SetLightTint) && !_sceneLights.Contains(entity) ||
                    node.NodeTypeId == GraphNodeTypes.ParticleBurst && !_sceneEmitters.Contains(entity))
                    throw new InvalidOperationException(EditorLocalization.Get("GraphVisualTargetInvalid"));
                properties["entity_id"] = JsonSerializer.SerializeToElement(entity);
            }
            if (node.NodeTypeId == GraphNodeTypes.SetVisible) properties["visible"] = JsonSerializer.SerializeToElement(visible);
            if (node.NodeTypeId is GraphNodeTypes.SetOpacity or GraphNodeTypes.SetMirror or GraphNodeTypes.SetTint or GraphNodeTypes.ParticleBurst or GraphNodeTypes.SetLightIntensity or GraphNodeTypes.SetLightCone or GraphNodeTypes.SetLightRadius or GraphNodeTypes.SetLightColor or GraphNodeTypes.SetLightTint or GraphNodeTypes.SetAmbientLight)
            {
                if (operandVariable is Guid variable)
                {
                    if (!VariablesForNode(id).Any(entry => entry.Id == variable))
                        throw new InvalidOperationException(EditorLocalization.Get("GraphVariableInvalid"));
                    properties["operand_variable_id"] = JsonSerializer.SerializeToElement(variable);
                }
                else
                {
                    bool mirror = node.NodeTypeId == GraphNodeTypes.SetMirror;
                    bool tint = node.NodeTypeId is GraphNodeTypes.SetTint or GraphNodeTypes.SetLightColor;
                    bool burst = node.NodeTypeId == GraphNodeTypes.ParticleBurst;
                    bool cone = node.NodeTypeId == GraphNodeTypes.SetLightCone;
                    bool radius = node.NodeTypeId == GraphNodeTypes.SetLightRadius;
                    if (value < (cone ? 10 : radius ? 16 : 0) || value > (cone ? 360 : radius ? 2000 : mirror ? 3 : tint ? GraphNodeTypes.MaxSpriteTint : burst ? GraphNodeTypes.MaxParticleBurst : 100))
                        throw new InvalidOperationException(EditorLocalization.Get(mirror ? "GraphMirrorInvalid" : tint ? "GraphTintInvalid" : burst ? "GraphParticleBurstInvalid" :
                            cone ? "GraphLightConeInvalid" : radius ? "GraphLightRadiusInvalid" : node.NodeTypeId == GraphNodeTypes.SetOpacity ? "GraphOpacityInvalid" : "GraphLightPercentInvalid"));
                    properties[mirror ? "mode" : tint ? "rgb" : burst ? "count" : cone ? "degrees" : radius ? "radius" : "percent"] = JsonSerializer.SerializeToElement(value);
                }
            }
        }
        else if (node.NodeTypeId == GraphNodeTypes.ChangeScene)
        {
            if (reference is not Guid target || !_sceneTargets.Contains(target))
                throw new InvalidOperationException(EditorLocalization.Get("GraphSceneInvalid"));
            properties["scene_id"] = JsonSerializer.SerializeToElement(target);
        }
        else if (node.NodeTypeId == GraphNodeTypes.SessionIntChanged)
        {
            if(!GraphNodeTypes.IsSessionEventKey(text)||!int.TryParse(sessionOperation,System.Globalization.NumberStyles.Integer,System.Globalization.CultureInfo.InvariantCulture,out int direction)||!GraphNodeTypes.IsSessionWatchDirection(direction))
                throw new InvalidOperationException(EditorLocalization.Get("GraphSessionWatchInvalid"));
            if(GraphNodeTypes.TryGetDestructionEventTarget(text,out Guid destroyedEntity)&&
               (direction!=3||value!=1||!(_destructionTargets??_sceneEntities).Contains(destroyedEntity)))
                throw new InvalidOperationException(ProjectItems.L("Выберите разрушаемый объект этой сцены.","Choose a breakable object in this scene."));
            properties["key"]=JsonSerializer.SerializeToElement(text);
            properties["change_direction"]=JsonSerializer.SerializeToElement(direction);
            if(GraphNodeTypes.IsSessionWatchCrossing(direction))properties["watch_threshold"]=JsonSerializer.SerializeToElement(value);
        }
        else if (node.NodeTypeId == GraphNodeTypes.Timer)
        {
            if (value is < 1 or > GraphCompiler.MaxTimerTicks) throw new InvalidOperationException(EditorLocalization.Get("GraphTimerInvalid"));
            if(watchVariable.HasValue || node.Properties.ContainsKey("change_direction"))
            {
                var watched=watchVariable??ReadId(node,"variable_id");
                if(!Document.Variables.Any(v=>v.Id==watched)) throw new InvalidOperationException(EditorLocalization.Get("GraphVariableInvalid"));
                properties["variable_id"]=JsonSerializer.SerializeToElement(watched);
                properties["change_direction"]=watchVariable.HasValue?JsonSerializer.SerializeToElement(watchDirection):node.Properties["change_direction"];
                if(watchVariable.HasValue && watchThreshold.HasValue)
                    properties["watch_threshold"]=JsonSerializer.SerializeToElement(watchThreshold.Value);
                else if(!watchVariable.HasValue && node.Properties.TryGetValue("watch_threshold",out var boundary))
                    properties["watch_threshold"]=boundary;
                value=1;repeat=true;
            }
            properties["interval_ticks"] = JsonSerializer.SerializeToElement(value);
            properties["repeat"] = JsonSerializer.SerializeToElement(repeat);
        }
        else if (node.NodeTypeId == GraphNodeTypes.ZoomCamera)
        {
            if (value is < 15 or > 400) throw new InvalidOperationException(EditorLocalization.Get("GraphZoomInvalid"));
            properties["percent"] = JsonSerializer.SerializeToElement(value);
        }
        else if(GraphNodeTypes.IsPhysics2DCommand(node.NodeTypeId))
        {
            bool pair=GraphNodeTypes.IsPairPhysics2DCommand(node.NodeTypeId);
            if(reference is not Guid entity||!_dynamicBodies.Contains(entity)||!pair&&!_angularBodies.Contains(entity))
                throw new InvalidOperationException(EditorLocalization.Get(pair?"GraphImpulseTargetInvalid":"GraphAngularTargetInvalid"));
            if((operandVariable is Guid first&&!VariablesForNode(id).Any(v=>v.Id==first))||
                (secondaryOperandVariable is Guid second&&(!pair||!VariablesForNode(id).Any(v=>v.Id==second))))
                throw new InvalidOperationException(EditorLocalization.Get("GraphVariableInvalid"));
            if(!GraphNodeTypes.ValidPhysics2DConstants(node.NodeTypeId,operandVariable.HasValue?null:value,!pair||secondaryOperandVariable.HasValue?null:secondaryValue))
                throw new InvalidOperationException(EditorLocalization.Get(node.NodeTypeId switch
                {
                    GraphNodeTypes.ApplyImpulse2D=>"GraphImpulseInvalid",GraphNodeTypes.SetVelocity2D=>"GraphVelocityInvalid",
                    _=>"GraphAngularInvalid"
                }));
            properties["entity_id"]=JsonSerializer.SerializeToElement(entity);
            if(operandVariable is Guid primary)properties["operand_variable_id"]=JsonSerializer.SerializeToElement(primary);
            else properties[pair?"x_tenths":"angular_units"]=JsonSerializer.SerializeToElement(value);
            if(pair)
            {
                if(secondaryOperandVariable is Guid secondary)properties["secondary_operand_variable_id"]=JsonSerializer.SerializeToElement(secondary);
                else properties["y_tenths"]=JsonSerializer.SerializeToElement(secondaryValue);
            }
        }
        else if (GraphNodeTypes.IsTransformCommand(node.NodeTypeId))
        {
            if (reference is not Guid entity || !_transformTargets.Contains(entity))
                throw new InvalidOperationException(EditorLocalization.Get("GraphTransformTargetInvalid"));
            properties["entity_id"] = JsonSerializer.SerializeToElement(entity);
            bool pair = GraphNodeTypes.IsPairTransformCommand(node.NodeTypeId);
            if ((operandVariable is Guid first && !VariablesForNode(id).Any(v => v.Id == first)) ||
                (secondaryOperandVariable is Guid second && (!pair || !VariablesForNode(id).Any(v => v.Id == second))))
                throw new InvalidOperationException(EditorLocalization.Get("GraphVariableInvalid"));
            if (!GraphNodeTypes.ValidTransformConstants(node.NodeTypeId,
                operandVariable.HasValue ? null : value,
                !pair || secondaryOperandVariable.HasValue ? null : secondaryValue))
                throw new InvalidOperationException(EditorLocalization.Get(node.NodeTypeId switch
                {
                    GraphNodeTypes.SetScale2D => "GraphScaleHelp", GraphNodeTypes.Translate2D => "GraphTranslateHelp",
                    GraphNodeTypes.Rotate2D => "GraphRotateHelp", GraphNodeTypes.SetPosition2D => "GraphPositionHelp",
                    _ => "GraphRotationHelp"
                }));
            if (operandVariable is Guid primary) properties["operand_variable_id"] = JsonSerializer.SerializeToElement(primary);
            else properties[pair ? "x" : "degrees"] = JsonSerializer.SerializeToElement(value);
            if (pair)
            {
                if (secondaryOperandVariable is Guid secondary) properties["secondary_operand_variable_id"] = JsonSerializer.SerializeToElement(secondary);
                else properties["y"] = JsonSerializer.SerializeToElement(secondaryValue);
            }
        }
        else if (node.NodeTypeId == GraphNodeTypes.PlayerSpeed)
        {
            if (value is < 0 or > 400) throw new InvalidOperationException(EditorLocalization.Get("GraphPlayerSpeedInvalid"));
            properties["percent"] = JsonSerializer.SerializeToElement(value);
        }
        else if (node.NodeTypeId == GraphNodeTypes.ChangeHealth)
        {
            if (value is < -100 or > 100) throw new InvalidOperationException(EditorLocalization.Get("GraphHealthInvalid"));
            properties["value"] = JsonSerializer.SerializeToElement(value);
        }
        else if(node.NodeTypeId==GraphNodeTypes.RandomInt)
        {
            if(reference is not Guid randomTarget||!VariablesForNode(id).Any(v=>v.Id==randomTarget))
                throw new InvalidOperationException(EditorLocalization.Get("GraphVariableInvalid"));
            if(operandVariable.HasValue||!GraphNodeTypes.ValidRandomBound(value))
                throw new InvalidOperationException(EditorLocalization.Get("GraphRandomBound"));
            properties["variable_id"]=JsonSerializer.SerializeToElement(randomTarget);
            properties["value"]=JsonSerializer.SerializeToElement(value);
        }
        else if (IsInteger(node.NodeTypeId))
        {
            if (reference is not Guid variable || !VariablesForNode(id).Any(v => v.Id == variable))
                throw new InvalidOperationException(EditorLocalization.Get("GraphVariableInvalid"));
            properties["variable_id"] = JsonSerializer.SerializeToElement(variable);
            if (operandVariable is Guid operand)
            {
                if (!VariablesForNode(id).Any(v => v.Id == operand))
                    throw new InvalidOperationException(EditorLocalization.Get("GraphVariableInvalid"));
                properties["operand_variable_id"] = JsonSerializer.SerializeToElement(operand);
            }
            else
            {
                if (GraphNodeTypes.RequiresNonZero(node.NodeTypeId) && value == 0)
                    throw new InvalidOperationException(EditorLocalization.Get("GraphDivisorInvalid"));
                properties["value"] = JsonSerializer.SerializeToElement(value);
            }
        }
        Change(Document with { Nodes = Document.Nodes.Select(n => n.Id == id ? n with { Properties = properties, Ports = GraphNodeTypes.Ports(n.NodeTypeId) } : n).ToArray() });
    }

    /// <summary>Only expose existing numeric constants; variable bindings and unsupported fields are never replaced.</summary>
    internal static bool TryReadInlineLiteral(GraphNode node, out int value)
    {
        value = 0;
        if (node.Properties.ContainsKey("operand_variable_id")) return false;
        string? key = node.NodeTypeId switch
        {
            GraphNodeTypes.Timer => "interval_ticks",
            GraphNodeTypes.PlayerSpeed => "percent",
            GraphNodeTypes.ChangeHealth or GraphNodeTypes.SendBehaviourInt or GraphNodeTypes.RandomInt => "value",
            _ when IsInteger(node.NodeTypeId) || GraphNodeTypes.IsSessionDirect(node.NodeTypeId) => "value",
            _ => null
        };
        return key is not null && node.Properties.TryGetValue(key,out var item) &&
            item.ValueKind==JsonValueKind.Number && item.TryGetInt32(out value);
    }

    /// <summary>Change one visible node constant using normal inspector validation, retaining links and graph history.</summary>
    internal void SetInlineLiteral(GraphNode expected, int value)
    {
        if (!ReferenceEquals(Find(expected.Id),expected) || !TryReadInlineLiteral(expected,out var old))
            throw new InvalidOperationException(EditorLocalization.Get("GraphInlineLiteralStale"));
        if (old==value) return;
        if (IsInteger(expected.NodeTypeId)||expected.NodeTypeId==GraphNodeTypes.RandomInt)
            SetProperties(expected.Id,"",ReadId(expected,"variable_id"),value);
        else if (GraphNodeTypes.IsSessionDirect(expected.NodeTypeId))
            SetProperties(expected.Id,ReadValue(expected,"key"),null,value,sessionOperation:ReadValue(expected,"operation"));
        else if (expected.NodeTypeId==GraphNodeTypes.SendBehaviourInt)
            SetProperties(expected.Id,ReadValue(expected,"signal"),ReadId(expected,"entity_id"),value);
        else if (expected.NodeTypeId==GraphNodeTypes.Timer)
            SetProperties(expected.Id,"",null,value,repeat:expected.Properties.TryGetValue("repeat",out var repeat)&&repeat.ValueKind==JsonValueKind.True);
        else SetProperties(expected.Id,"",null,value);
    }

    /// <summary>Only unused trigger pairs are offered so a template cannot replace authored logic.</summary>
    internal bool CanAddCameraZone(Guid id) => _triggers.Contains(id) &&
        !Document.Nodes.Any(n => IsTrigger(n.NodeTypeId) && ReadId(n, "entity_id") == id);

    /// <summary>Build both branches on a scratch draft and record only the complete edit in undo history.</summary>
    internal Guid AddCameraZone(Guid trigger)
    {
        if (!CanAddCameraZone(trigger)) throw new InvalidOperationException(EditorLocalization.Get("GraphZoneUnavailable"));
        if (Document.Connections.Length + 4 > GraphCompiler.MaxGraphConnections)
            throw new InvalidOperationException(EditorLocalization.Get("GraphNodeUnavailable"));
        var next = CreateIsolatedDraft();
        double y = 50;
        while (Document.Nodes.Any(n => n.Position.X is > -185 and < 785 && n.Position.Y > y - 160 && n.Position.Y < y + 340))
            y += 180;
        var zoom = AddPath(GraphNodeTypes.TriggerEnter, GraphNodeTypes.ZoomCamera, y);
        AddPath(GraphNodeTypes.TriggerExit, GraphNodeTypes.ResetCamera, y + 180);
        Change(next.Document);
        return zoom;

        // Both event rows use the same explicit trigger even if other zones are available.
        Guid AddPath(string eventType, string commandType, double row)
        {
            var entry = next.AddNode(eventType, 40, row);
            next.SetProperties(entry, "", trigger, 0);
            var command = next.AddNode(commandType, 276, row);
            var end = next.AddNode(GraphNodeTypes.End, 512, row);
            next.Connect(entry, "out", command);
            next.Connect(command, "out", end);
            return command;
        }
    }

    /// <summary>Only ordinary nodes can be cloned; unique event registrations and their links are never copied.</summary>
    internal bool CanDuplicate(Guid id) => Document.Nodes.Length < GraphCompiler.MaxGraphNodes &&
        Find(id) is { } node && !IsEvent(node.NodeTypeId) && node.NodeTypeId!=GraphNodeTypes.FunctionEntry;

    internal bool CanRemove(Guid id) => Find(id) is { } node && node.NodeTypeId!=GraphNodeTypes.FunctionEntry&&(node.NodeTypeId!=GraphNodeTypes.UserEvent||UserEventReferences(id)==0);

    /// <summary>Clones one node's authored value fields at a new position, with a new UUID and no incident edges.</summary>
    internal Guid Duplicate(Guid id, double x, double y)
    {
        if (!CanDuplicate(id) || Find(id) is not { } source)
            throw new InvalidOperationException(EditorLocalization.Get("GraphDuplicateUnavailable"));
        var copy = source with { Id = Guid.NewGuid(), Position = Position(x, y), Properties = new(source.Properties),
            Ports = GraphNodeTypes.Ports(source.NodeTypeId) };
        var next=Document with { Nodes = Document.Nodes.Append(copy).ToArray() };
        if(Notes() is { } original && original.TryGetValue(id,out string? note))
        {
            var notes=new Dictionary<Guid,string>(original){[copy.Id]=note};
            next=GraphNodeNotes.Write(next,notes);
        }
        Change(next);
        return copy.Id;
    }

    /// <summary>Group copying is limited to ordinary scene-flow nodes, never function bodies or event registrations.</summary>
    internal bool CanGroupSelect(Guid id)
    {
        if (Find(id) is not { NodeVersion: 1 } node || !Types.Contains(node.NodeTypeId) || IsEvent(node.NodeTypeId) ||
            node.NodeTypeId is GraphNodeTypes.FunctionEntry or GraphNodeTypes.ReturnFunction || FunctionScope(id) is not null)
            return false;
        return !LocalFunctions().SelectMany(f => f.Inputs.Concat(f.Outputs)).Any(p => UsesVariable(node, p.Id));
    }

    internal const int MaxGroupNodes = 32;

    /// <summary>Validate the entire induced subgraph before cloning, including port identity, capacity and notes.</summary>
    internal bool CanDuplicateGroup(IReadOnlyCollection<Guid> selected)
    {
        if (selected.Count is < 2 or > MaxGroupNodes || Document.Nodes.Length + selected.Count > GraphCompiler.MaxGraphNodes ||
            Notes() is null || selected.Distinct().Count() != selected.Count || !selected.All(CanGroupSelect)) return false;
        var ids = selected.ToHashSet();
        var edges = Document.Connections.Where(e => ids.Contains(e.FromNodeId) && ids.Contains(e.ToNodeId)).ToArray();
        return Document.Connections.Length + edges.Length <= GraphCompiler.MaxGraphConnections &&
            edges.All(e => e.Id != Guid.Empty &&
                GraphNodeTypes.Ports(Find(e.FromNodeId)!.NodeTypeId).Any(p => p.Id == e.FromPortId && p.Direction == "output" && p.DataType == "Flow") &&
                GraphNodeTypes.Ports(Find(e.ToNodeId)!.NodeTypeId).Any(p => p.Id == e.ToPortId && p.Direction == "input" && p.DataType == "Flow")) &&
            edges.Select(e => e.Id).Distinct().Count() == edges.Length &&
            edges.Select(e => (e.FromNodeId, e.FromPortId)).Distinct().Count() == edges.Length;
    }

    /// <summary>Copy nodes, internal links and annotations as one snapshot; keep external links and declarations untouched.</summary>
    internal Guid[] DuplicateGroup(IReadOnlyCollection<Guid> selected, double dx, double dy)
    {
        if (!CanDuplicateGroup(selected) || !double.IsFinite(dx) || !double.IsFinite(dy))
            throw new InvalidOperationException(EditorLocalization.Get("GraphGroupUnavailable"));
        var ids = selected.ToHashSet();
        var sources = Document.Nodes.Where(n => ids.Contains(n.Id)).ToArray();
        if (sources.Any(n => !double.IsFinite(n.Position.X + dx) || !double.IsFinite(n.Position.Y + dy) ||
            n.Position.X + dx is < -100000 or > 100000 || n.Position.Y + dy is < -100000 or > 100000))
            throw new InvalidOperationException(EditorLocalization.Get("GraphPlacementUnavailable"));
        var map = sources.ToDictionary(n => n.Id, _ => Guid.NewGuid());
        var copies = sources.Select(n => n with { Id = map[n.Id], Position = Position(n.Position.X + dx, n.Position.Y + dy),
            Properties = new(n.Properties), Ports = GraphNodeTypes.Ports(n.NodeTypeId) }).ToArray();
        var links = Document.Connections.Where(e => map.ContainsKey(e.FromNodeId) && map.ContainsKey(e.ToNodeId))
            .Select(e => e with { Id = Guid.NewGuid(), FromNodeId = map[e.FromNodeId], ToNodeId = map[e.ToNodeId] }).ToArray();
        var next = Document with { Nodes = Document.Nodes.Concat(copies).ToArray(), Connections = Document.Connections.Concat(links).ToArray() };
        var notes = new Dictionary<Guid,string>(Notes()!);
        bool added = false;
        foreach (var (source, copy) in map)
            if (notes.TryGetValue(source, out string? note)) { notes.Add(copy, note); added = true; }
        if (added) next = GraphNodeNotes.Write(next, notes);
        Change(next);
        return copies.Select(n => n.Id).ToArray();
    }

    /// <summary>Moves a node without changing runtime data.</summary>
    internal void Move(Guid id, double x, double y)
    {
        var node = Find(id);
        var position = Position(x, y);
        if (node is null || node.Position == position) return;
        Change(Document with { Nodes = Document.Nodes.Select(n => n.Id == id ? n with { Position = position } : n).ToArray() });
    }

    /// <summary>Commit a single rigid translation as one undoable edit.</summary>
    internal void MoveGroup(HashSet<Guid> ids, double dx, double dy)
    {
        if (ids.Count == 0 || (Math.Abs(dx) < 1e-8 && Math.Abs(dy) < 1e-8)) return;
        Change(Document with { Nodes = Document.Nodes.Select(n => ids.Contains(n.Id)
            ? n with { Position = Position(n.Position.X + dx, n.Position.Y + dy) } : n).ToArray() });
    }

    /// <summary>Arrange nodes in left-to-right dependency columns, using one undoable layout-only change.</summary>
    internal bool Arrange(IReadOnlyDictionary<Guid,(double Width,double Height)>? sizes=null)
    {
        if (Document.Nodes.Length==0) return false;
        var ids=Document.Nodes.Select(n=>n.Id).ToArray();
        var index=ids.Select((id,i)=>(id,i)).ToDictionary(pair=>pair.id,pair=>pair.i);
        var outgoing=ids.Select(_=>new HashSet<int>()).ToArray();
        var indegree=new int[ids.Length];
        // An incomplete draft may contain broken references. Do not repair or delete links here.
        foreach(var edge in Document.Connections)
            if (index.TryGetValue(edge.FromNodeId,out int from) && index.TryGetValue(edge.ToNodeId,out int to) &&
                outgoing[from].Add(to)) indegree[to]++;
        var ready=new SortedSet<int>(Enumerable.Range(0,ids.Length).Where(i=>indegree[i]==0));
        var columns=new int[ids.Length];
        var processed=new bool[ids.Length];
        // Longest dependency depth avoids backwards edges in all valid acyclic graphs.
        while(ready.Count>0)
        {
            int from=ready.Min;
            ready.Remove(from);
            processed[from]=true;
            foreach(int to in outgoing[from])
            {
                columns[to]=Math.Max(columns[to],columns[from]+1);
                if (--indegree[to]==0) ready.Add(to);
            }
        }
        // External invalid graphs can contain a cycle. Keep their unresolved nodes separately visible;
        // the validator can report the cycle and the user can repair it manually.
        int unresolvedColumn=Enumerable.Range(0,ids.Length).Where(i=>processed[i]).Select(i=>columns[i]).DefaultIfEmpty(-1).Max()+1;
        for(int i=0;i<ids.Length;i++)
            if (!processed[i]) columns[i]=unresolvedColumn;
        // Measure the widest card in each dependency column, and stack the actual card heights.
        // Fall back to the standard appearance for non-window callers.
        var dimensions=ids.Select(id=>sizes is not null && sizes.TryGetValue(id,out var size) &&
            double.IsFinite(size.Width) && double.IsFinite(size.Height) &&
            size.Width is >= 1 and <= 100000 && size.Height is >= 1 and <= 100000 ? size : (Width:260d,Height:190d)).ToArray();
        int columnCount=columns.Max()+1;
        var widths=new double[columnCount];
        for(int i=0;i<ids.Length;i++)widths[columns[i]]=Math.Max(widths[columns[i]],dimensions[i].Width);
        var left=new double[columnCount];var nextTop=Enumerable.Repeat(30d,columnCount).ToArray();
        left[0]=30;
        for(int column=1;column<columnCount;column++)left[column]=left[column-1]+widths[column-1]+60;
        // Order each layer by the centre of its incoming links. True precedes false
        // for siblings, with authored order as a deterministic tie breaker.
        var parents=ids.Select(_=>new List<(int Source,double Bias)>()).ToArray();
        foreach(var edge in Document.Connections)
            if(index.TryGetValue(edge.FromNodeId,out int source) && index.TryGetValue(edge.ToNodeId,out int target)
                && columns[source]<columns[target])
                parents[target].Add((source,edge.FromPortId switch { "true"=>-.25, "false"=>.25, _=>0d }));
        var centres=new double[ids.Length];
        var nodes=new GraphNode[ids.Length];
        foreach(var layer in Enumerable.Range(0,ids.Length).GroupBy(i=>columns[i]).OrderBy(group=>group.Key))
        foreach(int i in layer.OrderBy(i=>parents[i].Count==0 ? double.MaxValue :
            parents[i].Average(parent=>centres[parent.Source]+parent.Bias)))
        {
            int column=columns[i];
            double x=left[column],y=nextTop[column];
            if(x>100000 || y>100000)throw new InvalidOperationException(EditorLocalization.Get("GraphArrangeTooLarge"));
            centres[i]=y+dimensions[i].Height/2;
            nextTop[column]=y+dimensions[i].Height+36;
            var node=Document.Nodes[i];
            var position=Position(x,y);
            nodes[i]=node.Position==position ? node : node with { Position=position };
        }
        if (nodes.SequenceEqual(Document.Nodes)) return false;
        Change(Document with { Nodes=nodes });
        return true;
    }

    private static GraphPosition Position(double x, double y) => new()
    {
        X = Math.Clamp(double.IsFinite(x) ? x : 0, -100000, 100000),
        Y = Math.Clamp(double.IsFinite(y) ? y : 0, -100000, 100000)
    };

    /// <summary>Removes the node and every incident edge or event registration.</summary>
    internal void Remove(Guid id)
    {
        if (!CanRemove(id)) return;
        Change(BuildRemovedNode(id));
    }

    /// <summary>Prepare removal and comment cleanup without recording history.</summary>
    private GraphDocument BuildRemovedNode(Guid id)
    {
        var next=Document with
        {
            Nodes = Document.Nodes.Where(n => n.Id != id).ToArray(),
            Events = Document.Events.Where(e => e.EntryNodeId != id).ToArray(),
            Connections = Document.Connections.Where(e => e.FromNodeId != id && e.ToNodeId != id).ToArray()
        };
        if(Notes() is { } original && original.ContainsKey(id))
        {
            var notes=new Dictionary<Guid,string>(original);
            notes.Remove(id);
            next=GraphNodeNotes.Write(next,notes);
        }
        return WithObjectRuleOwners(next,[]);
    }

    /// <summary>Only a uniquely connected ordinary Flow node can be bypassed without choosing a branch.</summary>
    internal bool CanBypassNode(Guid id)
    {
        if (!CanRemove(id) || Find(id) is not { } node || Document.Events.Any(e => e.EntryNodeId == id) ||
            LocalFunctions().Any(fn => fn.EntryNodeId == id)) return false;
        var ports = GraphNodeTypes.Ports(node.NodeTypeId);
        if (ports.Length != 2 || !ports.Any(p => p is { Id: "in", Direction: "input", DataType: "Flow" }) ||
            !ports.Any(p => p is { Id: "out", Direction: "output", DataType: "Flow" })) return false;
        var incoming = Document.Connections.Where(edge => edge.ToNodeId == id).ToArray();
        var outgoing = Document.Connections.Where(edge => edge.FromNodeId == id).ToArray();
        if (incoming.Length != 1 || outgoing.Length != 1 || incoming[0].ToPortId != "in" ||
            outgoing[0].FromPortId != "out" || incoming[0].FromNodeId == id || outgoing[0].ToNodeId == id ||
            incoming[0].FromNodeId == outgoing[0].ToNodeId || incoming[0].Id == Guid.Empty ||
            Document.Connections.Count(e => e.FromNodeId == incoming[0].FromNodeId &&
                e.FromPortId == incoming[0].FromPortId) != 1) return false;
        return Find(incoming[0].FromNodeId) is { } source && Find(outgoing[0].ToNodeId) is { } target &&
            GraphNodeTypes.Ports(source.NodeTypeId).Any(p => p.Id == incoming[0].FromPortId && p.Direction == "output" && p.DataType == "Flow") &&
            GraphNodeTypes.Ports(target.NodeTypeId).Any(p => p.Id == outgoing[0].ToPortId && p.Direction == "input" && p.DataType == "Flow");
    }

    /// <summary>Remove one ordinary node and reconnect its uniquely identified neighbours in one undo.
    /// Keep the incoming edge UUID and leave variable declarations and all other edges untouched.</summary>
    internal Guid BypassNode(Guid id)
    {
        if (!CanBypassNode(id)) throw new InvalidOperationException(EditorLocalization.Get("GraphBypassUnavailable"));
        var incoming = Document.Connections.Single(e => e.ToNodeId == id);
        var outgoing = Document.Connections.Single(e => e.FromNodeId == id);
        var edge = incoming with { ToNodeId = outgoing.ToNodeId, ToPortId = outgoing.ToPortId };
        Change(BuildRemovedNode(id) with { Connections = Document.Connections.Where(e => !ReferenceEquals(e, outgoing))
            .Select(e => ReferenceEquals(e, incoming) ? edge : e).ToArray() });
        return edge.ToNodeId;
    }

    /// <summary>Removes a single output binding without affecting connected nodes.</summary>
    internal void Disconnect(Guid id, string port)
    {
        var edges = Document.Connections.Where(e => e.FromNodeId != id || e.FromPortId != port).ToArray();
        if (edges.Length != Document.Connections.Length) Change(Document with { Connections = edges });
    }

    /// <summary>Connects an output to a Flow input, atomically replacing its old edge. Cycles are refused.</summary>
    internal void Connect(Guid from, string port, Guid to)
    {
        var source = Find(from);
        var target = Find(to);
        if (source is null || target is null || from == to ||
            !GraphNodeTypes.Ports(source.NodeTypeId).Any(p => p.Direction == "output" && p.Id == port) ||
            !GraphNodeTypes.Ports(target.NodeTypeId).Any(p => p.Direction == "input" && p.Id == "in"))
            throw new InvalidOperationException(EditorLocalization.Get("GraphConnectionInvalid"));
        var edges = Document.Connections.Where(e => e.FromNodeId != from || e.FromPortId != port).ToList();
        var visited = new HashSet<Guid>();
        var pending = new Stack<Guid>();
        pending.Push(to);
        while (pending.TryPop(out var id))
        {
            if (id == from) throw new InvalidOperationException(EditorLocalization.Get("GraphCycle"));
            if (visited.Add(id))
                foreach (var edge in edges.Where(e => e.FromNodeId == id)) pending.Push(edge.ToNodeId);
        }
        edges.Add(new GraphConnection { Id = Guid.NewGuid(), FromNodeId = from, FromPortId = port, ToNodeId = to, ToPortId = "in" });
        Change(Document with { Connections = edges.ToArray() });
    }
    /// <summary>Insert an editable recipe as one undoable change, leaving the original untouched on failure.</summary>
    internal Guid InsertRecipe(int recipe, string text, string variableName, int threshold)
    {
        if (recipe is < 0 or > 2 || text.Length is < 1 or > 280 || threshold is < 1 or > 1000000)
            throw new InvalidOperationException(EditorLocalization.Get("GraphRecipeInvalid"));
        var next = CreateIsolatedDraft();
        double y = Document.Nodes.Length == 0 ? 50 : Document.Nodes.Max(n => n.Position.Y) + 190;
        if (y > 99800 || Document.Connections.Length + 5 > GraphCompiler.MaxGraphConnections)
            throw new InvalidOperationException(EditorLocalization.Get("GraphNodeUnavailable"));
        var entry = next.AddNode(recipe == 1 ? GraphNodeTypes.Timer : GraphNodeTypes.KeyDown, 40, y);
        if (recipe != 2)
        {
            var message = next.AddNode(GraphNodeTypes.Message, 276, y);
            next.SetProperties(message, text, null, 0);
            var end = next.AddNode(GraphNodeTypes.End, 512, y);
            next.Connect(entry, "out", message);
            next.Connect(message, "out", end);
            Change(next.Document);
            return message;
        }
        var variable = next.AddVariable(variableName, 0);
        var increment = next.AddNode(GraphNodeTypes.AddInt, 276, y);
        next.SetProperties(increment, "", variable, 1);
        var branch = next.AddNode(GraphNodeTypes.BranchIntGe, 512, y);
        next.SetProperties(branch, "", variable, threshold);
        var success = next.AddNode(GraphNodeTypes.Message, 748, y);
        next.SetProperties(success, text, null, 0);
        var done = next.AddNode(GraphNodeTypes.End, 984, y);
        var waiting = next.AddNode(GraphNodeTypes.End, 748, y + 180);
        next.Connect(entry, "out", increment);
        next.Connect(increment, "out", branch);
        next.Connect(branch, "true", success);
        next.Connect(branch, "false", waiting);
        next.Connect(success, "out", done);
        Change(next.Document);
        return branch;
    }

    /// <summary>Bind a new editable entry to a trigger, or return its existing entry without replacing logic.</summary>
    internal Guid AttachTriggerScript(Guid trigger, int recipe = 0, InteractionScriptSettings? interaction = null)
    {
        if (!_triggers.Contains(trigger)) throw new InvalidOperationException(EditorLocalization.Get("ScriptHelp"));
        var existing = Document.Nodes.FirstOrDefault(n => n.NodeTypeId == GraphNodeTypes.TriggerEnter && ReadId(n, "entity_id") == trigger);
        if (existing is not null) return existing.Id;
        if (Document.Connections.Length + 2 > GraphCompiler.MaxGraphConnections)
            throw new InvalidOperationException(EditorLocalization.Get("GraphNodeUnavailable"));
        var next = CreateIsolatedDraft();
        double y = Document.Nodes.Length == 0 ? 50 : Document.Nodes.Max(n => n.Position.Y) + 180;
        if (y > 100000) throw new InvalidOperationException(EditorLocalization.Get("GraphNodeUnavailable"));
        var entry = next.AddNode(GraphNodeTypes.TriggerEnter, 40, y);
        next.SetProperties(entry, "", trigger, 0);
        if (recipe == 0)
        {
            var message = next.AddNode(GraphNodeTypes.Message, 276, y);
            var end = next.AddNode(GraphNodeTypes.End, 512, y);
            next.Connect(entry, "out", message); next.Connect(message, "out", end);
        }
        else if (recipe == 1)
        {
            var loot = Variable("Лут", 0);
            var add = next.AddNode(GraphNodeTypes.AddInt, 276, y);
            next.SetProperties(add, "", loot, 1);
            var message = next.AddNode(GraphNodeTypes.MessageInt, 512, y);
            next.SetProperties(message, "Лут: ", loot, 0);
            var end = next.AddNode(GraphNodeTypes.End, 748, y);
            next.Connect(entry, "out", add); next.Connect(add, "out", message); next.Connect(message, "out", end);
        }
        else if (recipe == 2)
        {
            var xp = Variable("Опыт", 0); var level = Variable("Уровень", 1);
            var add = next.AddNode(GraphNodeTypes.AddInt, 276, y);
            next.SetProperties(add, "", xp, 10);
            var check = next.AddNode(GraphNodeTypes.BranchIntGe, 512, y);
            next.SetProperties(check, "", xp, 100);
            var subtract = next.AddNode(GraphNodeTypes.SubtractInt, 748, y);
            next.SetProperties(subtract, "", xp, 100);
            var advance = next.AddNode(GraphNodeTypes.AddInt, 984, y);
            next.SetProperties(advance, "", level, 1);
            var message = next.AddNode(GraphNodeTypes.MessageInt, 1220, y);
            next.SetProperties(message, "Уровень: ", level, 0);
            var end = next.AddNode(GraphNodeTypes.End, 1456, y);
            var wait = next.AddNode(GraphNodeTypes.End, 748, y + 180);
            next.Connect(entry, "out", add); next.Connect(add, "out", check);
            next.Connect(check, "true", subtract); next.Connect(check, "false", wait);
            next.Connect(subtract, "out", advance); next.Connect(advance, "out", message); next.Connect(message, "out", end);
        }
        else if (recipe == 3)
        {
            var options = interaction ?? InteractionScriptSettings.Default;
            if (!options.IsValid) throw new InvalidOperationException(EditorLocalization.Get("ScriptInteractionInvalid"));
            // Each authored trigger owns independent state and counts; no reuse of another script's variable.
            if (y > 99640 || Document.Connections.Length + 9 > GraphCompiler.MaxGraphConnections)
                throw new InvalidOperationException(EditorLocalization.Get("GraphNodeUnavailable"));
            Guid Local(string label)
            {
                string prefix = EditorLocalization.Get(label) + " " + trigger.ToString("N");
                string name = prefix;
                for (int suffix = 2; next.Document.Variables.Any(v => string.Equals(v.Name, name, StringComparison.OrdinalIgnoreCase)); suffix++)
                    name = prefix + " " + suffix;
                return next.AddVariable(name, 0);
            }
            var inside = Local("ScriptInteractionNear");
            var count = Local("ScriptInteractionCount");
            var enterState = next.AddNode(GraphNodeTypes.SetInt, 276, y);
            next.SetProperties(enterState, "", inside, 1);
            var enterEnd = next.AddNode(GraphNodeTypes.End, 512, y);
            next.Connect(entry, "out", enterState); next.Connect(enterState, "out", enterEnd);

            // Preserve any authored exit or matching key continuation; insert an independent state update/guard before it.
            var existingExit = next.Document.Nodes.FirstOrDefault(n => n.NodeTypeId == GraphNodeTypes.TriggerExit && ReadId(n, "entity_id") == trigger);
            var exit = existingExit?.Id ?? next.AddNode(GraphNodeTypes.TriggerExit, 40, y + 180);
            if (existingExit is null) next.SetProperties(exit, "", trigger, 0);
            var exitContinuation = next.Document.Connections.FirstOrDefault(e => e.FromNodeId == exit && e.FromPortId == "out")?.ToNodeId;
            var exitState = next.AddNode(GraphNodeTypes.SetInt, 276, y + 180);
            next.SetProperties(exitState, "", inside, 0);
            var exitEnd = exitContinuation ?? next.AddNode(GraphNodeTypes.End, 512, y + 180);
            next.Connect(exit, "out", exitState); next.Connect(exitState, "out", exitEnd);

            var existingKey = next.Document.Nodes.FirstOrDefault(n => n.NodeTypeId == GraphNodeTypes.KeyDown && ReadValue(n, "key") == options.Key);
            var key = existingKey?.Id ?? next.AddNode(GraphNodeTypes.KeyDown, 40, y + 360);
            if (existingKey is null) next.SetProperties(key, options.Key, null, 0);
            var keyContinuation = next.Document.Connections.FirstOrDefault(e => e.FromNodeId == key && e.FromPortId == "out")?.ToNodeId;
            var guard = next.AddNode(GraphNodeTypes.BranchIntEq, 276, y + 360);
            next.SetProperties(guard, "", inside, 1);
            var add = next.AddNode(GraphNodeTypes.AddInt, 512, y + 360);
            next.SetProperties(add, "", count, options.Amount);
            var message = next.AddNode(GraphNodeTypes.MessageInt, 748, y + 360);
            next.SetProperties(message, options.Prefix, count, 0);
            var done = keyContinuation ?? next.AddNode(GraphNodeTypes.End, 984, y + 360);
            next.Connect(key, "out", guard); next.Connect(guard, "true", add); next.Connect(guard, "false", done);
            next.Connect(add, "out", message); next.Connect(message, "out", done);
        }
        else throw new ArgumentOutOfRangeException(nameof(recipe));

        Guid Variable(string name, int initial) =>
            next.Document.Variables.FirstOrDefault(v => v.Name == name && v.DataType == "Int32")?.Id ?? next.AddVariable(name, initial);
        Change(next.Document);
        return entry;
    }

}
