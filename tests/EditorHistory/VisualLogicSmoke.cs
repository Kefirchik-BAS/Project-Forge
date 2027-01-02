using System.Text.Json;
using ProjectForge.VisualLogic;

/// <summary>Portable compiler and runtime smoke without an editor window or native runtime.</summary>
internal static class VisualLogicSmoke
{
    /// <summary>Animation state is explicit, never inferred from visible sprite or missing backend.</summary>
    private sealed class AnimationReader(Guid expectedEntity,Guid active,bool available=true):IGraphAnimationReader
    {
        public bool TryReadActiveAnimation(Guid entity,out Guid clip)
        {
            clip=active;
            return available&&entity==expectedEntity;
        }
    }

    /// <summary>Read-only fake that returns a complete cursor sample, including malformed samples for fault tests.</summary>
    private sealed class AnimationStateReader(Guid expectedEntity,GraphAnimationSample sample,bool available=true):IGraphAnimationStateReader
    {
        public bool TryReadActiveAnimation(Guid entity,out Guid clip)
        {
            clip=sample.ClipId;
            return available&&entity==expectedEntity;
        }
        public bool TryReadAnimationState(Guid entity,out GraphAnimationSample state)
        {
            state=sample;
            return available&&entity==expectedEntity;
        }
    }

    /// <summary>Portable test adapter; a missing backend must not be interpreted as a miss.</summary>
    private sealed class AreaReader(bool available, bool overlap) : IGraphAreaReader
    {
        internal int Calls;
        internal GraphAreaQuery Last;
        public bool TryReadArea(in GraphAreaQuery query, out bool hit)
        {
            Calls++;
            Last = query;
            hit = overlap;
            return available;
        }
    }

    /// <summary>Independent read-only grid provider; no physics backend required.</summary>
    private sealed class TileRouteReader(bool available,int steps):IGraphTileRouteReader
    {
        internal GraphTileRouteQuery Last;
        internal int Calls;
        public bool TryReadTileRoute(in GraphTileRouteQuery query,out int foundSteps)
        {Last=query;Calls++;foundSteps=steps;return available;}
    }

    private sealed class RayReader(bool available, bool hit) : IGraphRayReader
    {
        internal GraphRayQuery Last;
        internal int Calls;
        public bool TryReadRay(in GraphRayQuery query, out bool intersection)
        {
            Last = query; Calls++; intersection = hit; return available;
        }
    }

    /// <summary>Portable 3D read adapter with distinct scene namespace and explicit availability.</summary>
    private sealed class Ray3DReader(bool available, bool hit) : IGraphRay3DReader
    {
        internal GraphRay3DQuery Last;
        internal int Calls;
        public bool TryReadRay3D(in GraphRay3DQuery query, out bool intersection)
        {
            Last = query; Calls++; intersection = hit; return available;
        }
    }

    /// <summary>Test-only persistent pair provider preserves the selected snapshot kind.</summary>
    private sealed class PersistentContact3DReader(bool available,bool contact):IGraphPersistentContact3DReader
    {
        internal GraphPersistentContact3DQuery Last;
        public bool TryReadPersistentContact3D(in GraphPersistentContact3DQuery query,out bool contacting)
        {Last=query;contacting=contact;return available;}
    }

    /// <summary>Independent trigger provider so an ordinary solid query cannot satisfy this node.</summary>
    private sealed class SensorContact3DReader(bool available,bool contact):IGraphSensorContact3DReader
    {
        internal GraphSensorContact3DQuery Last;
        public bool TryReadSensorContact3D(in GraphSensorContact3DQuery query,out bool contacting)
        {Last=query;contacting=contact;return available;}
    }

    /// <summary>Test-only last-step contact provider distinguishing absence from unavailable.</summary>
    private sealed class LastContact3DReader(bool available,bool contact):IGraphLastContact3DReader
    {
        internal GraphLastContact3DQuery Last;
        public bool TryReadLastContact3D(in GraphLastContact3DQuery query,out bool contacting)
        {Last=query;contacting=contact;return available;}
    }

    /// <summary>Portable support provider preserving unavailable versus miss.</summary>
    private sealed class Ground3DReader(bool available,bool support):IGraphGround3DReader
    {
        internal GraphGround3DQuery Last;
        public bool TryReadGround3D(in GraphGround3DQuery query,out bool supported)
        {Last=query;supported=support;return available;}
    }

    /// <summary>Portable independent spherical overlap provider with bounded count and explicit availability.</summary>
    private sealed class Sphere3DReader(bool available,int count) : IGraphSphere3DReader
    {
        internal GraphSphere3DQuery Last;
        public bool TryReadSphere3D(in GraphSphere3DQuery query,out int result)
        {Last=query;result=count;return available;}
    }

    private sealed class JointReader(bool available, GraphJointSample sample) : IGraphJointReader
    {
        internal int Calls;
        internal Guid Last;
        public bool TryReadJoint(Guid owner, out GraphJointSample result)
        {
            Calls++; Last = owner; result = sample; return available;
        }
    }

    /// <summary>Controlled speed sample strictly for portable condition tests.</summary>
    private sealed class BodySpeedReader(bool available,double value) : IGraphBodySpeedReader
    {
        internal Guid Last;
        public bool TryReadBodySpeed(Guid entity,out double speed)
        {
            Last=entity; speed=value; return available;
        }
    }

    /// <summary>Controlled spatial magnitude with independent identity and angular bit.</summary>
    private sealed class BodySpeed3DReader(bool available,double value) : IGraphBodySpeed3DReader
    {
        internal Guid Last; internal bool Angular;
        public bool TryReadBodySpeed3D(Guid id,bool angular,out double speed)
        { Last=id;Angular=angular;speed=value;return available; }
    }

    /// <summary>Portable independent 3D pose reader with explicit availability.</summary>
    private sealed class Position3DReader(bool available,GraphPosition3DSample position):IGraphPosition3DReader
    {
        internal Guid Last;
        public bool TryReadPosition3D(Guid id,out GraphPosition3DSample sample)
        {Last=id;sample=position;return available;}
    }

    /// <summary>Portable spatial orientation/scale provider with explicit availability.</summary>
    private sealed class Pose3DReader(bool available,GraphPose3DSample pose):IGraphPose3DReader
    {
        internal Guid Last;
        public bool TryReadPose3D(Guid id,out GraphPose3DSample sample)
        {Last=id;sample=pose;return available;}
    }

    /// <summary>Portable pose source with controlled availability and captured identity.</summary>
    private sealed class TransformReader(bool available,GraphTransformSample pose):IGraphTransformReader
    {
        internal Guid Last;
        public bool TryReadTransform(Guid entity,out GraphTransformSample sample)
        {
            Last=entity;
            sample=pose;
            return available;
        }
    }


    private sealed class DistanceReader(IReadOnlyDictionary<Guid,GraphTransformSample> poses):IGraphTransformReader
    {
        public bool TryReadTransform(Guid entity,out GraphTransformSample sample)=>poses.TryGetValue(entity,out sample);
    }

    /// <summary>Large authored graphs can compile and round-trip; no dispatch or failed transaction gains extra steps.</summary>
    internal static void VerifySeparatedGraphCapacity()
    {
        if(GraphCompiler.MaxGraphNodes!=1024||GraphCompiler.MaxGraphConnections!=2048||
            GraphCompiler.MaxExecutionSteps!=256||GraphCompiler.MaxNodes!=GraphCompiler.MaxExecutionSteps)
            throw new Exception("Graph and execution quotas not separated.");
        Guid variable=Guid.NewGuid();
        GraphNode Node(string type,params(string Key,object Value)[] props)=>new()
        {Id=Guid.NewGuid(),NodeTypeId=type,NodeVersion=1,Position=new(){X=0,Y=0},
            Properties=props.ToDictionary(p=>p.Key,p=>JsonSerializer.SerializeToElement(p.Value)),Ports=GraphNodeTypes.Ports(type)};
        GraphEvent Entry(GraphNode n)=>new(){Id=Guid.NewGuid(),EventTypeId=n.NodeTypeId,EntryNodeId=n.Id,Name=n.NodeTypeId,PayloadParameters=[]};
        GraphConnection Link(GraphNode from,GraphNode to)=>new(){Id=Guid.NewGuid(),FromNodeId=from.Id,FromPortId="out",ToNodeId=to.Id,ToPortId="in"};
        GraphDocument Build(params int[] sizes)
        {
            var nodes=new List<GraphNode>();var edges=new List<GraphConnection>();var events=new List<GraphEvent>();
            for(int i=0;i<sizes.Length;i++)
            {
                var entry=i==0?Node(GraphNodeTypes.Start):Node(GraphNodeTypes.KeyDown,("key",i.ToString(System.Globalization.CultureInfo.InvariantCulture)));
                events.Add(Entry(entry));nodes.Add(entry);var previous=entry;
                for(int n=1;n<sizes[i]-1;n++)
                {
                    var current=n==1?Node(GraphNodeTypes.SetInt,("variable_id",variable),("value",9)):
                        n==2?Node(GraphNodeTypes.CommandSessionInt,("key","Capacity.State"),("operation","set"),("value",9)):
                        Node(GraphNodeTypes.Message,("text","x"));
                    edges.Add(Link(previous,current));nodes.Add(current);previous=current;
                }
                var end=Node(GraphNodeTypes.End);nodes.Add(end);edges.Add(Link(previous,end));
            }
            return new(){Format="forge-graph",SchemaVersion=1,GraphId=Guid.NewGuid(),Name="Separated graph quota",
                Variables=[new(){Id=variable,Name="Local",DataType="Int32",DefaultValue=JsonSerializer.SerializeToElement(2)}],
                Functions=[],ExposedParameters=[],Events=events.ToArray(),Nodes=nodes.ToArray(),Connections=edges.ToArray()};
        }
        static void Reject(Action operation,string code)
        {
            try{operation();throw new Exception("Capacity test accepted "+code);}
            catch(GraphDiagnosticException e) when(e.Code==code){}
        }
        var maximum=Build(256,256,256,256);
        byte[] bytes=GraphJson.Serialize(maximum);
        var roundTrip=GraphJson.Parse(bytes);
        var compiled=GraphCompiler.Compile(roundTrip);
        var state=GraphSessionState.FromValues([new("Capacity.State",7)]);
        var vm=compiled.Instantiate(session:state);
        if(vm.Start().Trace.Length!=256||vm.KeyChanged("1",true,GraphCompiler.MaxExecutionSteps).Trace.Length!=256||
            vm.ReadInt(variable)!=9||state.Read("Capacity.State")!=9)
            throw new Exception("Independent bounded events in a full-size authoring graph failed.");
        try{_=compiled.Instantiate(maxSteps:257);throw new Exception("Dispatch gained an extra step.");}
        catch(ArgumentOutOfRangeException){}
        try{_=vm.KeyChanged("2",true,257);throw new Exception("Caller over-budget accepted.");}
        catch(ArgumentOutOfRangeException){}
        Reject(()=>GraphCompiler.Compile(Build(257,256,256,256)),"GRAPH_FORMAT");
        var longPath=Build(257);var longProgram=GraphCompiler.Compile(longPath);
        var isolated=GraphSessionState.FromValues([new("Capacity.State",7)]);
        var bounded=longProgram.Instantiate(session:isolated);
        Reject(()=>bounded.Start(),"GRAPH_BUDGET");
        if(bounded.ReadInt(variable)!=2||isolated.Read("Capacity.State")!=7)
            throw new Exception("Over-budget large authored path partially committed local/shared state.");
        // Compiler cycle rejection remains exact on a deeper-than-execution-budget authored chain.
        var tail=longPath.Connections[^1];
        var cyclic=longPath with{Connections=longPath.Connections.Select(e=>e.Id==tail.Id?
            e with{ToNodeId=longPath.Nodes[1].Id}:e).ToArray()};
        Reject(()=>GraphCompiler.Compile(cyclic),"GRAPH_CYCLE");
        Console.WriteLine("Graph capacity: 1024 authored nodes, "+bytes.Length+" bytes, 256 dispatch steps; rollback and deep cycle PASS.");
    }

    /// <summary>Named sends are real FIFO occurrences, sharing one dispatch transaction with local functions and receivers.</summary>
    internal static void VerifyNamedUserEvents()
    {
        Guid counter=Guid.NewGuid(),function=Guid.NewGuid();
        const string key="Signal.Tally";
        GraphNode Node(string type,params(string Key,object Value)[] props)=>new()
        {Id=Guid.NewGuid(),NodeTypeId=type,NodeVersion=1,Position=new(){X=0,Y=0},
            Properties=props.ToDictionary(p=>p.Key,p=>JsonSerializer.SerializeToElement(p.Value)),Ports=GraphNodeTypes.Ports(type)};
        GraphEvent Entry(GraphNode node,string name)=>new(){Id=Guid.NewGuid(),EventTypeId=node.NodeTypeId,EntryNodeId=node.Id,Name=name,PayloadParameters=[]};
        GraphConnection Link(GraphNode from,GraphNode to)=>new(){Id=Guid.NewGuid(),FromNodeId=from.Id,FromPortId="out",ToNodeId=to.Id,ToPortId="in"};
        GraphConnection[] Chain(params GraphNode[] nodes)=>nodes.Zip(nodes.Skip(1),Link).ToArray();
        GraphNode Emit(GraphNode receiver)=>Node(GraphNodeTypes.EmitUserEvent,("event_id",receiver.Id));
        GraphNode Local(string type,int value)=>Node(type,("variable_id",counter),("value",value));
        GraphNode Shared(string operation,int value)=>Node(GraphNodeTypes.CommandSessionInt,("key",key),("operation",operation),("value",value));
        var start=Node(GraphNodeTypes.Start);var receiver=Node(GraphNodeTypes.UserEvent);var nested=Node(GraphNodeTypes.UserEvent);
        var set=Local(GraphNodeTypes.SetInt,5);var init=Shared("set",0);var first=Emit(receiver);
        var call=Node(GraphNodeTypes.CallFunction,("function_id",function));var after=Local(GraphNodeTypes.SetInt,10);
        var done=Node(GraphNodeTypes.End);var fEntry=Node(GraphNodeTypes.FunctionEntry);var fEmit=Emit(receiver);var fReturn=Node(GraphNodeTypes.ReturnFunction);
        var add=Local(GraphNodeTypes.AddInt,1);var increment=Shared("add",1);var emitNested=Emit(nested);
        var heal=Node(GraphNodeTypes.ChangeHealth,("value",5));var addNested=Local(GraphNodeTypes.AddInt,10);
        var incrementNested=Shared("add",10);var speed=Node(GraphNodeTypes.PlayerSpeed,("percent",80));
        var document=new GraphDocument{Format="forge-graph",SchemaVersion=1,GraphId=Guid.NewGuid(),Name="Named signals",
            Variables=[new(){Id=counter,Name="Counter",DataType="Int32",DefaultValue=JsonSerializer.SerializeToElement(2)}],
            Functions=[new GraphFunction(function,"Send again",fEntry.Id).Write()],ExposedParameters=[],
            Events=[Entry(start,"Start"),Entry(receiver,"Награда"),Entry(nested,"Интерфейс")],
            Nodes=[start,set,init,first,call,after,done,fEntry,fEmit,fReturn,receiver,add,increment,emitNested,heal,nested,addNested,incrementNested,speed],
            Connections=[..Chain(start,set,init,first,call,after,done),..Chain(fEntry,fEmit,fReturn),
                ..Chain(receiver,add,increment,emitNested,heal,done),..Chain(nested,addNested,incrementNested,speed,done)]};
        static void Reject(Action operation,string code)
        {
            try{operation();}
            catch(GraphDiagnosticException error) when(error.Code==code){return;}
            throw new Exception("Expected named event diagnostic: "+code);
        }
        GraphDocument Mutate(GraphNode source,GraphNode replacement)=>document with
        {Nodes=document.Nodes.Select(n=>n.Id==source.Id?replacement with{Id=source.Id}:n).ToArray()};
        var state=GraphSessionState.FromValues([new(key,91)]);
        var instance=GraphCompiler.Compile(document).Instantiate(session:state);
        var result=instance.Start();
        if(instance.ReadInt(counter)!=32||state.Read(key)!=22||
            !result.Trace.Where(id=>id==receiver.Id||id==nested.Id).SequenceEqual(new[]{receiver.Id,receiver.Id,nested.Id,nested.Id})||
            Array.IndexOf(result.Trace,receiver.Id)<Array.IndexOf(result.Trace,after.Id)||
            !result.Commands.Select(c=>c.Kind).SequenceEqual(new[]{GraphGameCommandKind.ChangeHealth,GraphGameCommandKind.ChangeHealth,
                GraphGameCommandKind.PlayerSpeed,GraphGameCommandKind.PlayerSpeed})||instance.Start().Trace.Length!=0)
            throw new Exception("Named event sends collapsed, did not run FIFO after source, or outlived their dispatch.");
        var renamed=GraphJson.Parse(GraphJson.Serialize(document with{Events=document.Events.Select(e=>e.EntryNodeId==receiver.Id?
            e with{Name="Выдать награду"}:e).ToArray()}));
        var renamedInstance=GraphCompiler.Compile(renamed).Instantiate();
        if(renamedInstance.Start().Trace.Count(id=>id==receiver.Id)!=2||renamedInstance.ReadInt(counter)!=32)
            throw new Exception("Renaming a named receiver broke its exact UUID links.");
        Reject(()=>GraphCompiler.Compile(Mutate(first,Node(GraphNodeTypes.EmitUserEvent,("event_id",Guid.NewGuid())))),"GRAPH_USER_EVENT_TARGET");
        Reject(()=>GraphCompiler.Compile(document with{Events=document.Events.Where(e=>e.EntryNodeId!=receiver.Id).ToArray()}),"GRAPH_USER_EVENT_TARGET");
        Reject(()=>GraphCompiler.Compile(document with{Events=document.Events.Select(e=>e.EntryNodeId==nested.Id?e with{Name="наградА"}:e).ToArray()}),"GRAPH_USER_EVENT_NAME");
        Reject(()=>GraphCompiler.Compile(document with{Events=document.Events.Select(e=>e.EntryNodeId==nested.Id?e with{Name=" Invalid "}:e).ToArray()}),"GRAPH_USER_EVENT_NAME");
        var owner=JsonSerializer.SerializeToElement(new Dictionary<string,object>{{GraphEventOwnership.MetadataKey,
            new Dictionary<string,Guid>{{receiver.Id.ToString("D"),Guid.NewGuid()}}}});
        Reject(()=>GraphCompiler.Compile(document with{Metadata=owner}),"GRAPH_EVENT_OWNER");
        // Named receiver → function → same named receiver and reactive session watches are both execution cycles.
        Reject(()=>GraphCompiler.Compile(Mutate(speed,Node(GraphNodeTypes.CallFunction,("function_id",function)))),"GRAPH_CYCLE");
        var watch=Node(GraphNodeTypes.SessionIntChanged,("key",key),("change_direction",0)) with{Id=start.Id};
        var watchDocument=document with{Nodes=document.Nodes.Select(n=>n.Id==start.Id?watch:n.Id==init.Id?
            Node(GraphNodeTypes.Message,("text","Observe only")) with{Id=init.Id}:n).ToArray(),
            Events=document.Events.Select(e=>e.EntryNodeId==start.Id?Entry(watch,"Observe counter"):e).ToArray()};
        Reject(()=>GraphCompiler.Compile(watchDocument),"GRAPH_SESSION_WATCH_CYCLE");
        Reject(()=>GraphCompiler.Compile(Mutate(speed,Node(GraphNodeTypes.Win))),"GRAPH_USER_EVENT_TERMINAL");
        // Overflow inside the final receiver discards earlier caller/receiver state and all staged output.
        var faultyState=GraphSessionState.FromValues([new(key,91)]);
        var faulty=GraphCompiler.Compile(Mutate(addNested,Local(GraphNodeTypes.AddInt,int.MaxValue))).Instantiate(session:faultyState);
        Reject(()=>faulty.Start(),"GRAPH_OVERFLOW");
        if(faulty.ReadInt(counter)!=2||faultyState.Read(key)!=91)throw new Exception("Named receiver fault leaked a partial event.");
        var limitedState=GraphSessionState.FromValues([new(key,91)]);
        var limited=GraphCompiler.Compile(document).Instantiate(maxSteps:16,session:limitedState);
        Reject(()=>limited.Start(),"GRAPH_BUDGET");
        if(limited.ReadInt(counter)!=2||limitedState.Read(key)!=91)throw new Exception("Named receiver budget leaked a partial event.");
        // More than 64 sends fail even before actual receiver delivery; count is total, not just queue depth.
        var many=Enumerable.Range(0,GraphNodeTypes.MaxUserEventEmissions+1).Select(_=>Emit(receiver)).ToArray();
        var tooMany=document with{Nodes=[start,..many,receiver,done],Functions=[],Events=[Entry(start,"Start"),Entry(receiver,"One")],
            Connections=[..Chain([start,..many,done]),Link(receiver,done)]};
        Reject(()=>GraphCompiler.Compile(tooMany).Instantiate().Start(),"GRAPH_USER_EVENT_QUEUE");
        // Distinct listeners of one key run in one transaction. Their combination must not silently drop signals.
        var keySource=Node(GraphNodeTypes.KeyDown,("key","K")) with{Id=start.Id};
        var otherListener=Node(GraphNodeTypes.KeyDown,("key","K"));var terminal=Node(GraphNodeTypes.Win);
        var owners=JsonSerializer.SerializeToElement(new Dictionary<string,object>{{GraphEventOwnership.MetadataKey,
            new Dictionary<string,Guid>{{keySource.Id.ToString("D"),Guid.NewGuid()},{otherListener.Id.ToString("D"),Guid.NewGuid()}}}});
        var combined=document with{Nodes=[..document.Nodes.Select(n=>n.Id==start.Id?keySource:n),otherListener,terminal],
            Events=[..document.Events.Select(e=>e.EntryNodeId==start.Id?Entry(keySource,"Send"):e),Entry(otherListener,"End game")],
            Connections=[..document.Connections,Link(otherListener,terminal),Link(terminal,done)],Metadata=owners};
        var combinedState=GraphSessionState.FromValues([new(key,91)]);
        var combinedInstance=GraphCompiler.Compile(combined).Instantiate(session:combinedState);
        Reject(()=>combinedInstance.KeyChanged("K",true,256),"GRAPH_USER_EVENT_TERMINAL");
        if(combinedInstance.ReadInt(counter)!=2||combinedState.Read(key)!=91)throw new Exception("Combined listener terminal leaked named event state.");
    }

    internal static void Run()
    {
        VerifySeparatedGraphCapacity();
        VerifyNamedUserEvents();
        Guid variable = Guid.NewGuid(), trigger = Guid.NewGuid();
        GraphNode Node(string type, params (string Key, object Value)[] props) => new()
        {
            Id = Guid.NewGuid(), NodeTypeId = type, NodeVersion = 1,
            Position = new() { X = 0, Y = 0 },
            Properties = props.ToDictionary(p => p.Key, p => JsonSerializer.SerializeToElement(p.Value)),
            Ports = GraphNodeTypes.Ports(type)
        };
        GraphConnection Connect(GraphNode from, string port, GraphNode to) => new()
        {
            Id = Guid.NewGuid(), FromNodeId = from.Id, FromPortId = port, ToNodeId = to.Id, ToPortId = "in"
        };
        GraphEvent Entry(GraphNode node) => new()
        {
            Id = Guid.NewGuid(), Name = node.NodeTypeId, EntryNodeId = node.Id, EventTypeId = node.NodeTypeId, PayloadParameters = []
        };
        var start = Node(GraphNodeTypes.Start);
        var set = Node(GraphNodeTypes.SetInt, ("variable_id", variable), ("value", 0));
        var intro = Node(GraphNodeTypes.Message, ("text", "Начало"));
        var enter = Node(GraphNodeTypes.TriggerEnter, ("entity_id", trigger));
        var add = Node(GraphNodeTypes.AddInt, ("variable_id", variable), ("value", 1));
        var branch = Node(GraphNodeTypes.BranchIntGe, ("variable_id", variable), ("value", 2));
        var win = Node(GraphNodeTypes.Message, ("text", "Собрано"));
        var keep = Node(GraphNodeTypes.Message, ("text", "Ещё один"));
        var end = Node(GraphNodeTypes.End);
        var blueprint = new GraphDocument
        {
            Format = "forge-graph", SchemaVersion = 1, GraphId = Guid.NewGuid(), Name = "Счётчик",
            Variables = [new GraphVariable { Id = variable, Name = "Count", DataType = "Int32", DefaultValue = JsonSerializer.SerializeToElement(10) }],
            Functions = [], ExposedParameters = [],
            Events = [Entry(start), Entry(enter)],
            Nodes = [start, set, intro, enter, add, branch, win, keep, end],
            Connections =
            [
                Connect(start, "out", set), Connect(set, "out", intro), Connect(intro, "out", end),
                Connect(enter, "out", add), Connect(add, "out", branch),
                Connect(branch, "true", win), Connect(branch, "false", keep),
                Connect(win, "out", end), Connect(keep, "out", end)
            ]
        };
        // The random instruction is the same runtime primitive used by the loot authoring graph.
        GraphDocument RandomGraph(int bound,bool variableOperand=false)
        {
            var random=variableOperand?Node(GraphNodeTypes.RandomInt,("variable_id",variable),("operand_variable_id",variable)):
                Node(GraphNodeTypes.RandomInt,("variable_id",variable),("value",bound));
            return blueprint with{Nodes=[start,random,end],Events=[Entry(start)],Connections=[Connect(start,"out",random),Connect(random,"out",end)]};
        }
        foreach(int bound in new[]{1,3,1_000_000})
        {
            var random=GraphCompiler.Compile(GraphJson.Parse(GraphJson.Serialize(RandomGraph(bound))));
            for(int i=0;i<32;i++)
            {
                var rngInstance=random.Instantiate();rngInstance.Start();
                int value=rngInstance.InspectVariables().Single(v=>v.Id==variable).Value;
                if(value<0||value>=bound)throw new Exception("Random Int32 outside the exclusive upper bound.");
            }
        }
        foreach(var invalid in new[]{RandomGraph(0),RandomGraph(1_000_001),RandomGraph(1,true)})
        {
            try{_=GraphCompiler.Compile(invalid);throw new Exception("Invalid random bounds or operand accepted.");}
            catch(GraphDiagnosticException){}
        }
        try { _ = GraphJson.Parse("""{"format":"forge-graph","format":"forge-graph"}"""u8); throw new Exception("Duplicate source key accepted"); }
        catch (JsonException) { }
        var graph = GraphJson.Parse(GraphJson.Serialize(blueprint));
        var withoutStop = graph with {
            Nodes=graph.Nodes.Where(n=>n.Id!=end.Id).ToArray(),
            Connections=graph.Connections.Where(edge=>edge.ToNodeId!=end.Id).ToArray()
        };
        var implicitStop=GraphCompiler.Compile(withoutStop,new HashSet<Guid>{trigger}).Instantiate();
        if(implicitStop.Start().Message!="Начало"||implicitStop.ReadInt(variable)!=0)
            throw new Exception("A terminal action must execute before the implicit stop.");
        var compiled = GraphCompiler.Compile(graph, new HashSet<Guid> { trigger });
        var instance = compiled.Instantiate();
        var second = compiled.Instantiate();
        if (instance.Start().Message != "Начало" || instance.ReadInt(variable) != 0 ||
            instance.Start().Trace.Length != 0 || second.ReadInt(variable) != 10)
            throw new Exception("Graph start or isolated initial variables");
        second.Start();
        var valuesCopy = instance.InspectVariables();
        if (valuesCopy.Single().Id != variable || valuesCopy.Single().Value != 0 ||
            second.InspectVariables().Single().Value != 0) throw new Exception("Variable inspection");
        valuesCopy[0] = valuesCopy[0] with { Value = 999 };
        if (instance.ReadInt(variable) != 0) throw new Exception("Debug snapshot changed runtime");
        if (instance.DescribeTrace(new[] { start.Id, set.Id, Guid.NewGuid() }).Select(n => n.Type)
            .SequenceEqual(new[] { GraphNodeTypes.Start, GraphNodeTypes.SetInt }) == false)
            throw new Exception("Trace descriptions");
        if (instance.Enter(trigger).Message != "Ещё один" || instance.ReadInt(variable) != 1 ||
            instance.Enter(trigger).Message != "Собрано" || instance.ReadInt(variable) != 2 ||
            instance.Enter(Guid.NewGuid()).Trace.Length != 0 || second.ReadInt(variable) != 0)
            throw new Exception("Graph typed branch or world isolation");

        static void Reject(Action operation, string code)
        {
            try { operation(); }
            catch (GraphDiagnosticException error) when (error.Code == code) { return; }
            throw new Exception("Expected graph diagnostic: " + code);
        }
        // The ray branch is typed, transactional, bounded by the ordinary instruction budget.
        // A local function is an ordinary action chain with explicit return, sharing the event transaction.
        Guid fId = Guid.NewGuid(), gId = Guid.NewGuid(), divisor = Guid.NewGuid();
        var fEntry = Node(GraphNodeTypes.FunctionEntry);
        var gEntry = Node(GraphNodeTypes.FunctionEntry);
        var fReturn = Node(GraphNodeTypes.ReturnFunction);
        var gReturn = Node(GraphNodeTypes.ReturnFunction);
        var callF1 = Node(GraphNodeTypes.CallFunction, ("function_id", fId));
        var callF2 = Node(GraphNodeTypes.CallFunction, ("function_id", fId));
        var callG = Node(GraphNodeTypes.CallFunction, ("function_id", gId));
        var fAdd = Node(GraphNodeTypes.AddInt, ("variable_id", variable), ("value", 1));
        var gAdd = Node(GraphNodeTypes.AddInt, ("variable_id", variable), ("value", 10));
        var storeFunction = Node(GraphNodeTypes.StoreSessionInt, ("variable_id", variable), ("key", "FunctionCount"));
        var fDeclaration = new GraphFunction(fId, "Внешняя", fEntry.Id, "Description");
        var gDeclaration = new GraphFunction(gId, "Внутренняя", gEntry.Id);
        var functionGraph = blueprint with
        {
            GraphId = Guid.NewGuid(), Events = [Entry(start)],
            Variables = [new GraphVariable { Id = variable, Name = "Counter", DataType = "Int32", DefaultValue = JsonSerializer.SerializeToElement(0) },
                new GraphVariable { Id = divisor, Name = "Divisor", DataType = "Int32", DefaultValue = JsonSerializer.SerializeToElement(0) }],
            Functions = [fDeclaration.Write(), gDeclaration.Write()],
            Nodes = [start, callF1, callF2, end, fEntry, fAdd, callG, fReturn, gEntry, gAdd, storeFunction, gReturn],
            Connections = [Connect(start,"out",callF1), Connect(callF1,"out",callF2), Connect(callF2,"out",end),
                Connect(fEntry,"out",fAdd), Connect(fAdd,"out",callG), Connect(callG,"out",fReturn),
                Connect(gEntry,"out",gAdd), Connect(gAdd,"out",storeFunction), Connect(storeFunction,"out",gReturn)]
        };
        var functionRoundtrip = GraphJson.Parse(GraphJson.Serialize(functionGraph));
        if (!GraphFunction.TryRead(functionRoundtrip.Functions[0], out var functionCopy) || functionCopy != fDeclaration)
            throw new Exception("Function declaration roundtrip");
        var functionCompiled = GraphCompiler.Compile(functionRoundtrip);
        var functionSession = new GraphSessionState();
        var functionInstance = functionCompiled.Instantiate(session: functionSession);
        var functionResult = functionInstance.Start();
        if (functionInstance.ReadInt(variable) != 22 || functionSession.Inspect().Single().Value != 22 ||
            !functionResult.Trace.SequenceEqual(new[] { start.Id, callF1.Id, fEntry.Id, fAdd.Id, callG.Id, gEntry.Id, gAdd.Id,
                storeFunction.Id, gReturn.Id, fReturn.Id, callF2.Id, fEntry.Id, fAdd.Id, callG.Id, gEntry.Id, gAdd.Id,
                storeFunction.Id, gReturn.Id, fReturn.Id, end.Id }) || functionCompiled.Instantiate().ReadInt(variable) != 0)
            throw new Exception("Nested/repeated function call, resume order, shared transaction or isolation");
        var budgetSession = new GraphSessionState();
        var limitedFunction = functionCompiled.Instantiate(maxSteps: 9, session: budgetSession);
        Reject(() => limitedFunction.Start(), "GRAPH_BUDGET");
        if (limitedFunction.ReadInt(variable) != 0 || budgetSession.Count != 0)
            throw new Exception("Function budget leaked part of the event transaction");
        GraphDocument MutateFunctionNode(GraphNode source, GraphNode replacement) => functionGraph with
        { Nodes = functionGraph.Nodes.Select(n => n.Id == source.Id ? replacement with { Id = source.Id } : n).ToArray() };
        var dividingFunction = MutateFunctionNode(gAdd, Node(GraphNodeTypes.DivideInt, ("variable_id", variable), ("operand_variable_id", divisor)));
        var faultSession = new GraphSessionState();
        var faultFunction = GraphCompiler.Compile(dividingFunction).Instantiate(session: faultSession);
        Reject(() => faultFunction.Start(), "GRAPH_DIVIDE_ZERO");
        if (faultFunction.ReadInt(variable) != 0 || faultSession.Count != 0)
            throw new Exception("Nested function fault did not roll back caller");
        Reject(() => GraphCompiler.Compile(MutateFunctionNode(storeFunction,
            Node(GraphNodeTypes.CallFunction, ("function_id", fId)))), "GRAPH_CYCLE");
        Reject(() => GraphCompiler.Compile(MutateFunctionNode(callF1,
            Node(GraphNodeTypes.CallFunction, ("function_id", Guid.NewGuid())))), "GRAPH_REFERENCE");
        Reject(() => GraphCompiler.Compile(MutateFunctionNode(gReturn, Node(GraphNodeTypes.End))), "GRAPH_FUNCTION_SCOPE");
        Reject(() => GraphCompiler.Compile(MutateFunctionNode(end, Node(GraphNodeTypes.ReturnFunction))), "GRAPH_FUNCTION_SCOPE");
        Reject(() => GraphCompiler.Compile(functionGraph with
        { Connections = functionGraph.Connections.Select(c => c.FromNodeId == callF1.Id ? c with { ToNodeId = gAdd.Id } : c).ToArray() }), "GRAPH_FUNCTION_SCOPE");
        Reject(() => GraphCompiler.Compile(functionGraph with { Functions = [fDeclaration.Write(), (gDeclaration with { Name = fDeclaration.Name }).Write()] }), "GRAPH_FUNCTION");
        Reject(() => GraphCompiler.Compile(functionGraph with { Functions = [fDeclaration.Write()] }), "GRAPH_REFERENCE");
        var emptyFunctions = functionGraph with
        { Nodes = functionGraph.Nodes.Where(n => n.Id != callF1.Id && n.Id != callF2.Id).ToArray(),
            Connections = functionGraph.Connections.Where(c => c.FromNodeId != start.Id && c.FromNodeId != callF1.Id && c.FromNodeId != callF2.Id)
                .Append(Connect(start,"out",end)).ToArray() };
        var uncalled = GraphCompiler.Compile(emptyFunctions).Instantiate();
        if (!uncalled.Start().Trace.SequenceEqual(new[] { start.Id, end.Id }) || uncalled.ReadInt(variable) != 0)
            throw new Exception("Uncalled function executed on its own");

        // Typed arguments are by-value, scoped to each call and reset before subsequent calls.
        var fInput=new GraphFunctionParameter(Guid.NewGuid(),"Input",7);
        var fOutput=new GraphFunctionParameter(Guid.NewGuid(),"Result",100);
        var gInput=new GraphFunctionParameter(Guid.NewGuid(),"Input");
        var gOutput=new GraphFunctionParameter(Guid.NewGuid(),"Result",1);
        var typedF=fDeclaration with {Inputs=[fInput],Outputs=[fOutput]};
        var typedG=gDeclaration with {Inputs=[gInput],Outputs=[gOutput]};
        object Bind(Guid param,object val)=>new Dictionary<string,object>{{param.ToString("D"),val}};
        var typedCall1=Node(GraphNodeTypes.CallFunction,("function_id",fId),("inputs",Bind(fInput.Id,3)),("outputs",Bind(fOutput.Id,variable)));
        var typedCall2=Node(GraphNodeTypes.CallFunction,("function_id",fId),("inputs",Bind(fInput.Id,variable)),("outputs",Bind(fOutput.Id,variable)));
        var nestedTyped=Node(GraphNodeTypes.CallFunction,("function_id",gId),("inputs",Bind(gInput.Id,fInput.Id)),("outputs",Bind(gOutput.Id,fOutput.Id)));
        var bumpResult=Node(GraphNodeTypes.AddInt,("variable_id",fOutput.Id),("value",3));
        var doubleInput=Node(GraphNodeTypes.MultiplyInt,("variable_id",gInput.Id),("value",2));
        var addResult=Node(GraphNodeTypes.AddInt,("variable_id",gOutput.Id),("operand_variable_id",gInput.Id));
        var typedGraph=functionGraph with {
            Functions=[typedF.Write(),typedG.Write()],
            Nodes=[start,typedCall1,typedCall2,end,fEntry,nestedTyped,bumpResult,fReturn,gEntry,doubleInput,addResult,gReturn],
            Connections=[Connect(start,"out",typedCall1),Connect(typedCall1,"out",typedCall2),Connect(typedCall2,"out",end),
                Connect(fEntry,"out",nestedTyped),Connect(nestedTyped,"out",bumpResult),Connect(bumpResult,"out",fReturn),
                Connect(gEntry,"out",doubleInput),Connect(doubleInput,"out",addResult),Connect(addResult,"out",gReturn)]
        };
        var typedSource=GraphJson.Parse(GraphJson.Serialize(typedGraph));
        if(!GraphFunction.TryRead(typedSource.Functions[0],out var typedCopy)||typedCopy is null||
            !typedCopy.Inputs.SequenceEqual(typedF.Inputs)||!typedCopy.Outputs.SequenceEqual(typedF.Outputs))
            throw new Exception("Typed function declarations roundtrip");
        var typedCompiled=GraphCompiler.Compile(typedSource);
        var typedInstance=typedCompiled.Instantiate();var unrecorded=typedInstance.Start();
        if(unrecorded.FunctionCalls.Length!=0||unrecorded.OmittedFunctionCalls!=0)
            throw new Exception("Function trace captured without opt-in");
        var traced=typedCompiled.Instantiate();traced.CaptureFunctionCalls=true;
        var recorded=traced.Start();var calls=recorded.FunctionCalls;
        if(recorded.OmittedFunctionCalls!=0||!calls.Select(c=>c.Depth).SequenceEqual(new[]{1,2,1,2})||
            !calls.Select(c=>c.FunctionId).SequenceEqual(new[]{fId,gId,fId,gId})||
            !calls.Select(c=>c.CallNodeId).SequenceEqual(new[]{typedCall1.Id,nestedTyped.Id,typedCall2.Id,nestedTyped.Id})||
            !calls.Select(c=>c.Inputs.Single().Value).SequenceEqual(new[]{3,3,10,10})||
            !calls.Select(c=>c.Outputs.Single().Value).SequenceEqual(new[]{10,7,24,21})||
            calls[0].Inputs[0].Id!=fInput.Id||calls[0].Outputs[0].Name!=fOutput.Name||traced.ReadInt(variable)!=24)
            throw new Exception("Function trace ordering, copied arguments/output or execution");
        var repeatedCalls=Enumerable.Range(0,9).Select(_=>Node(GraphNodeTypes.CallFunction,("function_id",fId))).ToArray();
        var repeatedGraph=typedGraph with {
            Nodes=typedGraph.Nodes.Where(n=>n.Id!=typedCall1.Id&&n.Id!=typedCall2.Id).Concat(repeatedCalls).ToArray(),
            Connections=typedGraph.Connections.Where(c=>c.FromNodeId!=start.Id&&c.FromNodeId!=typedCall1.Id&&c.FromNodeId!=typedCall2.Id)
                .Concat(new[]{Connect(start,"out",repeatedCalls[0])})
                .Concat(repeatedCalls.Zip(repeatedCalls.Skip(1),(a,b)=>Connect(a,"out",b)))
                .Append(Connect(repeatedCalls[^1],"out",end)).ToArray()
        };
        var capped=GraphCompiler.Compile(repeatedGraph).Instantiate();capped.CaptureFunctionCalls=true;
        var cappedTrace=capped.Start();
        if(cappedTrace.FunctionCalls.Length!=GraphInstance.MaxFunctionCallTrace||cappedTrace.OmittedFunctionCalls!=2||
            cappedTrace.FunctionCalls[0].Outputs.Single().Value!=18||capped.ReadInt(variable)!=0)
            throw new Exception("Bounded trace or discarded result snapshot");
        if(typedInstance.ReadInt(variable)!=24||typedInstance.TryReadInt(fInput.Id,out _)||
            typedInstance.InspectVariables().Any(v=>v.Id==fInput.Id||v.Id==gOutput.Id))
            throw new Exception("Typed repeated/nested arguments, return mapping or scoped slot leakage");
        GraphDocument MutateTyped(GraphNode source,GraphNode replacement)=>typedGraph with
        {Nodes=typedGraph.Nodes.Select(n=>n.Id==source.Id?replacement with {Id=source.Id}:n).ToArray()};
        var defaultCall=Node(GraphNodeTypes.CallFunction,("function_id",fId),("outputs",Bind(fOutput.Id,variable)));
        var defaultInstance=GraphCompiler.Compile(MutateTyped(typedCall2,defaultCall)).Instantiate();
        defaultInstance.Start();if(defaultInstance.ReadInt(variable)!=18)throw new Exception("Function input default");
        var discarded=Node(GraphNodeTypes.CallFunction,("function_id",fId));
        var discardInstance=GraphCompiler.Compile(MutateTyped(typedCall2,discarded)).Instantiate();
        discardInstance.Start();if(discardInstance.ReadInt(variable)!=10)throw new Exception("Discarded result changed caller");
        Reject(()=>GraphCompiler.Compile(MutateTyped(typedCall1,Node(GraphNodeTypes.CallFunction,
            ("function_id",fId),("inputs",Bind(fInput.Id,gInput.Id))))),"GRAPH_FUNCTION_SCOPE");
        Reject(()=>GraphCompiler.Compile(MutateTyped(addResult,Node(GraphNodeTypes.AddInt,
            ("variable_id",fOutput.Id),("value",1)))),"GRAPH_FUNCTION_SCOPE");
        Reject(()=>GraphCompiler.Compile(MutateTyped(typedCall1,Node(GraphNodeTypes.CallFunction,
            ("function_id",fId),("inputs",Bind(Guid.NewGuid(),1))))),"GRAPH_FUNCTION_BINDING");
        Reject(()=>GraphCompiler.Compile(MutateTyped(typedCall1,Node(GraphNodeTypes.CallFunction,
            ("function_id",fId),("outputs",Bind(fOutput.Id,42))))),"GRAPH_FUNCTION_BINDING");
        var typedFault=MutateTyped(addResult,Node(GraphNodeTypes.DivideInt,("variable_id",gOutput.Id),("operand_variable_id",divisor)));
        var typedFaultInstance=GraphCompiler.Compile(typedFault).Instantiate();typedFaultInstance.CaptureFunctionCalls=true;
        Reject(()=>typedFaultInstance.Start(),"GRAPH_DIVIDE_ZERO");
        if(typedFaultInstance.ReadInt(variable)!=0)throw new Exception("Fault exposed partially returned parameters");

        Guid from = Guid.NewGuid(), to = Guid.NewGuid();
        var ray = Node(GraphNodeTypes.BranchRay2D, ("entity_id", from), ("other_entity_id", to),
            ("layer", 3), ("mask", 19), ("include_sensors", true));
        var rayGraph = graph with { GraphId = Guid.NewGuid(), Events = [Entry(start)],
            Nodes = [start, set, ray, win, keep, end], Connections =
            [Connect(start, "out", set), Connect(set, "out", ray), Connect(ray, "true", win),
             Connect(ray, "false", keep), Connect(win, "out", end), Connect(keep, "out", end)] };
        var rayEntities = new HashSet<Guid> { from, to };
        var rayCompiled = GraphCompiler.Compile(GraphJson.Parse(GraphJson.Serialize(rayGraph)), sceneEntities: rayEntities);
        var hitReader = new RayReader(true, true);
        var missReader = new RayReader(true, false);
        var hitResult = rayCompiled.Instantiate().Start(new GraphGameSnapshot(100, 0, 0) { RayReader = hitReader });
        var missResult = rayCompiled.Instantiate().Start(new GraphGameSnapshot(100, 0, 0) { RayReader = missReader });
        if (hitResult.Message != "Собрано" || missResult.Message != "Ещё один" ||
            !hitResult.Trace.Contains(ray.Id) || hitReader.Calls != 1 || missReader.Calls != 1 ||
            hitReader.Last != new GraphRayQuery(from, to, 3, 19, true))
            throw new Exception("Ray branch, trace or filter");
        var unavailable = rayCompiled.Instantiate();
        Reject(() => unavailable.Start(), "GRAPH_PHYSICS");
        Reject(() => unavailable.Start(new GraphGameSnapshot(100, 0, 0) { RayReader = new RayReader(false, true) }), "GRAPH_PHYSICS");
        if (unavailable.ReadInt(variable) != 10) throw new Exception("Unavailable ray committed transaction");
        Reject(() => rayCompiled.Instantiate(maxSteps: 2).Start(new GraphGameSnapshot(100, 0, 0) { RayReader = hitReader }), "GRAPH_BUDGET");
        Reject(() => GraphCompiler.Compile(rayGraph, sceneEntities: new HashSet<Guid> { from }), "GRAPH_REFERENCE");
        GraphDocument MutateRay(string property, object value) => rayGraph with { Nodes = rayGraph.Nodes.Select(n =>
            n.Id == ray.Id ? n with { Properties = new(n.Properties) { [property] = JsonSerializer.SerializeToElement(value) } } : n).ToArray() };
        Reject(() => GraphCompiler.Compile(MutateRay("other_entity_id", from)), "GRAPH_REFERENCE");
        Reject(() => GraphCompiler.Compile(MutateRay("layer", 0)), "GRAPH_TYPE");
        Reject(() => GraphCompiler.Compile(MutateRay("mask", 256)), "GRAPH_TYPE");
        Reject(() => GraphCompiler.Compile(MutateRay("include_sensors", 1)), "GRAPH_TYPE");
        Reject(() => GraphCompiler.Compile(rayGraph with { Connections = rayGraph.Connections.Where(c => c.FromNodeId != ray.Id || c.FromPortId != "false").ToArray() }), "GRAPH_CONNECTION");

        // Distance uses exact live world positions, not physical bodies or rounded graph integers.
        var distance=Node(GraphNodeTypes.BranchDistance2D,("entity_id",from),("other_entity_id",to),("radius",5)) with {Id=ray.Id};
        var distanceGraph=rayGraph with{Nodes=rayGraph.Nodes.Select(n=>n.Id==ray.Id?distance:n).ToArray()};
        var distanceProgram=GraphCompiler.Compile(GraphJson.Parse(GraphJson.Serialize(distanceGraph)),sceneEntities:rayEntities);
        string? CheckDistance(GraphTransformSample? target)
        {
            var poses=new Dictionary<Guid,GraphTransformSample>{{from,new(10.25,-2,0,1,1)}};
            if(target is {} pose)poses.Add(to,pose);
            return distanceProgram.Instantiate().Start(new GraphGameSnapshot(100,0,0){TransformReader=new DistanceReader(poses)}).Message;
        }
        if(CheckDistance(new(13.25,2,0,1,1))!="Собрано"||CheckDistance(new(13.26,2,0,1,1))!="Ещё один"||
            CheckDistance(null)!="Ещё один"||CheckDistance(new(double.NaN,2,0,1,1))!="Ещё один"||
            CheckDistance(new(double.MaxValue,2,0,1,1))!="Ещё один"||distanceProgram.Instantiate().Start().Message!="Ещё один")
            throw new Exception("Live distance branch, boundary or unavailable transform");
        GraphDocument MutateDistance(string key,object value)=>distanceGraph with{Nodes=distanceGraph.Nodes.Select(n=>n.Id==distance.Id?
            n with{Properties=new(n.Properties){[key]=JsonSerializer.SerializeToElement(value)}}:n).ToArray()};
        Reject(()=>GraphCompiler.Compile(MutateDistance("other_entity_id",from)),"GRAPH_REFERENCE");
        Reject(()=>GraphCompiler.Compile(MutateDistance("radius",0)),"GRAPH_TYPE");
        Reject(()=>GraphCompiler.Compile(MutateDistance("radius",501)),"GRAPH_TYPE");
        Reject(()=>GraphCompiler.Compile(distanceGraph,sceneEntities:new HashSet<Guid>{from}),"GRAPH_REFERENCE");

        var route=Node(GraphNodeTypes.BranchTileRoute2D,("entity_id",from),("other_entity_id",to),("padding_cells",6));
        var routeGraph=rayGraph with{GraphId=Guid.NewGuid(),Nodes=[start,set,route,win,keep,end],
            Connections=[Connect(start,"out",set),Connect(set,"out",route),Connect(route,"true",win),
                Connect(route,"false",keep),Connect(win,"out",end),Connect(keep,"out",end)]};
        var routeCompiled=GraphCompiler.Compile(GraphJson.Parse(GraphJson.Serialize(routeGraph)),sceneEntities:rayEntities);
        foreach(bool found in new[]{true,false})
        {
            var routeReader=new TileRouteReader(true,found?4:-1);
            var result=routeCompiled.Instantiate().Start(new GraphGameSnapshot(100,0,0){TileRouteReader=routeReader});
            if(result.Message!=(found?"Собрано":"Ещё один")||!result.Trace.Contains(route.Id)||routeReader.Calls!=1||
                routeReader.Last!=new GraphTileRouteQuery(from,to,6))throw new Exception("Tile route branch and query");
        }
        var unavailableRoute=routeCompiled.Instantiate();
        Reject(()=>unavailableRoute.Start(),"GRAPH_NAVIGATION");
        Reject(()=>unavailableRoute.Start(new GraphGameSnapshot(100,0,0){TileRouteReader=new TileRouteReader(false,4)}),"GRAPH_NAVIGATION");
        if(unavailableRoute.ReadInt(variable)!=10)throw new Exception("Unavailable tile navigation committed transaction");
        Reject(()=>GraphCompiler.Compile(routeGraph,sceneEntities:new HashSet<Guid>{from}),"GRAPH_REFERENCE");
        GraphDocument MutateRoute(string property,object value)=>routeGraph with{Nodes=routeGraph.Nodes.Select(n=>
            n.Id==route.Id?n with{Properties=new(n.Properties){[property]=JsonSerializer.SerializeToElement(value)}}:n).ToArray()};
        Reject(()=>GraphCompiler.Compile(MutateRoute("other_entity_id",from)),"GRAPH_REFERENCE");
        Reject(()=>GraphCompiler.Compile(MutateRoute("padding_cells",-1)),"GRAPH_TYPE");
        Reject(()=>GraphCompiler.Compile(MutateRoute("padding_cells",17)),"GRAPH_TYPE");
        Reject(()=>GraphCompiler.Compile(routeGraph with{Connections=routeGraph.Connections.Where(c=>c.FromNodeId!=route.Id||c.FromPortId!="false").ToArray()}),"GRAPH_CONNECTION");

        var routeLength=Node(GraphNodeTypes.ReadTileRouteLength2D,("entity_id",from),("other_entity_id",to),("padding_cells",6),("variable_id",variable));
        var lengthGraph=rayGraph with{GraphId=Guid.NewGuid(),Nodes=[start,set,routeLength,end],
            Connections=[Connect(start,"out",set),Connect(set,"out",routeLength),Connect(routeLength,"out",end)]};
        var lengthCompiled=GraphCompiler.Compile(GraphJson.Parse(GraphJson.Serialize(lengthGraph)),sceneEntities:rayEntities);
        foreach(int steps in new[]{-1,0,4,16383})
        {
            var lengthReader=new TileRouteReader(true,steps);var lengthInstance=lengthCompiled.Instantiate();
            lengthInstance.Start(new GraphGameSnapshot(100,0,0){TileRouteReader=lengthReader});
            if(lengthInstance.ReadInt(variable)!=steps||lengthReader.Calls!=1)throw new Exception("Tile route length sample");
        }
        foreach(int malformed in new[]{-2,16384})
        {
            var lengthInstance=lengthCompiled.Instantiate();
            Reject(()=>lengthInstance.Start(new GraphGameSnapshot(100,0,0){TileRouteReader=new TileRouteReader(true,malformed)}),"GRAPH_NAVIGATION");
            if(lengthInstance.ReadInt(variable)!=10)throw new Exception("Malformed length committed variable");
        }

        // A live rectangle branch remains transactional under missing geometry or exhausted budget.
        // A 3D branch has a separate reference context and transactional hit/miss/unavailable result.
        var ray3D = Node(GraphNodeTypes.BranchRay3D, ("from_3d_id", from), ("to_3d_id", to), ("mask", 2));
        var rayGraph3D = rayGraph with { GraphId = Guid.NewGuid(), Nodes = [start, set, ray3D, win, keep, end],
            Connections = [Connect(start,"out",set),Connect(set,"out",ray3D),Connect(ray3D,"true",win),
                Connect(ray3D,"false",keep),Connect(win,"out",end),Connect(keep,"out",end)] };
        var compiled3D = GraphCompiler.Compile(GraphJson.Parse(GraphJson.Serialize(rayGraph3D)), sceneObjects3D: rayEntities);
        var hit3D = new Ray3DReader(true,true);
        var miss3D = new Ray3DReader(true,false);
        var yes3D = compiled3D.Instantiate().Start(new GraphGameSnapshot(100,0,0) {Ray3DReader=hit3D});
        var no3D = compiled3D.Instantiate().Start(new GraphGameSnapshot(100,0,0) {Ray3DReader=miss3D});
        if (yes3D.Message!="Собрано" || no3D.Message!="Ещё один" || !yes3D.Trace.Contains(ray3D.Id) ||
            hit3D.Calls!=1 || miss3D.Calls!=1 || hit3D.Last!=new GraphRay3DQuery(from,to,2))
            throw new Exception("3D graph hit/miss or mask");
        var contact3D=Node(GraphNodeTypes.BranchLastContact3D,("from_3d_id",from),("to_3d_id",to));
        var contactGraph=rayGraph3D with{GraphId=Guid.NewGuid(),Nodes=[start,set,contact3D,win,keep,end],
            Connections=[Connect(start,"out",set),Connect(set,"out",contact3D),Connect(contact3D,"true",win),
                Connect(contact3D,"false",keep),Connect(win,"out",end),Connect(keep,"out",end)]};
        var contactProgram=GraphCompiler.Compile(GraphJson.Parse(GraphJson.Serialize(contactGraph)),sceneObjects3D:rayEntities,physicalBodies3D:rayEntities);
        foreach(bool contact in new[]{true,false})
        {
            var provider=new LastContact3DReader(true,contact);
            var dispatch=contactProgram.Instantiate().Start(new GraphGameSnapshot(100,0,0){LastContact3DReader=provider});
            if(dispatch.Message!=(contact?"Собрано":"Ещё один")||provider.Last!=new GraphLastContact3DQuery(from,to))
                throw new Exception("Last-step contact branch");
        }
        var noContactBackend=contactProgram.Instantiate();
        Reject(()=>noContactBackend.Start(new GraphGameSnapshot(100,0,0){LastContact3DReader=new LastContact3DReader(false,true)}),"GRAPH_PHYSICS");
        if(noContactBackend.ReadInt(variable)!=10)throw new Exception("Unavailable contact committed variables");
        Reject(()=>GraphCompiler.Compile(contactGraph,sceneObjects3D:rayEntities,physicalBodies3D:new HashSet<Guid>{from}),"GRAPH_REFERENCE");
        Reject(()=>GraphCompiler.Compile(contactGraph with{Nodes=contactGraph.Nodes.Select(n=>n.Id==contact3D.Id?n with{Properties=new(n.Properties)
            {["to_3d_id"]=JsonSerializer.SerializeToElement(from)}}:n).ToArray()}),"GRAPH_REFERENCE");
        foreach(int setMode in new[]{0,1,2,-1,3})
        {
            var persistent=contact3D with{NodeTypeId=GraphNodeTypes.BranchPersistentContact3D,
                Properties=new(contact3D.Properties){["contact_set"]=JsonSerializer.SerializeToElement(setMode)}};
            var persistentGraph=contactGraph with{Nodes=contactGraph.Nodes.Select(n=>n.Id==persistent.Id?persistent:n).ToArray()};
            if(!GraphNodeTypes.ValidPersistentContactSet(setMode))
            {Reject(()=>GraphCompiler.Compile(persistentGraph,sceneObjects3D:rayEntities,physicalBodies3D:rayEntities),"GRAPH_TYPE");continue;}
            var program=GraphCompiler.Compile(GraphJson.Parse(GraphJson.Serialize(persistentGraph)),sceneObjects3D:rayEntities,physicalBodies3D:rayEntities);
            foreach(bool present in new[]{true,false})
            {
                var provider=new PersistentContact3DReader(true,present);
                var dispatch=program.Instantiate().Start(new GraphGameSnapshot(100,0,0){PersistentContact3DReader=provider});
                if(dispatch.Message!=(present?"Собрано":"Ещё один")||provider.Last!=new GraphPersistentContact3DQuery(from,to,setMode))
                    throw new Exception("Persistent contact graph mode and branch");
            }
            var persistentUnavailable=program.Instantiate();
            Reject(()=>persistentUnavailable.Start(new GraphGameSnapshot(100,0,0){PersistentContact3DReader=new PersistentContact3DReader(false,true)}),"GRAPH_PHYSICS");
            if(persistentUnavailable.ReadInt(variable)!=10)throw new Exception("Unavailable persistent contact committed transaction");
            Reject(()=>GraphCompiler.Compile(persistentGraph,sceneObjects3D:rayEntities,physicalBodies3D:new HashSet<Guid>{from}),"GRAPH_REFERENCE");
        }
        foreach(int setMode in new[]{0,1,2,-1,3})
        {
            var sensor=contact3D with{NodeTypeId=GraphNodeTypes.BranchSensorContact3D,
                Properties=new(contact3D.Properties){["contact_set"]=JsonSerializer.SerializeToElement(setMode)}};
            var sensorGraph=contactGraph with{Nodes=contactGraph.Nodes.Select(n=>n.Id==sensor.Id?sensor:n).ToArray()};
            if(!GraphNodeTypes.ValidPersistentContactSet(setMode))
            {Reject(()=>GraphCompiler.Compile(sensorGraph,sceneObjects3D:rayEntities,physicalBodies3D:rayEntities),"GRAPH_TYPE");continue;}
            var program=GraphCompiler.Compile(GraphJson.Parse(GraphJson.Serialize(sensorGraph)),sceneObjects3D:rayEntities,physicalBodies3D:rayEntities);
            foreach(bool present in new[]{true,false})
            {
                var provider=new SensorContact3DReader(true,present);
                var dispatch=program.Instantiate().Start(new GraphGameSnapshot(100,0,0){SensorContact3DReader=provider,PersistentContact3DReader=new PersistentContact3DReader(true,!present)});
                if(dispatch.Message!=(present?"Собрано":"Ещё один")||provider.Last!=new GraphSensorContact3DQuery(from,to,setMode))
                    throw new Exception("Sensor contact graph mode and branch");
            }
            var sensorUnavailable=program.Instantiate();
            Reject(()=>sensorUnavailable.Start(new GraphGameSnapshot(100,0,0){SensorContact3DReader=new SensorContact3DReader(false,true),PersistentContact3DReader=new PersistentContact3DReader(true,true)}),"GRAPH_PHYSICS");
            if(sensorUnavailable.ReadInt(variable)!=10)throw new Exception("Unavailable trigger committed graph transaction");
            Reject(()=>GraphCompiler.Compile(sensorGraph,sceneObjects3D:rayEntities,physicalBodies3D:new HashSet<Guid>{from}),"GRAPH_REFERENCE");
        }
        var ground3D=Node(GraphNodeTypes.BranchGround3D,("object_3d_id",from),("mask",3),("distance_mm",120),("normal_percent",65));
        var groundGraph=contactGraph with{GraphId=Guid.NewGuid(),Nodes=[start,set,ground3D,win,keep,end],
            Connections=[Connect(start,"out",set),Connect(set,"out",ground3D),Connect(ground3D,"true",win),
                Connect(ground3D,"false",keep),Connect(win,"out",end),Connect(keep,"out",end)]};
        var groundProgram=GraphCompiler.Compile(GraphJson.Parse(GraphJson.Serialize(groundGraph)),sceneObjects3D:rayEntities,physicalBodies3D:rayEntities);
        foreach(bool supported in new[]{true,false})
        {
            var provider=new Ground3DReader(true,supported);
            var dispatch=groundProgram.Instantiate().Start(new GraphGameSnapshot(100,0,0){Ground3DReader=provider});
            if(dispatch.Message!=(supported?"Собрано":"Ещё один")||provider.Last!=new GraphGround3DQuery(from,120,65,3))
                throw new Exception("Ground support branch");
        }
        var unavailableGround=groundProgram.Instantiate();
        Reject(()=>unavailableGround.Start(new GraphGameSnapshot(100,0,0){Ground3DReader=new Ground3DReader(false,true)}),"GRAPH_PHYSICS");
        if(unavailableGround.ReadInt(variable)!=10)throw new Exception("Unavailable support committed variables");
        Reject(()=>GraphCompiler.Compile(groundGraph,sceneObjects3D:rayEntities,physicalBodies3D:new HashSet<Guid>{to}),"GRAPH_REFERENCE");
        foreach(var (key,value) in new[]{("mask",0),("distance_mm",4),("distance_mm",2001),("normal_percent",4),("normal_percent",101)})
            Reject(()=>GraphCompiler.Compile(groundGraph with{Nodes=groundGraph.Nodes.Select(n=>n.Id==ground3D.Id?n with
                {Properties=new(n.Properties){[key]=JsonSerializer.SerializeToElement(value)}}:n).ToArray()}),"GRAPH_TYPE");
        var unavailable3D=compiled3D.Instantiate();
        Reject(() => unavailable3D.Start(new GraphGameSnapshot(100,0,0) {RayReader=hitReader}), "GRAPH_PHYSICS");
        Reject(() => unavailable3D.Start(new GraphGameSnapshot(100,0,0) {Ray3DReader=new Ray3DReader(false,true)}), "GRAPH_PHYSICS");
        if (unavailable3D.ReadInt(variable)!=10) throw new Exception("3D ray failure committed variable");
        Reject(() => GraphCompiler.Compile(rayGraph3D, sceneEntities:rayEntities,sceneObjects3D:new HashSet<Guid>()), "GRAPH_REFERENCE");
        GraphDocument Replace3D(string key,object value) => rayGraph3D with
        {Nodes=rayGraph3D.Nodes.Select(n=>n.Id==ray3D.Id?n with {Properties=new(n.Properties){[key]=JsonSerializer.SerializeToElement(value)}}:n).ToArray()};
        Reject(() => GraphCompiler.Compile(Replace3D("mask",4),sceneObjects3D:rayEntities), "GRAPH_TYPE");
        Reject(() => GraphCompiler.Compile(Replace3D("to_3d_id",from),sceneObjects3D:rayEntities), "GRAPH_REFERENCE");
        Reject(() => GraphCompiler.Compile(Replace3D("to_3d_id",Guid.NewGuid()),sceneObjects3D:rayEntities), "GRAPH_REFERENCE");

        var area = Node(GraphNodeTypes.BranchArea2D, ("entity_id", from), ("half_width", 45),
            ("half_height", 8), ("layer", 3), ("mask", 19), ("include_sensors", true));
        var areaGraph = graph with { GraphId = Guid.NewGuid(), Events = [Entry(start)],
            Nodes = [start, set, area, win, keep, end], Connections =
            [Connect(start, "out", set), Connect(set, "out", area), Connect(area, "true", win),
             Connect(area, "false", keep), Connect(win, "out", end), Connect(keep, "out", end)] };
        var areaCompiled = GraphCompiler.Compile(GraphJson.Parse(GraphJson.Serialize(areaGraph)), sceneEntities: new HashSet<Guid> { from });
        var nonempty = new AreaReader(true, true);
        var empty = new AreaReader(true, false);
        var areaYes = areaCompiled.Instantiate().Start(new GraphGameSnapshot(100, 0, 0) { AreaReader = nonempty });
        var areaNo = areaCompiled.Instantiate().Start(new GraphGameSnapshot(100, 0, 0) { AreaReader = empty });
        if (areaYes.Message != "Собрано" || areaNo.Message != "Ещё один" || !areaYes.Trace.Contains(area.Id) ||
            nonempty.Last != new GraphAreaQuery(from, 45, 8, 3, 19, true) || nonempty.Calls != 1 || empty.Calls != 1)
            throw new Exception("Area branch, trace or filter");
        var areaUnavailable = areaCompiled.Instantiate();
        Reject(() => areaUnavailable.Start(), "GRAPH_PHYSICS");
        Reject(() => areaUnavailable.Start(new GraphGameSnapshot(100, 0, 0) { AreaReader = new AreaReader(false, true) }), "GRAPH_PHYSICS");
        if (areaUnavailable.ReadInt(variable) != 10) throw new Exception("Unavailable area committed transaction");
        Reject(() => areaCompiled.Instantiate(maxSteps: 2).Start(new GraphGameSnapshot(100, 0, 0) { AreaReader = nonempty }), "GRAPH_BUDGET");
        Reject(() => GraphCompiler.Compile(areaGraph, sceneEntities: new HashSet<Guid>()), "GRAPH_REFERENCE");
        GraphDocument MutateArea(string property, object value) => areaGraph with { Nodes = areaGraph.Nodes.Select(n =>
            n.Id == area.Id ? n with { Properties = new(n.Properties) { [property] = JsonSerializer.SerializeToElement(value) } } : n).ToArray() };
        Reject(() => GraphCompiler.Compile(MutateArea("half_width", 0)), "GRAPH_TYPE");
        Reject(() => GraphCompiler.Compile(MutateArea("half_height", 50001)), "GRAPH_TYPE");
        Reject(() => GraphCompiler.Compile(MutateArea("half_width", 2.5)), "GRAPH_TYPE");
        Reject(() => GraphCompiler.Compile(MutateArea("layer", 9)), "GRAPH_TYPE");
        Reject(() => GraphCompiler.Compile(MutateArea("mask", -1)), "GRAPH_TYPE");
        Reject(() => GraphCompiler.Compile(MutateArea("include_sensors", 1)), "GRAPH_TYPE");
        Reject(() => GraphCompiler.Compile(areaGraph with { Connections = areaGraph.Connections.Where(c => c.FromNodeId != area.Id || c.FromPortId != "false").ToArray() }), "GRAPH_CONNECTION");

        var joint = Node(GraphNodeTypes.BranchJointLength2D, ("entity_id", from), ("length", 100));
        var breaker = Node(GraphNodeTypes.BreakJoint2D, ("entity_id", from));
        var jointGraph = graph with { GraphId = Guid.NewGuid(), Events = [Entry(start)],
            Nodes = [start, set, joint, breaker, win, keep, end], Connections =
            [Connect(start,"out",set), Connect(set,"out",joint), Connect(joint,"true",breaker), Connect(breaker,"out",win),
             Connect(joint,"false",keep), Connect(win,"out",end), Connect(keep,"out",end)] };
        var jointCompiled = GraphCompiler.Compile(GraphJson.Parse(GraphJson.Serialize(jointGraph)),
            sceneEntities: new HashSet<Guid> { from }, solidBodies: new HashSet<Guid> { from });
        var stretched = new JointReader(true, new(true, 100));
        var shortJoint = new JointReader(true, new(true, 99.9));
        var absentJoint = new JointReader(true, default);
        GraphDispatchResult RunJoint(JointReader reader) => jointCompiled.Instantiate().Start(new GraphGameSnapshot(100, 0, 0) { JointReader = reader });
        var broken = RunJoint(stretched);
        var shortResult = RunJoint(shortJoint);
        var absentResult = RunJoint(absentJoint);
        if (broken.Message != "Собрано" || broken.Commands.Single() != new GraphGameCommand(GraphGameCommandKind.BreakJoint2D, EntityId: from) ||
            stretched.Last != from || stretched.Calls != 2 || !broken.Trace.Contains(breaker.Id) ||
            shortResult.Message != "Ещё один" || shortResult.Commands.Length != 0 ||
            absentResult.Message != "Ещё один" || absentResult.Commands.Length != 0)
            throw new Exception("Joint length / break event");
        var faultedJoint = jointCompiled.Instantiate();
        Reject(() => faultedJoint.Start(), "GRAPH_PHYSICS");
        Reject(() => faultedJoint.Start(new GraphGameSnapshot(100, 0, 0) { JointReader = new JointReader(false, new(true,100)) }), "GRAPH_PHYSICS");
        Reject(() => RunJoint(new JointReader(true, new(true,double.NaN))), "GRAPH_PHYSICS");
        Reject(() => RunJoint(new JointReader(true, new(false,100))), "GRAPH_PHYSICS");
        if (faultedJoint.ReadInt(variable) != 10) throw new Exception("Unavailable joint committed transaction");
        var limitedJoint = jointCompiled.Instantiate(maxSteps: 4);
        Reject(() => limitedJoint.Start(new GraphGameSnapshot(100, 0, 0) { JointReader = stretched }), "GRAPH_BUDGET");
        if (limitedJoint.ReadInt(variable) != 10) throw new Exception("Joint deferred break transaction");
        Reject(() => GraphCompiler.Compile(jointGraph, solidBodies: new HashSet<Guid>()), "GRAPH_REFERENCE");
        Reject(() => GraphCompiler.Compile(jointGraph with { Nodes = jointGraph.Nodes.Select(n => n.Id == joint.Id ?
            n with { Properties = new(n.Properties) { ["length"] = JsonSerializer.SerializeToElement(0) } } : n).ToArray() }), "GRAPH_TYPE");

        var speedCondition=Node(GraphNodeTypes.BranchBodySpeed2D,("entity_id",from),("speed_tenths",10));
        var speedConditionGraph=jointGraph with { GraphId=Guid.NewGuid(),Nodes=[start,set,speedCondition,win,keep,end],
            Connections=[Connect(start,"out",set),Connect(set,"out",speedCondition),Connect(speedCondition,"true",win),
                Connect(speedCondition,"false",keep),Connect(win,"out",end),Connect(keep,"out",end)] };
        var speedConditionCompiled=GraphCompiler.Compile(GraphJson.Parse(GraphJson.Serialize(speedConditionGraph)),
            sceneEntities:new HashSet<Guid>{from},dynamicBodies:new HashSet<Guid>{from});
        var exactSpeed=new BodySpeedReader(true,1);
        GraphDispatchResult RunSpeed(BodySpeedReader reader)=>speedConditionCompiled.Instantiate().Start(
            new GraphGameSnapshot(100,0,0){BodySpeedReader=reader});
        if(RunSpeed(exactSpeed).Message!="Собрано" || exactSpeed.Last!=from ||
            RunSpeed(new BodySpeedReader(true,.999)).Message!="Ещё один" ||
            RunSpeed(new BodySpeedReader(true,0)).Message!="Ещё один")
            throw new Exception("Native speed threshold branches");
        foreach(var speedReader in new[]{new BodySpeedReader(false,0),new BodySpeedReader(true,double.NaN),new BodySpeedReader(true,-1)})
            Reject(()=>RunSpeed(speedReader),"GRAPH_PHYSICS");
        var speedFault=speedConditionCompiled.Instantiate();
        Reject(()=>speedFault.Start(),"GRAPH_PHYSICS");
        if(speedFault.ReadInt(variable)!=10) throw new Exception("Speed failure committed graph transaction");
        Reject(()=>GraphCompiler.Compile(speedConditionGraph,dynamicBodies:new HashSet<Guid>()),"GRAPH_REFERENCE");
        Reject(()=>GraphCompiler.Compile(speedConditionGraph with { Nodes=speedConditionGraph.Nodes.Select(n=>n.Id==speedCondition.Id?
            n with { Properties=new(n.Properties){["speed_tenths"]=JsonSerializer.SerializeToElement(0)}}:n).ToArray() }),"GRAPH_TYPE");

        foreach(var type in new[]{GraphNodeTypes.BranchLinearSpeed3D,GraphNodeTypes.BranchAngularSpeed3D})
        {
            var spatialSpeed=Node(type,("object_3d_id",from),("speed_tenths",10));
            var spatialGraph=speedConditionGraph with {GraphId=Guid.NewGuid(),Nodes=[start,set,spatialSpeed,win,keep,end],
                Connections=[Connect(start,"out",set),Connect(set,"out",spatialSpeed),Connect(spatialSpeed,"true",win),
                    Connect(spatialSpeed,"false",keep),Connect(win,"out",end),Connect(keep,"out",end)]};
            var spatialProgram=GraphCompiler.Compile(GraphJson.Parse(GraphJson.Serialize(spatialGraph)),
                sceneEntities:new HashSet<Guid>(),sceneObjects3D:new HashSet<Guid>{from},dynamicBodies3D:new HashSet<Guid>{from});
            var spatialReader=new BodySpeed3DReader(true,1);
            GraphDispatchResult Run3D(BodySpeed3DReader r)=>spatialProgram.Instantiate().Start(new GraphGameSnapshot(100,0,0){BodySpeed3DReader=r});
            if(Run3D(spatialReader).Message!="Собрано"||spatialReader.Last!=from||spatialReader.Angular!=(type==GraphNodeTypes.BranchAngularSpeed3D)||
                Run3D(new(true,.999)).Message!="Ещё один"||Run3D(new(true,0)).Message!="Ещё один")
                throw new Exception("3D speed magnitude threshold and namespace");
            foreach(var bad in new[]{new BodySpeed3DReader(false,0),new BodySpeed3DReader(true,double.NaN),
                new BodySpeed3DReader(true,double.PositiveInfinity),new BodySpeed3DReader(true,-1)})
                Reject(()=>Run3D(bad),"GRAPH_PHYSICS");
            var spatialUnavailable=spatialProgram.Instantiate();
            Reject(()=>spatialUnavailable.Start(new GraphGameSnapshot(100,0,0){BodySpeedReader=new BodySpeedReader(true,99)}),"GRAPH_PHYSICS");
            if(spatialUnavailable.ReadInt(variable)!=10)throw new Exception("3D speed spatialUnavailable committed variable");
            Reject(()=>GraphCompiler.Compile(spatialGraph,sceneObjects3D:new HashSet<Guid>{from},dynamicBodies3D:new HashSet<Guid>()),"GRAPH_REFERENCE");
            Reject(()=>GraphCompiler.Compile(spatialGraph,sceneEntities:new HashSet<Guid>{from},sceneObjects3D:new HashSet<Guid>()),"GRAPH_REFERENCE");
            foreach(int invalid in new[]{0,-1,type==GraphNodeTypes.BranchAngularSpeed3D?501:2001})
                Reject(()=>GraphCompiler.Compile(spatialGraph with{Nodes=spatialGraph.Nodes.Select(n=>n.Id==spatialSpeed.Id?
                    n with{Properties=new(n.Properties){["speed_tenths"]=JsonSerializer.SerializeToElement(invalid)}}:n).ToArray()}),"GRAPH_TYPE");
        }

        foreach(var type in new[]{GraphNodeTypes.ReadLinearSpeed3D,GraphNodeTypes.ReadAngularSpeed3D})
        {
            var readSpatialSpeed=Node(type,("object_3d_id",from),("variable_id",variable));
            var numericGraph=speedConditionGraph with {GraphId=Guid.NewGuid(),Nodes=[start,readSpatialSpeed,end],
                Connections=[Connect(start,"out",readSpatialSpeed),Connect(readSpatialSpeed,"out",end)]};
            var numericProgram=GraphCompiler.Compile(GraphJson.Parse(GraphJson.Serialize(numericGraph)),
                sceneEntities:new HashSet<Guid>(),sceneObjects3D:new HashSet<Guid>{from},dynamicBodies3D:new HashSet<Guid>{from});
            foreach(var (input,expected) in new[]{(0.0,0),(1.24,12),(1.25,13),(214748364.7,int.MaxValue)})
            {
                var magnitudeReader=new BodySpeed3DReader(true,input);
                var numericInstance=numericProgram.Instantiate();
                numericInstance.Start(new GraphGameSnapshot(100,0,0){BodySpeed3DReader=magnitudeReader});
                if(numericInstance.ReadInt(variable)!=expected||magnitudeReader.Last!=from||
                    magnitudeReader.Angular!=(type==GraphNodeTypes.ReadAngularSpeed3D))
                    throw new Exception("3D speed Int32 conversion");
            }
            foreach(var bad in new[]{new BodySpeed3DReader(false,0),new BodySpeed3DReader(true,double.NaN),
                new BodySpeed3DReader(true,-1),new BodySpeed3DReader(true,214748364.8),new BodySpeed3DReader(true,double.MaxValue)})
            {
                var numericFault=numericProgram.Instantiate();
                Reject(()=>numericFault.Start(new GraphGameSnapshot(100,0,0){BodySpeed3DReader=bad}),"GRAPH_PHYSICS");
                if(numericFault.ReadInt(variable)!=10)throw new Exception("Invalid 3D speed changed variable");
            }
            var limitedNumeric=numericProgram.Instantiate(maxSteps:2);
            Reject(()=>limitedNumeric.Start(new GraphGameSnapshot(100,0,0){BodySpeed3DReader=new BodySpeed3DReader(true,2)}),"GRAPH_BUDGET");
            if(limitedNumeric.ReadInt(variable)!=10)throw new Exception("Budget-exhausted 3D speed read committed data");
            Reject(()=>GraphCompiler.Compile(numericGraph,sceneObjects3D:new HashSet<Guid>{from},dynamicBodies3D:new HashSet<Guid>()),"GRAPH_REFERENCE");
            Reject(()=>GraphCompiler.Compile(numericGraph with{Nodes=[start,readSpatialSpeed with{Properties=new(readSpatialSpeed.Properties)
                {["variable_id"]=JsonSerializer.SerializeToElement(Guid.NewGuid())}},end]}),"GRAPH_REFERENCE");
        }

        // Position is signed, independent of body ownership, and rolls back earlier writes if the native read fails.
        foreach(var (axis,expected) in new[]{("position_x",-13),("position_y",0),("position_z",25)})
        {
            var positionNode=Node(GraphNodeTypes.ReadPosition3D,("object_3d_id",from),("variable_id",variable),("source",axis));
            var positionGraph=speedConditionGraph with {GraphId=Guid.NewGuid(),Nodes=[start,set,positionNode,end],
                Connections=[Connect(start,"out",set),Connect(set,"out",positionNode),Connect(positionNode,"out",end)]};
            var program=GraphCompiler.Compile(GraphJson.Parse(GraphJson.Serialize(positionGraph)),sceneEntities:new HashSet<Guid>(),sceneObjects3D:new HashSet<Guid>{from},dynamicBodies3D:new HashSet<Guid>());
            var positionReader=new Position3DReader(true,new(-1.25,0,2.5));var instance3D=program.Instantiate();
            instance3D.Start(new GraphGameSnapshot(100,0,0){Position3DReader=positionReader});
            if(instance3D.ReadInt(variable)!=expected||positionReader.Last!=from)throw new Exception("Signed 3D position read");
            foreach(var bad in new[]{new Position3DReader(false,default),new Position3DReader(true,new(double.NaN,0,0)),
                new Position3DReader(true,new(double.MaxValue,double.MaxValue,double.MaxValue)),
                new Position3DReader(true,new(-214748364.9,-214748364.9,-214748364.9))})
            {
                var fault=program.Instantiate();
                try{fault.Start(new GraphGameSnapshot(100,0,0){Position3DReader=bad});throw new Exception("Invalid 3D read succeeded");}
                catch(GraphDiagnosticException exception) when(exception.Code=="GRAPH_TRANSFORM"&&exception.NodeId==positionNode.Id){}
                if(fault.ReadInt(variable)!=10)throw new Exception("Failed 3D read committed prior nodes");
            }
            var positionUnavailable=program.Instantiate();
            Reject(()=>positionUnavailable.Start(new GraphGameSnapshot(100,0,0){TransformReader=new TransformReader(true,new(9,8,7,1,1))}),"GRAPH_TRANSFORM");
            if(positionUnavailable.ReadInt(variable)!=10)throw new Exception("2D fallback allowed for 3D position read");
            Reject(()=>GraphCompiler.Compile(positionGraph,sceneEntities:new HashSet<Guid>{from},sceneObjects3D:new HashSet<Guid>()),"GRAPH_REFERENCE");
            foreach(var (key,badValue,error) in new (string,object,string)[]{("source","scale_x","GRAPH_TYPE"),("source",3,"GRAPH_TYPE"),
                ("variable_id",Guid.NewGuid(),"GRAPH_REFERENCE"),("extra",1,"GRAPH_PROPERTY")})
                Reject(()=>GraphCompiler.Compile(positionGraph with{Nodes=[start,set,positionNode with{Properties=new(positionNode.Properties){[key]=JsonSerializer.SerializeToElement(badValue)}},end]}),error);
        }

        // Independent orientation/scale reads use native Euler degrees and percent, not 2D or position fallback.
        foreach(var (field,expected) in new[]{("rotation_x_degrees",-13),("rotation_y_degrees",26),("rotation_z_degrees",0),
            ("scale_x_percent",125),("scale_y_percent",50),("scale_z_percent",200)})
        {
            var poseNode=Node(GraphNodeTypes.ReadPose3D,("object_3d_id",from),("variable_id",variable),("source",field));
            var poseGraph=speedConditionGraph with {GraphId=Guid.NewGuid(),Nodes=[start,set,poseNode,end],
                Connections=[Connect(start,"out",set),Connect(set,"out",poseNode),Connect(poseNode,"out",end)]};
            var program=GraphCompiler.Compile(GraphJson.Parse(GraphJson.Serialize(poseGraph)),sceneObjects3D:new HashSet<Guid>{from},dynamicBodies3D:new HashSet<Guid>());
            var poseReader=new Pose3DReader(true,new(-12.5,25.5,0,1.25,.5,2));
            var poseInstance=program.Instantiate();poseInstance.Start(new GraphGameSnapshot(100,0,0){Pose3DReader=poseReader});
            if(poseInstance.ReadInt(variable)!=expected||poseReader.Last!=from)throw new Exception("3D pose read");
            foreach(var bad in new[]{new Pose3DReader(false,default),new Pose3DReader(true,new(double.NaN,0,0,1,1,1)),
                new Pose3DReader(true,new(double.MaxValue,double.MaxValue,double.MaxValue,double.MaxValue,double.MaxValue,double.MaxValue)),
                new Pose3DReader(true,new(0,0,0,1,0,1))})
            {
                var fault=program.Instantiate();
                try{fault.Start(new GraphGameSnapshot(100,0,0){Pose3DReader=bad});throw new Exception("Invalid 3D pose succeeded");}
                catch(GraphDiagnosticException exception) when(exception.Code=="GRAPH_TRANSFORM"&&exception.NodeId==poseNode.Id){}
                if(fault.ReadInt(variable)!=10)throw new Exception("Failed 3D pose committed previous writes");
            }
            var poseUnavailable=program.Instantiate();
            Reject(()=>poseUnavailable.Start(new GraphGameSnapshot(100,0,0){Position3DReader=new Position3DReader(true,new(1,2,3)),
                TransformReader=new TransformReader(true,new(1,2,3,1,1))}),"GRAPH_TRANSFORM");
            if(poseUnavailable.ReadInt(variable)!=10)throw new Exception("3D pose fallback or partial commit");
            Reject(()=>GraphCompiler.Compile(poseGraph,sceneObjects3D:new HashSet<Guid>()),"GRAPH_REFERENCE");
            foreach(var (key,badValue,error) in new (string,object,string)[]{("source","position_x","GRAPH_TYPE"),("source",3,"GRAPH_TYPE"),
                ("variable_id",Guid.NewGuid(),"GRAPH_REFERENCE"),("extra",1,"GRAPH_PROPERTY")})
                Reject(()=>GraphCompiler.Compile(poseGraph with{Nodes=[start,set,poseNode with{Properties=new(poseNode.Properties){[key]=JsonSerializer.SerializeToElement(badValue)}},end]}),error);
        }

        // A spatial position command is bounded, separate from 2D and never claims a solver target.
        var positionCommand=Node(GraphNodeTypes.SetPosition3D,("object_3d_id",from),("x_tenths",-1000),("y_tenths",0),("z_tenths",1000));
        var positionCommandGraph=speedConditionGraph with {GraphId=Guid.NewGuid(),Nodes=[start,positionCommand,end],
            Connections=[Connect(start,"out",positionCommand),Connect(positionCommand,"out",end)]};
        var positionCommandSet=new HashSet<Guid>{from};
        var spatialCommandProgram=GraphCompiler.Compile(GraphJson.Parse(GraphJson.Serialize(positionCommandGraph)),sceneEntities:new HashSet<Guid>(),
            sceneObjects3D:positionCommandSet,positionTargets3D:positionCommandSet);
        var spatialCommand=spatialCommandProgram.Instantiate().Start().Commands.Single();
        if(spatialCommand is not {Kind:GraphGameCommandKind.SetPosition3D,Value:-1000,SecondaryValue:0,TertiaryValue:1000}||spatialCommand.EntityId!=from)
            throw new Exception("3D position command dispatch");
        foreach(var wrongAxis in new[]{"x_tenths","y_tenths","z_tenths"})
        {
            foreach(int outside in new[]{-1001,1001})
                Reject(()=>GraphCompiler.Compile(positionCommandGraph with {Nodes=[start,positionCommand with {Properties=new(positionCommand.Properties)
                    {[wrongAxis]=JsonSerializer.SerializeToElement(outside)}},end]}),"GRAPH_TYPE");
        }
        Reject(()=>GraphCompiler.Compile(positionCommandGraph,sceneObjects3D:positionCommandSet,positionTargets3D:new HashSet<Guid>()),"GRAPH_REFERENCE");
        Reject(()=>GraphCompiler.Compile(positionCommandGraph,sceneObjects3D:positionCommandSet,positionTargets3D:positionCommandSet,physicalBodies3D:positionCommandSet),"GRAPH_REFERENCE");
        Reject(()=>GraphCompiler.Compile(positionCommandGraph,sceneEntities:positionCommandSet,sceneObjects3D:new HashSet<Guid>()),"GRAPH_REFERENCE");
        Reject(()=>GraphCompiler.Compile(positionCommandGraph with{Nodes=[start,positionCommand with{Properties=new(positionCommand.Properties)
            {["unexpected"]=JsonSerializer.SerializeToElement(1)}},end]}),"GRAPH_PROPERTY");
        var positionRollback=Node(GraphNodeTypes.ReadPosition3D,("object_3d_id",from),("variable_id",variable),("source","position_x"));
        var positionRollbackGraph=positionCommandGraph with {Nodes=[start,set,positionCommand,positionRollback,end],
            Connections=[Connect(start,"out",set),Connect(set,"out",positionCommand),Connect(positionCommand,"out",positionRollback),Connect(positionRollback,"out",end)]};
        var positionRollbackInstance=GraphCompiler.Compile(positionRollbackGraph).Instantiate();
        Reject(()=>positionRollbackInstance.Start(),"GRAPH_TRANSFORM");
        if(positionRollbackInstance.ReadInt(variable)!=10)throw new Exception("Failed event committed before 3D position command");

        // Relative 3D commands compile and dispatch in order, not as absolute poses.
        var translate=Node(GraphNodeTypes.Translate3D,("object_3d_id",from),("x_tenths",1),("y_tenths",-20),("z_tenths",0));
        var translateGraph=positionCommandGraph with {Nodes=[start,positionCommand,translate,end],
            Connections=[Connect(start,"out",positionCommand),Connect(positionCommand,"out",translate),Connect(translate,"out",end)]};
        var translatedCommands=GraphCompiler.Compile(GraphJson.Parse(GraphJson.Serialize(translateGraph)),sceneObjects3D:positionCommandSet,
            positionTargets3D:positionCommandSet).Instantiate().Start().Commands;
        if(translatedCommands.Length!=2||translatedCommands[0].Kind!=GraphGameCommandKind.SetPosition3D||
            translatedCommands[1] is not {Kind:GraphGameCommandKind.Translate3D,Value:1,SecondaryValue:-20,TertiaryValue:0}||translatedCommands[1].EntityId!=from)
            throw new Exception("3D translation command ordering");
        var zeroTranslation=translate with{Properties=new(translate.Properties){["x_tenths"]=JsonSerializer.SerializeToElement(0),["y_tenths"]=JsonSerializer.SerializeToElement(0)}};
        Reject(()=>GraphCompiler.Compile(translateGraph with{Nodes=[start,positionCommand,zeroTranslation,end]}),"GRAPH_TYPE");
        foreach(string axis in new[]{"x_tenths","y_tenths","z_tenths"})
            Reject(()=>GraphCompiler.Compile(translateGraph with{Nodes=[start,positionCommand,translate with{Properties=new(translate.Properties)
                {[axis]=JsonSerializer.SerializeToElement(1001)}},end]}),"GRAPH_TYPE");
        Reject(()=>GraphCompiler.Compile(translateGraph,positionTargets3D:new HashSet<Guid>(),sceneObjects3D:positionCommandSet),"GRAPH_REFERENCE");
        Reject(()=>GraphCompiler.Compile(translateGraph,physicalBodies3D:positionCommandSet),"GRAPH_REFERENCE");

        // All three axes can select independent local Int32 operands from the same transaction.
        Guid spatialY=Guid.NewGuid(),spatialZ=Guid.NewGuid();
        var writePositionX=Node(GraphNodeTypes.SetInt,("variable_id",variable),("value",int.MaxValue));
        var writePositionY=Node(GraphNodeTypes.SetInt,("variable_id",spatialY),("value",-20));
        var writePositionZ=Node(GraphNodeTypes.SetInt,("variable_id",spatialZ),("value",int.MinValue));
        var spatialVariablePosition=Node(GraphNodeTypes.SetPosition3D,("object_3d_id",from),("operand_variable_id",variable),
            ("secondary_operand_variable_id",spatialY),("tertiary_operand_variable_id",spatialZ));
        var spatialVariableTranslate=Node(GraphNodeTypes.Translate3D,("object_3d_id",from),("x_tenths",0),
            ("secondary_operand_variable_id",spatialY),("tertiary_operand_variable_id",spatialZ));
        var zeroPositionY=Node(GraphNodeTypes.SetInt,("variable_id",spatialY),("value",0));
        var zeroPositionZ=Node(GraphNodeTypes.SetInt,("variable_id",spatialZ),("value",0));
        GraphDocument SpatialChain(params GraphNode[] chain)
        {
            GraphNode[] nodes=[start,..chain,end];
            return positionCommandGraph with {Variables=[..graph.Variables,
                new GraphVariable{Id=spatialY,Name="Spatial Y",DataType="Int32",DefaultValue=JsonSerializer.SerializeToElement(2)},
                new GraphVariable{Id=spatialZ,Name="Spatial Z",DataType="Int32",DefaultValue=JsonSerializer.SerializeToElement(3)}],
                Nodes=nodes,Connections=nodes.Zip(nodes.Skip(1),(a,b)=>Connect(a,"out",b)).ToArray()};
        }
        var spatialVariableGraph=SpatialChain(writePositionX,writePositionY,writePositionZ,spatialVariablePosition,spatialVariableTranslate,zeroPositionY,zeroPositionZ,
            spatialVariableTranslate with{Id=Guid.NewGuid()});
        var spatialVariableCommands=GraphCompiler.Compile(GraphJson.Parse(GraphJson.Serialize(spatialVariableGraph)),positionTargets3D:positionCommandSet)
            .Instantiate().Start().Commands;
        if(spatialVariableCommands.Length!=2||spatialVariableCommands[0] is not {Kind:GraphGameCommandKind.SetPosition3D,Value:1000,SecondaryValue:-20,TertiaryValue:-1000}||
            spatialVariableCommands[1] is not {Kind:GraphGameCommandKind.Translate3D,Value:0,SecondaryValue:-20,TertiaryValue:-1000})
            throw new Exception("Variable spatial command clamp, current values or zero skip");
        foreach(var (variableKey,literalKey) in new[]{("operand_variable_id","x_tenths"),("secondary_operand_variable_id","y_tenths"),("tertiary_operand_variable_id","z_tenths")})
        {
            Reject(()=>GraphCompiler.Compile(SpatialChain(spatialVariablePosition with{Properties=new(spatialVariablePosition.Properties)
                {[variableKey]=JsonSerializer.SerializeToElement(Guid.NewGuid())}})),"GRAPH_REFERENCE");
            Reject(()=>GraphCompiler.Compile(SpatialChain(spatialVariablePosition with{Properties=new(spatialVariablePosition.Properties)
                {[literalKey]=JsonSerializer.SerializeToElement(1)}})),"GRAPH_PROPERTY");
        }
        Reject(()=>GraphCompiler.Compile(SpatialChain(spatialVariableTranslate with{Properties=new(spatialVariableTranslate.Properties)
            {["x_tenths"]=JsonSerializer.SerializeToElement(1001)}})),"GRAPH_TYPE");

        var spatialScale=Node(GraphNodeTypes.SetScale3D,("object_3d_id",from),("operand_variable_id",variable),("y_percent",125),
            ("tertiary_operand_variable_id",spatialZ));
        var scale3DCommand=GraphCompiler.Compile(SpatialChain(writePositionX,writePositionZ,spatialScale),positionTargets3D:positionCommandSet)
            .Instantiate().Start().Commands.Single();
        if(scale3DCommand is not {Kind:GraphGameCommandKind.SetScale3D,Value:2000,SecondaryValue:125,TertiaryValue:5}||scale3DCommand.EntityId!=from)
            throw new Exception("Variable 3D scale bounds");
        foreach(int invalid in new[]{0,4,2001,int.MaxValue})
            Reject(()=>GraphCompiler.Compile(SpatialChain(spatialScale with{Properties=new(spatialScale.Properties)
                {["y_percent"]=JsonSerializer.SerializeToElement(invalid)}})),"GRAPH_TYPE");
        Reject(()=>GraphCompiler.Compile(SpatialChain(spatialScale),physicalBodies3D:positionCommandSet),"GRAPH_REFERENCE");
        Reject(()=>GraphCompiler.Compile(SpatialChain(spatialScale with{Properties=new(spatialScale.Properties)
            {["x_percent"]=JsonSerializer.SerializeToElement(100)}})),"GRAPH_PROPERTY");

        // Free Euler rotations use independent tenths of degrees and never claim a physical target.
        var angleSet=Node(GraphNodeTypes.SetRotation3D,("object_3d_id",from),("x_tenths",-3599),("y_tenths",3599),("z_tenths",0));
        var angleDelta=Node(GraphNodeTypes.Rotate3D,("object_3d_id",from),("operand_variable_id",variable),
            ("secondary_operand_variable_id",spatialY),("tertiary_operand_variable_id",spatialZ));
        var angleZero=Node(GraphNodeTypes.SetInt,("variable_id",variable),("value",0));
        var rotationGraph=SpatialChain(angleSet,writePositionX,writePositionY,writePositionZ,angleDelta,angleZero,zeroPositionY,zeroPositionZ,angleDelta with{Id=Guid.NewGuid()});
        var rotationCommands=GraphCompiler.Compile(GraphJson.Parse(GraphJson.Serialize(rotationGraph)),positionTargets3D:positionCommandSet)
            .Instantiate().Start().Commands;
        if(rotationCommands.Length!=2||rotationCommands[0] is not {Kind:GraphGameCommandKind.SetRotation3D,Value:-3599,SecondaryValue:3599,TertiaryValue:0}||
            rotationCommands[1] is not {Kind:GraphGameCommandKind.Rotate3D,Value:3600,SecondaryValue:-20,TertiaryValue:-3600})
            throw new Exception("3D rotation command bounds or zero skip");
        Reject(()=>GraphCompiler.Compile(SpatialChain(angleSet),physicalBodies3D:positionCommandSet),"GRAPH_REFERENCE");
        Reject(()=>GraphCompiler.Compile(SpatialChain(angleSet),positionTargets3D:new HashSet<Guid>()),"GRAPH_REFERENCE");
        Reject(()=>GraphCompiler.Compile(SpatialChain(angleSet with{Properties=new(angleSet.Properties){["z_tenths"]=JsonSerializer.SerializeToElement(3601)}})),"GRAPH_TYPE");
        Reject(()=>GraphCompiler.Compile(SpatialChain(Node(GraphNodeTypes.Rotate3D,("object_3d_id",from),("x_tenths",0),("y_tenths",0),("z_tenths",0)))),"GRAPH_TYPE");
        Reject(()=>GraphCompiler.Compile(SpatialChain(angleDelta with{Properties=new(angleDelta.Properties){["x_tenths"]=JsonSerializer.SerializeToElement(1)}})),"GRAPH_PROPERTY");

        // A complete count is committed only with the event; an unavailable sphere is not a false branch.
        var sphereRead=Node(GraphNodeTypes.ReadSphereCount3D,("object_3d_id",from),("mask",2),("radius_tenths",11),("variable_id",variable));
        var sphereBranch=Node(GraphNodeTypes.BranchSphere3D,("object_3d_id",from),("mask",2),("radius_tenths",11));
        var sphereGraph=speedConditionGraph with {GraphId=Guid.NewGuid(),Nodes=[start,sphereRead,sphereBranch,win,keep,end],
            Connections=[Connect(start,"out",sphereRead),Connect(sphereRead,"out",sphereBranch),Connect(sphereBranch,"true",win),
                Connect(sphereBranch,"false",keep),Connect(win,"out",end),Connect(keep,"out",end)]};
        var sphereProgram=GraphCompiler.Compile(GraphJson.Parse(GraphJson.Serialize(sphereGraph)),
            sceneEntities:new HashSet<Guid>(),sceneObjects3D:new HashSet<Guid>{from});
        foreach(int count in new[]{0,1,256})
        {
            var sphereProvider=new Sphere3DReader(true,count);
            var sphereInstance=sphereProgram.Instantiate();
            var dispatch=sphereInstance.Start(new GraphGameSnapshot(100,0,0){Sphere3DReader=sphereProvider});
            if(sphereInstance.ReadInt(variable)!=count||sphereProvider.Last!=new GraphSphere3DQuery(from,11,2)||
                dispatch.Message!=(count>0?"Собрано":"Ещё один"))throw new Exception("3D sphere branch/count");
        }
        foreach(var sphereProvider in new[]{new Sphere3DReader(false,0),new Sphere3DReader(true,-1),new Sphere3DReader(true,257)})
        {
            var sphereInstance=sphereProgram.Instantiate();
            Reject(()=>sphereInstance.Start(new GraphGameSnapshot(100,0,0){Sphere3DReader=sphereProvider}),"GRAPH_PHYSICS");
            if(sphereInstance.ReadInt(variable)!=10)throw new Exception("Invalid sphere sample committed count");
        }
        var sphereBudget=sphereProgram.Instantiate(maxSteps:2);
        Reject(()=>sphereBudget.Start(new GraphGameSnapshot(100,0,0){Sphere3DReader=new Sphere3DReader(true,2)}),"GRAPH_BUDGET");
        if(sphereBudget.ReadInt(variable)!=10)throw new Exception("Sphere count budget rollback");
        Reject(()=>GraphCompiler.Compile(sphereGraph,sceneEntities:new HashSet<Guid>{from},sceneObjects3D:new HashSet<Guid>()),"GRAPH_REFERENCE");
        foreach(var (key,bad) in new[]{("mask",0),("mask",4),("radius_tenths",0),("radius_tenths",1001)})
            Reject(()=>GraphCompiler.Compile(sphereGraph with{Nodes=sphereGraph.Nodes.Select(n=>n.Id==sphereBranch.Id?
                n with{Properties=new(n.Properties){[key]=JsonSerializer.SerializeToElement(bad)}}:n).ToArray()}),"GRAPH_TYPE");

        var createTarget = Guid.NewGuid();
        var createJoint = Node(GraphNodeTypes.CreateJoint2D, ("entity_id", from), ("other_entity_id", createTarget),
            ("length", 70), ("spring", true), ("hertz_tenths", 20), ("damping_percent", 15), ("collide_connected", false));
        var recreateGraph = graph with { GraphId=Guid.NewGuid(),Events=[Entry(start)],
            Nodes=[start,breaker,createJoint,end],Connections=[Connect(start,"out",breaker),
                Connect(breaker,"out",createJoint),Connect(createJoint,"out",end)] };
        var recreateCompiled = GraphCompiler.Compile(GraphJson.Parse(GraphJson.Serialize(recreateGraph)),
            sceneEntities:new HashSet<Guid>{from,createTarget}, solidBodies:new HashSet<Guid>{from,createTarget},dynamicBodies:new HashSet<Guid>{from});
        var commands = recreateCompiled.Instantiate().Start(new GraphGameSnapshot(100,0,0){JointReader=stretched}).Commands;
        if(commands.Length!=2 || commands[0].Kind!=GraphGameCommandKind.BreakJoint2D ||
            commands[1]!=new GraphGameCommand(GraphGameCommandKind.CreateJoint2D,
                Joint:new GraphJointCreation(from,createTarget,70,true,20,15,false)))
            throw new Exception("Joint recreate deferred command order");
        Reject(()=>recreateCompiled.Instantiate().Start(),"GRAPH_PHYSICS");
        Reject(()=>GraphCompiler.Compile(recreateGraph,dynamicBodies:new HashSet<Guid>()),"GRAPH_REFERENCE");
        GraphDocument MutateCreate(string key,object value)=>recreateGraph with { Nodes=recreateGraph.Nodes.Select(n=>n.Id==createJoint.Id?
            n with { Properties=new(n.Properties){[key]=JsonSerializer.SerializeToElement(value)}}:n).ToArray() };
        Reject(()=>GraphCompiler.Compile(MutateCreate("other_entity_id",from)),"GRAPH_REFERENCE");
        Reject(()=>GraphCompiler.Compile(MutateCreate("length",50001)),"GRAPH_TYPE");
        Reject(()=>GraphCompiler.Compile(MutateCreate("hertz_tenths",0)),"GRAPH_TYPE");
        Reject(()=>GraphCompiler.Compile(MutateCreate("damping_percent",101)),"GRAPH_TYPE");
        Reject(()=>GraphCompiler.Compile(MutateCreate("spring",1)),"GRAPH_TYPE");

        Reject(() => GraphCompiler.Compile(graph, new HashSet<Guid>()), "GRAPH_REFERENCE");
        var badVersion = graph with { Nodes = graph.Nodes.Select(n => n.Id == start.Id ? n with { NodeVersion = 2 } : n).ToArray() };
        Reject(() => GraphCompiler.Compile(badVersion), "GRAPH_NODE");
        var wrongDirection = graph with { Connections = graph.Connections.Select((e, i) => i == 0 ? e with { ToPortId = "out" } : e).ToArray() };
        Reject(() => GraphCompiler.Compile(wrongDirection), "GRAPH_CONNECTION");
        var duplicate = graph with { Connections = graph.Connections.Append(Connect(start, "out", end)).ToArray() };
        Reject(() => GraphCompiler.Compile(duplicate), "GRAPH_CONNECTION");
        var cycle = graph with { Connections = graph.Connections.Select(e => e.FromNodeId == add.Id ? e with { ToNodeId = add.Id } : e).ToArray() };
        Reject(() => GraphCompiler.Compile(cycle), "GRAPH_CYCLE");
        var orphan = graph with { Nodes = graph.Nodes.Append(Node(GraphNodeTypes.End)).ToArray() };
        Reject(() => GraphCompiler.Compile(orphan), "GRAPH_UNREACHABLE");
        var incomplete = graph with { Connections = graph.Connections.Skip(1).ToArray() };
        Reject(() => GraphCompiler.Compile(incomplete), "GRAPH_CONNECTION");
        var unknown = graph with { Nodes = graph.Nodes.Select(n => n.Id == intro.Id ? n with { NodeTypeId = "example.custom" } : n).ToArray() };
        var loadedUnknown = GraphJson.Parse(GraphJson.Serialize(unknown));
        if (loadedUnknown.Nodes.Single(n => n.Id == intro.Id).Properties["text"].GetString() != "Начало")
            throw new Exception("Unknown source node lost data");
        Reject(() => GraphCompiler.Compile(loadedUnknown), "GRAPH_NODE_TYPE");
        var limited = compiled.Instantiate(2);
        Reject(() => limited.Start(), "GRAPH_BUDGET");
        if (limited.ReadInt(variable) != 10) throw new Exception("Failed event partially committed state");
        Reject(() => instance.Enter(trigger, 2), "GRAPH_BUDGET");
        if (instance.ReadInt(variable) != 2) throw new Exception("Shared tick budget mutated state");
        var overflow = graph with
        {
            Nodes = graph.Nodes.Select(n => n.Id == add.Id ? n with
            { Properties = new(n.Properties) { ["value"] = JsonSerializer.SerializeToElement(int.MaxValue) } } : n).ToArray()
        };
        var arithmetic = GraphCompiler.Compile(overflow).Instantiate();
        arithmetic.Start();
        arithmetic.Enter(trigger);
        Reject(() => arithmetic.Enter(trigger), "GRAPH_OVERFLOW");
        if (arithmetic.ReadInt(variable) != int.MaxValue) throw new Exception("Overflow mutated state");

        // Each new arithmetic operator uses checked Int32 and the same atomic event transaction.
        GraphDocument NumericVariant(string operation, int initial, int operand, string comparison, int threshold)
        {
            GraphNode ReplaceNumeric(GraphNode node, string type, int value) => node with
            { NodeTypeId = type, Ports = GraphNodeTypes.Ports(type),
                Properties = new() { ["variable_id"] = JsonSerializer.SerializeToElement(variable),
                    ["value"] = JsonSerializer.SerializeToElement(value) } };
            return graph with { Nodes = graph.Nodes.Select(n => n.Id == set.Id
                ? ReplaceNumeric(n, GraphNodeTypes.SetInt, initial) : n.Id == add.Id
                ? ReplaceNumeric(n, operation, operand) : n.Id == branch.Id
                ? ReplaceNumeric(n, comparison, threshold) : n).ToArray() };
        }
        foreach (var (operation, initial, operand, expected) in new[]
        {
            (GraphNodeTypes.SubtractInt, 12, 3, 9), (GraphNodeTypes.MultiplyInt, 12, -3, -36),
            (GraphNodeTypes.DivideInt, -13, 3, -4), (GraphNodeTypes.ModuloInt, -13, 3, -1),
            (GraphNodeTypes.ModuloInt, int.MinValue, -1, 0)
        })
        {
            var numeric = GraphCompiler.Compile(NumericVariant(operation, initial, operand,
                GraphNodeTypes.BranchIntEq, expected)).Instantiate();
            numeric.Start();
            if (numeric.Enter(trigger).Message != "Собрано" || numeric.ReadInt(variable) != expected)
                throw new Exception("New integer operation: " + operation);
        }
        foreach (var (comparison, trueThreshold, falseThreshold) in new[]
        {
            (GraphNodeTypes.BranchIntGe, 4, 5), (GraphNodeTypes.BranchIntGt, 3, 4),
            (GraphNodeTypes.BranchIntLe, 4, 3), (GraphNodeTypes.BranchIntLt, 5, 4),
            (GraphNodeTypes.BranchIntEq, 4, 5), (GraphNodeTypes.BranchIntNe, 5, 4)
        })
        {
            foreach (var (threshold, expected) in new[] { (trueThreshold, "Собрано"), (falseThreshold, "Ещё один") })
            {
                var numeric = GraphCompiler.Compile(NumericVariant(GraphNodeTypes.AddInt, 4, 0,
                    comparison, threshold)).Instantiate();
                numeric.Start();
                if (numeric.Enter(trigger).Message != expected) throw new Exception("Comparison: " + comparison);
            }
        }
        foreach (string op in new[] { GraphNodeTypes.DivideInt, GraphNodeTypes.ModuloInt })
            Reject(() => GraphCompiler.Compile(NumericVariant(op, 4, 0, GraphNodeTypes.BranchIntEq, 0)),
                "GRAPH_DIVIDE_ZERO");
        foreach (var (operation, initial, operand) in new[]
        {
            (GraphNodeTypes.SubtractInt, int.MinValue, 1),
            (GraphNodeTypes.MultiplyInt, int.MaxValue, 2),
            (GraphNodeTypes.DivideInt, int.MinValue, -1)
        })
        {
            var numeric = GraphCompiler.Compile(NumericVariant(operation, initial, operand,
                GraphNodeTypes.BranchIntEq, 0)).Instantiate();
            numeric.Start();
            Reject(() => numeric.Enter(trigger), "GRAPH_OVERFLOW");
            if (numeric.ReadInt(variable) != initial) throw new Exception("New integer overflow mutated state");
        }

        // A variable operand is resolved against current transactional values, not the initial defaults.
        Guid operandVariable = Guid.NewGuid();
        var divideFromVariable = NumericVariant(GraphNodeTypes.DivideInt, 12, 1, GraphNodeTypes.BranchIntGt, 0);
        GraphNode VariableOperand(GraphNode node, Guid operandId) => node with
        { Properties = new() { ["variable_id"] = JsonSerializer.SerializeToElement(variable),
            ["operand_variable_id"] = JsonSerializer.SerializeToElement(operandId) } };
        divideFromVariable = divideFromVariable with
        {
            Variables = divideFromVariable.Variables.Append(new GraphVariable
            { Id = operandVariable, Name = "Divisor", DataType = "Int32", DefaultValue = JsonSerializer.SerializeToElement(3) }).ToArray(),
            Nodes = divideFromVariable.Nodes.Select(n => n.Id == add.Id || n.Id == branch.Id
                ? VariableOperand(n, operandVariable) : n).ToArray()
        };
        var variableMath = GraphCompiler.Compile(divideFromVariable).Instantiate();
        variableMath.Start();
        if (variableMath.Enter(trigger).Message != "Собрано" || variableMath.ReadInt(variable) != 4 ||
            variableMath.Enter(trigger).Message != "Ещё один" || variableMath.ReadInt(variable) != 1)
            throw new Exception("Variable operands");
        Reject(() => GraphCompiler.Compile(divideFromVariable with
        {
            Nodes = divideFromVariable.Nodes.Select(n => n.Id == add.Id ? VariableOperand(n, Guid.NewGuid()) : n).ToArray()
        }), "GRAPH_REFERENCE");
        Reject(() => GraphCompiler.Compile(divideFromVariable with
        {
            Nodes = divideFromVariable.Nodes.Select(n => n.Id == add.Id ? n with
            { Properties = new(n.Properties) { ["value"] = JsonSerializer.SerializeToElement(1) } } : n).ToArray()
        }), "GRAPH_PROPERTY");
        var zeroDivisor = divideFromVariable with
        {
            Variables = divideFromVariable.Variables.Select(v => v.Id == operandVariable ? v with
                { DefaultValue = JsonSerializer.SerializeToElement(0) } : v).ToArray()
        };
        var zero = GraphCompiler.Compile(zeroDivisor).Instantiate();
        zero.Start();
        Reject(() => zero.Enter(trigger), "GRAPH_DIVIDE_ZERO");
        if (zero.ReadInt(variable) != 12 || zero.ReadInt(operandVariable) != 0)
            throw new Exception("Variable divide-by-zero mutated state");

        // A visibility command is typed and isolated, with exact scene-target validation.
        Guid visualId = Guid.NewGuid();
        var hideVisual = Node(GraphNodeTypes.SetVisible, ("entity_id", visualId), ("visible", false));
        var visualGraph = graph with
        {
            Nodes = graph.Nodes.Append(hideVisual).ToArray(),
            Connections = graph.Connections.Where(edge => edge.FromNodeId != start.Id)
                .Append(Connect(start, "out", hideVisual)).Append(Connect(hideVisual, "out", set)).ToArray()
        };
        var visualProgram = GraphCompiler.Compile(visualGraph, sceneEntities: new HashSet<Guid> { visualId });
        if (!visualProgram.Instantiate().Start().Commands.SequenceEqual(new[]
            { new GraphGameCommand(GraphGameCommandKind.SetVisible, EntityId: visualId, Visible: false) }))
            throw new Exception("Typed visibility command");
        Reject(() => GraphCompiler.Compile(visualGraph, sceneEntities: new HashSet<Guid>()), "GRAPH_REFERENCE");
        Reject(() => GraphCompiler.Compile(visualGraph with
        {
            Nodes = visualGraph.Nodes.Select(n => n.Id == hideVisual.Id ? n with
            { Properties = new(n.Properties) { ["visible"] = JsonSerializer.SerializeToElement(1) } } : n).ToArray()
        }), "GRAPH_TYPE");
        var visualBounded = visualProgram.Instantiate(2);
        Reject(() => visualBounded.Start(), "GRAPH_BUDGET");
        if (visualBounded.ReadInt(variable) != 10) throw new Exception("Visibility event mutated state on budget fault");

        // A graph commands an authored clip through a typed, deferred action. Invalid targets and values fail before execution.
        foreach (var (action, expected) in new[] { ("pause", GraphAnimationAction.Pause), ("resume", GraphAnimationAction.Resume), ("restart", GraphAnimationAction.Restart) })
        {
            var control = hideVisual with { NodeTypeId = GraphNodeTypes.ControlAnimation, Ports = GraphNodeTypes.Ports(GraphNodeTypes.ControlAnimation),
                Properties = new() { ["entity_id"] = JsonSerializer.SerializeToElement(visualId), ["action"] = JsonSerializer.SerializeToElement(action) } };
            var animationGraph = visualGraph with { Nodes = visualGraph.Nodes.Select(n => n.Id == control.Id ? control : n).ToArray() };
            var animation = GraphCompiler.Compile(animationGraph, sceneEntities: new HashSet<Guid> { visualId }, sceneAnimations: new HashSet<Guid> { visualId });
            if (!animation.Instantiate().Start().Commands.SequenceEqual(new[]
                { new GraphGameCommand(GraphGameCommandKind.ControlAnimation, (int)expected, EntityId: visualId) }))
                throw new Exception("Typed animation action");
            Reject(() => GraphCompiler.Compile(animationGraph, sceneAnimations: new HashSet<Guid>()), "GRAPH_REFERENCE");
            Reject(() => GraphCompiler.Compile(animationGraph with { Nodes = animationGraph.Nodes.Select(n => n.Id == control.Id
                ? control with { Properties = new(control.Properties) { ["action"] = JsonSerializer.SerializeToElement("execute") } } : n).ToArray() }), "GRAPH_TYPE");
            var animationBounded = animation.Instantiate(2);
            Reject(() => animationBounded.Start(), "GRAPH_BUDGET");
            if (animationBounded.ReadInt(variable) != 10) throw new Exception("Animation event committed on budget fault");
        }

        Guid clipId = Guid.NewGuid(), otherEntity = Guid.NewGuid();
        var selectClip = hideVisual with
        {
            NodeTypeId = GraphNodeTypes.SelectAnimation, Ports = GraphNodeTypes.Ports(GraphNodeTypes.SelectAnimation),
            Properties = new() { ["entity_id"] = JsonSerializer.SerializeToElement(visualId), ["clip_id"] = JsonSerializer.SerializeToElement(clipId) }
        };
        var selectionGraph = visualGraph with { Nodes = visualGraph.Nodes.Select(n => n.Id == selectClip.Id ? selectClip : n).ToArray() };
        var clipMap = new Dictionary<Guid, IReadOnlySet<Guid>> { [visualId] = new HashSet<Guid> { clipId }, [otherEntity] = new HashSet<Guid> { Guid.NewGuid() } };
        var selectionProgram = GraphCompiler.Compile(selectionGraph, animationClips: clipMap);
        if (!selectionProgram.Instantiate().Start().Commands.SequenceEqual(new[]
            { new GraphGameCommand(GraphGameCommandKind.SelectAnimation, EntityId: visualId, AnimationClipId: clipId) }))
            throw new Exception("Typed animation selection");
        Reject(() => GraphCompiler.Compile(selectionGraph with { Nodes = selectionGraph.Nodes.Select(n => n.Id == selectClip.Id
            ? selectClip with { Properties = new(selectClip.Properties) { ["entity_id"] = JsonSerializer.SerializeToElement(otherEntity) } } : n).ToArray() },
            animationClips: clipMap), "GRAPH_REFERENCE");

        var activeClip=Node(GraphNodeTypes.BranchAnimationClip,("entity_id",visualId),("clip_id",clipId));
        var activeGraph=selectionGraph with
        {
            Nodes=selectionGraph.Nodes.Append(activeClip).ToArray(),
            Connections=selectionGraph.Connections.Where(edge=>edge.FromNodeId!=start.Id)
                .Append(Connect(start,"out",activeClip)).Append(Connect(activeClip,"true",selectClip))
                .Append(Connect(activeClip,"false",set)).ToArray()
        };
        var activeProgram=GraphCompiler.Compile(activeGraph,animationClips:clipMap);
        GraphGameSnapshot ActiveState(Guid id,bool available=true)=>new(100,0,0){AnimationReader=new AnimationReader(visualId,id,available)};
        if(activeProgram.Instantiate().Start(ActiveState(clipId)).Commands.Single().AnimationClipId!=clipId||
            activeProgram.Instantiate().Start(ActiveState(Guid.NewGuid())).Commands.Length!=0)
            throw new Exception("Active animation branch");
        Reject(()=>activeProgram.Instantiate().Start(ActiveState(clipId,false)),"GRAPH_ANIMATION");
        Reject(()=>activeProgram.Instantiate().Start(),"GRAPH_ANIMATION");
        Reject(()=>GraphCompiler.Compile(activeGraph,animationClips:new Dictionary<Guid,IReadOnlySet<Guid>>()),"GRAPH_REFERENCE");

        var completed = Node(GraphNodeTypes.AnimationCompleted, ("entity_id", visualId), ("clip_id", clipId));
        var completionGraph = selectionGraph with
        {
            Nodes = selectionGraph.Nodes.Append(completed).ToArray(),
            Events = selectionGraph.Events.Append(Entry(completed)).ToArray(),
            Connections = selectionGraph.Connections.Append(Connect(completed, "out", selectClip)).ToArray()
        };
        var completionProgram = GraphCompiler.Compile(completionGraph, animationClips: clipMap);
        var completion = completionProgram.Instantiate();
        if (!completionProgram.HasAnimationCompletionBindings || !completion.HasAnimationCompletion(visualId, clipId) ||
            completion.HasAnimationCompletion(otherEntity, clipId) ||
            completion.AnimationCompleted(otherEntity, clipId, 256).Trace.Length != 0 ||
            !completion.AnimationCompleted(visualId, clipId, 256).Commands.SequenceEqual(new[]
                { new GraphGameCommand(GraphGameCommandKind.SelectAnimation, EntityId: visualId, AnimationClipId: clipId) }))
            throw new Exception("Typed completion event dispatch");
        Reject(() => completion.AnimationCompleted(visualId, clipId, 0), "GRAPH_BUDGET");
        Reject(() => GraphCompiler.Compile(completionGraph with { Nodes = completionGraph.Nodes.Select(n => n.Id == completed.Id
            ? completed with { Properties = new(completed.Properties) { ["clip_id"] = JsonSerializer.SerializeToElement(Guid.NewGuid()) } } : n).ToArray() },
            animationClips: clipMap), "GRAPH_REFERENCE");
        var duplicateCompletion = Node(GraphNodeTypes.AnimationCompleted, ("entity_id", visualId), ("clip_id", clipId));
        Reject(() => GraphCompiler.Compile(completionGraph with {
            Nodes = completionGraph.Nodes.Append(duplicateCompletion).ToArray(),
            Events = completionGraph.Events.Append(Entry(duplicateCompletion)).ToArray(),
            Connections = completionGraph.Connections.Append(Connect(duplicateCompletion, "out", selectClip)).ToArray()
        }, animationClips: clipMap), "GRAPH_EVENT");

        Guid markerId=Guid.NewGuid();
        var markerNode=Node(GraphNodeTypes.AnimationMarker,("entity_id",visualId),("marker_id",markerId));
        var markerGraph=selectionGraph with
        {
            Nodes=selectionGraph.Nodes.Append(markerNode).ToArray(),
            Events=selectionGraph.Events.Append(Entry(markerNode)).ToArray(),
            Connections=selectionGraph.Connections.Append(Connect(markerNode,"out",selectClip)).ToArray()
        };
        var markerMap=new Dictionary<Guid,IReadOnlySet<Guid>> { [visualId]=new HashSet<Guid>{markerId} };
        var markerProgram=GraphCompiler.Compile(markerGraph,animationClips:clipMap,animationMarkers:markerMap);
        var markerRuntime=markerProgram.Instantiate();
        if(!markerProgram.HasAnimationMarkerBindings||!markerRuntime.HasAnimationMarker(visualId,markerId)||
            markerRuntime.AnimationMarker(otherEntity,markerId,256).Trace.Length!=0||
            markerRuntime.AnimationMarker(visualId,markerId,256).Commands.Single().AnimationClipId!=clipId)
            throw new Exception("Typed marker event");
        Reject(()=>markerRuntime.AnimationMarker(visualId,markerId,0),"GRAPH_BUDGET");
        Reject(()=>GraphCompiler.Compile(markerGraph,animationClips:clipMap,animationMarkers:new Dictionary<Guid,IReadOnlySet<Guid>>()),"GRAPH_REFERENCE");
        var duplicateMarker=Node(GraphNodeTypes.AnimationMarker,("entity_id",visualId),("marker_id",markerId));
        Reject(()=>GraphCompiler.Compile(markerGraph with {
            Nodes=markerGraph.Nodes.Append(duplicateMarker).ToArray(),Events=markerGraph.Events.Append(Entry(duplicateMarker)).ToArray(),
            Connections=markerGraph.Connections.Append(Connect(duplicateMarker,"out",selectClip)).ToArray()
        },animationClips:clipMap,animationMarkers:markerMap),"GRAPH_EVENT");

        // A variable message reads the live numeric value and can be explicitly cleared.
        GraphNode IntegerMessage(GraphNode node, string prefix) => node with
        { NodeTypeId = GraphNodeTypes.MessageInt, Ports = GraphNodeTypes.Ports(GraphNodeTypes.MessageInt),
            Properties = new() { ["text"] = JsonSerializer.SerializeToElement(prefix),
                ["variable_id"] = JsonSerializer.SerializeToElement(variable) } };
        var hudGraph = graph with
        {
            Nodes = graph.Nodes.Select(n => n.Id == win.Id || n.Id == keep.Id ? IntegerMessage(n, "Счёт: ")
                : n.Id == intro.Id ? n with { NodeTypeId = GraphNodeTypes.ClearMessage,
                    Ports = GraphNodeTypes.Ports(GraphNodeTypes.ClearMessage), Properties = new() } : n).ToArray()
        };
        var hud = GraphCompiler.Compile(hudGraph).Instantiate();
        if (hud.Start().Message != "" || hud.Enter(trigger).Message != "Счёт: 1" ||
            hud.Enter(trigger).Message != "Счёт: 2" || hud.Enter(Guid.NewGuid()).Message is not null)
            throw new Exception("Variable HUD / clear message");
        Reject(() => GraphCompiler.Compile(hudGraph with
        {
            Nodes = hudGraph.Nodes.Select(n => n.Id == win.Id ? IntegerMessage(n, new string('x', 281)) : n).ToArray()
        }), "GRAPH_TYPE");
        Reject(() => GraphCompiler.Compile(hudGraph with
        {
            Nodes = hudGraph.Nodes.Select(n => n.Id == win.Id ? n with
            { Properties = new(n.Properties) { ["variable_id"] = JsonSerializer.SerializeToElement(Guid.NewGuid()) } } : n).ToArray()
        }), "GRAPH_REFERENCE");

        // Gameplay commands are inert typed results until the whole bounded event succeeds.
        var health = Node(GraphNodeTypes.ChangeHealth, ("value", -25));
        var finish = Node(GraphNodeTypes.Win);
        var exit = Node(GraphNodeTypes.TriggerExit, ("entity_id", trigger));
        var exitHealth = Node(GraphNodeTypes.ChangeHealth, ("value", 5));
        var actions = graph with
        {
            Nodes = graph.Nodes.Append(health).Append(finish).Append(exit).Append(exitHealth).ToArray(),
            Events = graph.Events.Append(Entry(exit)).ToArray(),
            Connections = graph.Connections.Where(edge => edge.FromNodeId != start.Id && edge.FromNodeId != win.Id)
                .Append(Connect(start, "out", health)).Append(Connect(health, "out", set))
                .Append(Connect(win, "out", finish)).Append(Connect(finish, "out", end))
                .Append(Connect(exit, "out", exitHealth)).Append(Connect(exitHealth, "out", end)).ToArray()
        };
        var actionProgram = GraphCompiler.Compile(actions);
        if (!actionProgram.HasHealthCommands) throw new Exception("Health command declaration");
        var actionInstance = actionProgram.Instantiate();
        if (!actionInstance.Start().Commands.SequenceEqual(new[] { new GraphGameCommand(GraphGameCommandKind.ChangeHealth, -25) }) ||
            !actionInstance.Exit(trigger).Commands.SequenceEqual(new[] { new GraphGameCommand(GraphGameCommandKind.ChangeHealth, 5) }) ||
            actionInstance.Enter(trigger).Commands.Length != 0 ||
            !actionInstance.Enter(trigger).Commands.SequenceEqual(new[] { new GraphGameCommand(GraphGameCommandKind.Win) }))
            throw new Exception("Graph command sequence");
        var bounded = actionProgram.Instantiate(2);
        Reject(() => bounded.Start(), "GRAPH_BUDGET");
        if (bounded.ReadInt(variable) != 10) throw new Exception("Failed command event mutated variables");
        Reject(() => GraphCompiler.Compile(actions with
        {
            Nodes = actions.Nodes.Select(n => n.Id == health.Id
                ? n with { Properties = new() { ["value"] = JsonSerializer.SerializeToElement(-101) } } : n).ToArray()
        }), "GRAPH_TYPE");

        var timerA = Node(GraphNodeTypes.Timer, ("interval_ticks", 2), ("repeat", true));
        var timerB = Node(GraphNodeTypes.Timer, ("interval_ticks", 2), ("repeat", false));
        var clockGraph = graph with
        {
            Nodes = graph.Nodes.Append(timerA).Append(timerB).ToArray(),
            Events = graph.Events.Append(Entry(timerA)).Append(Entry(timerB)).ToArray(),
            Connections = graph.Connections.Append(Connect(timerA, "out", add)).Append(Connect(timerB, "out", add)).ToArray()
        };
        var clockProgram = GraphCompiler.Compile(clockGraph);
        if (!clockProgram.HasTimers) throw new Exception("Timer declaration");
        var clock = clockProgram.Instantiate();
        if (clock.AdvanceTimerTick().Length != 0) throw new Exception("Unstarted graph clock advanced");
        clock.Start();
        if (clock.AdvanceTimerTick().Length != 0 || !clock.AdvanceTimerTick().SequenceEqual(new[] { timerA.Id, timerB.Id }))
            throw new Exception("Timer interval or deterministic order");
        if (clock.FireTimer(timerA.Id, 256).Message != "Ещё один" ||
            clock.FireTimer(timerA.Id, 256).Trace.Length != 0 ||
            clock.FireTimer(timerB.Id, 256).Message != "Собрано" || clock.ReadInt(variable) != 2)
            throw new Exception("Timer dispatch or duplicate");
        if (clock.AdvanceTimerTick().Length != 0 || !clock.AdvanceTimerTick().SequenceEqual(new[] { timerA.Id }))
            throw new Exception("Repeated or one-shot timer");
        Reject(() => clock.FireTimer(timerA.Id, 2), "GRAPH_BUDGET");
        if (clock.ReadInt(variable) != 2) throw new Exception("Timer fault mutated variables");
        var separateClock = clockProgram.Instantiate();
        separateClock.Start();
        if (separateClock.AdvanceTimerTick().Length != 0 || separateClock.ReadInt(variable) != 0)
            throw new Exception("Timer state shared between worlds");
        Reject(() => GraphCompiler.Compile(clockGraph with
        {
            Nodes = clockGraph.Nodes.Select(n => n.Id == timerA.Id
                ? n with { Properties = new(n.Properties) { ["interval_ticks"] = JsonSerializer.SerializeToElement(0) } } : n).ToArray()
        }), "GRAPH_TYPE");
        Reject(() => GraphCompiler.Compile(clockGraph with
        {
            Nodes = clockGraph.Nodes.Select(n => n.Id == timerB.Id
                ? n with { Properties = new(n.Properties) { ["repeat"] = JsonSerializer.SerializeToElement("yes") } } : n).ToArray()
        }), "GRAPH_TYPE");

        var destination = Guid.NewGuid();
        var go = Node(GraphNodeTypes.ChangeScene, ("scene_id", destination));
        var transition = graph with
        {
            Nodes = graph.Nodes.Append(go).ToArray(),
            Connections = graph.Connections.Where(edge => edge.FromNodeId != intro.Id)
                .Append(Connect(intro, "out", go)).Append(Connect(go, "out", end)).ToArray()
        };
        var travel = GraphCompiler.Compile(transition, new HashSet<Guid> { trigger }, new HashSet<Guid> { destination }).Instantiate();
        if (!travel.Start().Commands.SequenceEqual(new[] { new GraphGameCommand(GraphGameCommandKind.ChangeScene, SceneId: destination) }))
            throw new Exception("Graph scene transition typed command");
        Reject(() => GraphCompiler.Compile(transition, new HashSet<Guid> { trigger }, new HashSet<Guid>()), "GRAPH_REFERENCE");
        Reject(() => GraphCompiler.Compile(transition with
        {
            Nodes = transition.Nodes.Select(n => n.Id == go.Id
                ? n with { Properties = new() { ["scene_id"] = JsonSerializer.SerializeToElement(Guid.Empty) } } : n).ToArray()
        }), "GRAPH_REFERENCE");

        var pressed = Node(GraphNodeTypes.KeyDown, ("key", "A"));
        var released = Node(GraphNodeTypes.KeyUp, ("key", "A"));
        var keys = graph with
        {
            Nodes = graph.Nodes.Append(pressed).Append(released).ToArray(),
            Events = graph.Events.Append(Entry(pressed)).Append(Entry(released)).ToArray(),
            Connections = graph.Connections.Append(Connect(pressed, "out", add)).Append(Connect(released, "out", add)).ToArray()
        };
        var keyProgram = GraphCompiler.Compile(keys);
        var keyInstance = keyProgram.Instantiate();
        keyInstance.Start();
        if (!keyProgram.HasKeyBindings || !keyInstance.HasKeyEvent("A", true) || !keyInstance.HasKeyEvent("A", false) ||
            keyInstance.KeyChanged("B", true, 256).Trace.Length != 0 ||
            keyInstance.KeyChanged("A", true, 256).Message != "Ещё один" ||
            keyInstance.KeyChanged("A", false, 256).Message != "Собрано" || keyInstance.ReadInt(variable) != 2)
            throw new Exception("Graph keyboard bindings");
        var duplicateKey = Node(GraphNodeTypes.KeyDown, ("key", "A"));
        Reject(() => GraphCompiler.Compile(keys with
        {
            Nodes = keys.Nodes.Append(duplicateKey).ToArray(), Events = keys.Events.Append(Entry(duplicateKey)).ToArray(),
            Connections = keys.Connections.Append(Connect(duplicateKey, "out", end)).ToArray()
        }), "GRAPH_EVENT");
        Reject(() => GraphCompiler.Compile(keys with
        {
            Nodes = keys.Nodes.Select(n => n.Id == pressed.Id
                ? n with { Properties = new() { ["key"] = JsonSerializer.SerializeToElement("Escape") } } : n).ToArray()
        }), "GRAPH_TYPE");
        var buttonId = Guid.NewGuid();
        var buttonEvent = Node(GraphNodeTypes.UiClick, ("button_id", buttonId));
        var buttons = graph with
        {
            Nodes = graph.Nodes.Append(buttonEvent).ToArray(),
            Events = graph.Events.Append(Entry(buttonEvent)).ToArray(),
            Connections = graph.Connections.Append(Connect(buttonEvent, "out", add)).ToArray()
        };
        var buttonProgram = GraphCompiler.Compile(buttons, sceneButtons: new HashSet<Guid> { buttonId });
        var buttonInstance = buttonProgram.Instantiate();
        buttonInstance.Start();
        if (!buttonProgram.HasUiBindings || !buttonInstance.HasUiEvent(buttonId) ||
            buttonInstance.ClickUi(Guid.NewGuid(), 256).Trace.Length != 0 ||
            buttonInstance.ClickUi(buttonId, 256).Message != "Ещё один" ||
            buttonInstance.ClickUi(buttonId, 256).Message != "Собрано" || buttonInstance.ReadInt(variable) != 2)
            throw new Exception("Graph UI dispatch");
        Reject(() => GraphCompiler.Compile(buttons, sceneButtons: new HashSet<Guid>()), "GRAPH_REFERENCE");
        var duplicateButton = Node(GraphNodeTypes.UiClick, ("button_id", buttonId));
        Reject(() => GraphCompiler.Compile(buttons with
        {
            Nodes = buttons.Nodes.Append(duplicateButton).ToArray(),
            Events = buttons.Events.Append(Entry(duplicateButton)).ToArray(),
            Connections = buttons.Connections.Append(Connect(duplicateButton, "out", end)).ToArray()
        }), "GRAPH_EVENT");
        var hideHud = Node(GraphNodeTypes.SetHudVisible, ("element_id", buttonId), ("visible", false));
        var toggleHud = buttons with
        {
            Nodes = buttons.Nodes.Append(hideHud).ToArray(),
            Connections = buttons.Connections.Where(edge => edge.FromNodeId != buttonEvent.Id)
                .Append(Connect(buttonEvent, "out", hideHud)).Append(Connect(hideHud, "out", end)).ToArray()
        };
        var hudInstance = GraphCompiler.Compile(toggleHud, sceneButtons: new HashSet<Guid> { buttonId },
            hudElements: new HashSet<Guid> { buttonId }).Instantiate();
        hudInstance.Start();
        if (!hudInstance.ClickUi(buttonId, 256).Commands.SequenceEqual(new[]
            { new GraphGameCommand(GraphGameCommandKind.SetHudVisible, Visible: false, HudElementId: buttonId) }))
            throw new Exception("Typed HUD visibility command");
        Reject(() => GraphCompiler.Compile(toggleHud, hudElements: new HashSet<Guid>()), "GRAPH_REFERENCE");
        Reject(() => GraphCompiler.Compile(toggleHud with
        {
            Nodes = toggleHud.Nodes.Select(n => n.Id == hideHud.Id
                ? n with { Properties = new() { ["element_id"] = JsonSerializer.SerializeToElement(buttonId), ["visible"] = JsonSerializer.SerializeToElement(1) } } : n).ToArray()
        }), "GRAPH_TYPE");
        // A gameplay counter is an immutable host snapshot, including after a deferred ChangeHealth command.
        var readHealth = Node(GraphNodeTypes.ReadGameInt, ("variable_id", variable), ("source", "health"));
        var readCollected = Node(GraphNodeTypes.ReadGameInt, ("variable_id", variable), ("source", "collected"));
        var readGoal = Node(GraphNodeTypes.ReadGameInt, ("variable_id", variable), ("source", "goal"));
        var healthChange = Node(GraphNodeTypes.ChangeHealth, ("value", -10));
        var gameGraph = graph with
        {
            Nodes = [start, healthChange, readHealth, enter, readCollected, end],
            Events = [Entry(start), Entry(enter)],
            Connections = [Connect(start, "out", healthChange), Connect(healthChange, "out", readHealth),
                Connect(readHealth, "out", end), Connect(enter, "out", readCollected), Connect(readCollected, "out", end)]
        };
        var gameProgram = GraphCompiler.Compile(gameGraph, new HashSet<Guid> { trigger });
        var gameInstance = gameProgram.Instantiate();
        Reject(() => gameInstance.Start(), "GRAPH_CONTEXT");
        if (gameInstance.ReadInt(variable) != 10) throw new Exception("Unavailable snapshot committed graph state");
        Reject(() => gameInstance.Start(new GraphGameSnapshot(101, 2, 5)), "GRAPH_CONTEXT");
        var gameStart = gameInstance.Start(new GraphGameSnapshot(75, 2, 5));
        if (gameInstance.ReadInt(variable) != 75 || gameStart.Commands.Single().Kind != GraphGameCommandKind.ChangeHealth)
            throw new Exception("Game snapshot or deferred command");
        gameInstance.Enter(trigger, game: new GraphGameSnapshot(65, 3, 5));
        if (gameInstance.ReadInt(variable) != 3) throw new Exception("Fresh gameplay sample on new event");
        var goalProgram = GraphCompiler.Compile(graph with { Nodes = [start, readGoal, end],
            Events = [Entry(start)], Connections = [Connect(start, "out", readGoal), Connect(readGoal, "out", end)] }).Instantiate();
        goalProgram.Start(new GraphGameSnapshot(100, 0, 5));
        if (goalProgram.ReadInt(variable) != 5) throw new Exception("Goal count read");
        Reject(() => GraphCompiler.Compile(gameGraph with { Nodes = gameGraph.Nodes.Select(n => n.Id == readHealth.Id
            ? n with { Properties = new() { ["variable_id"] = JsonSerializer.SerializeToElement(variable), ["source"] = JsonSerializer.SerializeToElement("arbitrary") } }
            : n).ToArray() }, new HashSet<Guid> { trigger }), "GRAPH_TYPE");

        var moveStart = Node(GraphNodeTypes.MovementStart);
        var moveStop = Node(GraphNodeTypes.MovementStop);
        var movingMessage = Node(GraphNodeTypes.Message, ("text", "Движение"));
        var idleMessage = Node(GraphNodeTypes.Message, ("text", "Покой"));
        var motion = graph with { Nodes = [start, moveStart, moveStop, movingMessage, idleMessage, end],
            Events = [Entry(start), Entry(moveStart), Entry(moveStop)],
            Connections = [Connect(start, "out", end), Connect(moveStart, "out", movingMessage), Connect(movingMessage, "out", end),
                Connect(moveStop, "out", idleMessage), Connect(idleMessage, "out", end)] };
        var movement = GraphCompiler.Compile(GraphJson.Parse(GraphJson.Serialize(motion))).Instantiate();
        movement.Start();
        if (!movement.HasMovementBindings || movement.MovementChanged(true, 256).Message != "Движение" ||
            movement.MovementChanged(false, 256).Message != "Покой")
            throw new Exception("Movement event entries");
        Reject(() => movement.MovementChanged(true, 1), "GRAPH_BUDGET");
        var duplicateStart = Node(GraphNodeTypes.MovementStart);
        Reject(() => GraphCompiler.Compile(motion with { Nodes = motion.Nodes.Append(duplicateStart).ToArray(),
            Events = motion.Events.Append(Entry(duplicateStart)).ToArray(),
            Connections = motion.Connections.Append(Connect(duplicateStart, "out", end)).ToArray() }), "GRAPH_EVENT");

        // A contact edge is keyed by an unordered pair, not by player or collider shape index.
        var actorId = Guid.NewGuid();
        var supportId = Guid.NewGuid();
        var contactEnter = Node(GraphNodeTypes.ContactEnter, ("entity_id", actorId), ("other_entity_id", supportId));
        var contactExit = Node(GraphNodeTypes.ContactExit, ("entity_id", actorId), ("other_entity_id", supportId));
        var contacts = graph with { Nodes = [start, contactEnter, contactExit, movingMessage, idleMessage, end],
            Events = [Entry(start), Entry(contactEnter), Entry(contactExit)],
            Connections = [Connect(start, "out", end), Connect(contactEnter, "out", movingMessage), Connect(movingMessage, "out", end),
                Connect(contactExit, "out", idleMessage), Connect(idleMessage, "out", end)] };
        var dynamicContacts = new HashSet<Guid> { actorId };
        var solidContacts = new HashSet<Guid> { actorId, supportId };
        var compiledContacts = GraphCompiler.Compile(GraphJson.Parse(GraphJson.Serialize(contacts)),
            sceneEntities: solidContacts, dynamicBodies: dynamicContacts, solidBodies: solidContacts);
        var pair = GraphContactPair.Create(actorId, supportId);
        if (!compiledContacts.ContactPairs.SequenceEqual([pair])) throw new Exception("Unique contact pair");
        var contactInstance = compiledContacts.Instantiate();
        contactInstance.Start();
        if (contactInstance.ContactChanged(new(supportId, actorId), true, 256).Message != "Движение" ||
            contactInstance.ContactChanged(pair, false, 256).Message != "Покой" ||
            contactInstance.ContactChanged(new(actorId, Guid.NewGuid()), true, 256).Trace.Length != 0)
            throw new Exception("Contact pair dispatch or canonical direction");
        Reject(() => contactInstance.ContactChanged(pair, true, 1), "GRAPH_BUDGET");
        Reject(() => GraphCompiler.Compile(contacts, dynamicBodies: new HashSet<Guid>(), solidBodies: solidContacts), "GRAPH_REFERENCE");
        Reject(() => GraphCompiler.Compile(contacts, dynamicBodies: dynamicContacts, solidBodies: dynamicContacts), "GRAPH_REFERENCE");
        var self = contactEnter with { Properties = new(contactEnter.Properties) { ["other_entity_id"] = JsonSerializer.SerializeToElement(actorId) } };
        Reject(() => GraphCompiler.Compile(contacts with { Nodes = [start, self, contactExit, movingMessage, idleMessage, end] }), "GRAPH_REFERENCE");
        var reversed = Node(GraphNodeTypes.ContactEnter, ("entity_id", supportId), ("other_entity_id", actorId));
        Reject(() => GraphCompiler.Compile(contacts with { Nodes = contacts.Nodes.Append(reversed).ToArray(),
            Events = contacts.Events.Append(Entry(reversed)).ToArray(), Connections = contacts.Connections.Append(Connect(reversed, "out", end)).ToArray() },
            dynamicBodies: solidContacts, solidBodies: solidContacts), "GRAPH_EVENT");

        // A 3D pair with identical UUID values is still a different native namespace.
        var enter3D=Node(GraphNodeTypes.ContactEnter3D,("from_3d_id",actorId),("to_3d_id",supportId));
        var exit3D=Node(GraphNodeTypes.ContactExit3D,("from_3d_id",actorId),("to_3d_id",supportId));
        var contacts3D=contacts with {Nodes=contacts.Nodes.Concat(new[]{enter3D,exit3D}).ToArray(),
            Events=contacts.Events.Concat(new[]{Entry(enter3D),Entry(exit3D)}).ToArray(),
            Connections=contacts.Connections.Concat(new[]{Connect(enter3D,"out",idleMessage),Connect(exit3D,"out",movingMessage)}).ToArray()};
        var compiledContactEvent3D=GraphCompiler.Compile(GraphJson.Parse(GraphJson.Serialize(contacts3D)),sceneEntities:solidContacts,
            dynamicBodies:dynamicContacts,solidBodies:solidContacts,sceneObjects3D:solidContacts,physicalBodies3D:solidContacts);
        var contactEventInstance3D=compiledContactEvent3D.Instantiate();contactEventInstance3D.Start();
        if(!compiledContactEvent3D.ContactPairs.SequenceEqual([pair])||!compiledContactEvent3D.ContactPairs3D.SequenceEqual([pair])||
            !contactEventInstance3D.HasContactEvent3D(new(supportId,actorId),true)||
            contactEventInstance3D.HasContactEvent3D(pair with {Sensor=true},true)||
            contactEventInstance3D.ContactChanged3D(new(supportId,actorId),true,256).Message!="Покой"||
            contactEventInstance3D.ContactChanged3D(pair,false,256).Message!="Движение"||
            contactEventInstance3D.ContactChanged(pair,true,256).Message!="Движение")
            throw new Exception("3D contact event canonical identity or 2D isolation");
        Reject(()=>contactEventInstance3D.ContactChanged3D(pair,true,1),"GRAPH_BUDGET");
        Reject(()=>GraphCompiler.Compile(contacts3D,sceneObjects3D:solidContacts,physicalBodies3D:dynamicContacts),"GRAPH_REFERENCE");
        var self3D=enter3D with {Properties=new(enter3D.Properties){["to_3d_id"]=JsonSerializer.SerializeToElement(actorId)}};
        Reject(()=>GraphCompiler.Compile(contacts3D with {Nodes=contacts3D.Nodes.Select(n=>n.Id==enter3D.Id?self3D:n).ToArray()}),"GRAPH_REFERENCE");
        var bad3D=enter3D with {Properties=new(enter3D.Properties){["entity_id"]=JsonSerializer.SerializeToElement(actorId)}};
        Reject(()=>GraphCompiler.Compile(contacts3D with {Nodes=contacts3D.Nodes.Select(n=>n.Id==enter3D.Id?bad3D:n).ToArray()}),"GRAPH_PROPERTY");
        var reversed3D=Node(GraphNodeTypes.ContactEnter3D,("from_3d_id",supportId),("to_3d_id",actorId));
        Reject(()=>GraphCompiler.Compile(contacts3D with {Nodes=contacts3D.Nodes.Append(reversed3D).ToArray(),
            Events=contacts3D.Events.Append(Entry(reversed3D)).ToArray(),Connections=contacts3D.Connections.Append(Connect(reversed3D,"out",end)).ToArray()}),"GRAPH_EVENT");

        var sensorEnter3D=Node(GraphNodeTypes.SensorEnter3D,("from_3d_id",actorId),("to_3d_id",supportId));
        var sensorExit3D=Node(GraphNodeTypes.SensorExit3D,("from_3d_id",supportId),("to_3d_id",actorId));
        var all3D=contacts3D with{Nodes=contacts3D.Nodes.Concat(new[]{sensorEnter3D,sensorExit3D}).ToArray(),
            Events=contacts3D.Events.Concat(new[]{Entry(sensorEnter3D),Entry(sensorExit3D)}).ToArray(),
            Connections=contacts3D.Connections.Concat(new[]{Connect(sensorEnter3D,"out",movingMessage),Connect(sensorExit3D,"out",idleMessage)}).ToArray()};
        var all3DCompiled=GraphCompiler.Compile(GraphJson.Parse(GraphJson.Serialize(all3D)),sceneEntities:solidContacts,
            dynamicBodies:dynamicContacts,solidBodies:solidContacts,sceneObjects3D:solidContacts,physicalBodies3D:solidContacts);
        var sensor3D=GraphContactPair.Create3D(actorId,supportId,true);
        var sensorInstance3D=all3DCompiled.Instantiate();sensorInstance3D.Start();
        if(!all3DCompiled.ContactPairs3D.SequenceEqual([pair,sensor3D])||!all3DCompiled.ContactPairs.SequenceEqual([pair])||
            !sensorInstance3D.HasContactEvent3D(new(supportId,actorId){Sensor=true},true)||
            sensorInstance3D.ContactChanged3D(new(supportId,actorId){Sensor=true},true,256).Message!="Движение"||
            sensorInstance3D.ContactChanged3D(sensor3D,false,256).Message!="Покой"||
            sensorInstance3D.ContactChanged3D(pair,true,256).Message!="Покой"||
            sensorInstance3D.ContactChanged(sensor3D,true,256).Trace.Length!=0)
            throw new Exception("3D sensor event symmetry or solid/2D isolation");
        Reject(()=>sensorInstance3D.ContactChanged3D(sensor3D,true,1),"GRAPH_BUDGET");
        var duplicate3D=Node(GraphNodeTypes.SensorEnter3D,("from_3d_id",supportId),("to_3d_id",actorId));
        Reject(()=>GraphCompiler.Compile(all3D with{Nodes=all3D.Nodes.Append(duplicate3D).ToArray(),
            Events=all3D.Events.Append(Entry(duplicate3D)).ToArray(),Connections=all3D.Connections.Append(Connect(duplicate3D,"out",end)).ToArray()}),"GRAPH_EVENT");
        Reject(()=>GraphCompiler.Compile(all3D,sceneObjects3D:solidContacts,physicalBodies3D:dynamicContacts),"GRAPH_REFERENCE");

        var sensorId = Guid.NewGuid();
        var sensorEnter = Node(GraphNodeTypes.SensorEnter, ("entity_id", sensorId), ("other_entity_id", actorId));
        var sensorExit = Node(GraphNodeTypes.SensorExit, ("entity_id", sensorId), ("other_entity_id", actorId));
        var sensors = contacts with { Nodes = [start, sensorEnter, sensorExit, movingMessage, idleMessage, end],
            Events = [Entry(start), Entry(sensorEnter), Entry(sensorExit)],
            Connections = [Connect(start, "out", end), Connect(sensorEnter, "out", movingMessage), Connect(movingMessage, "out", end),
                Connect(sensorExit, "out", idleMessage), Connect(idleMessage, "out", end)] };
        var sensorIds = new HashSet<Guid> { sensorId };
        var allSensorEntities = new HashSet<Guid> { sensorId, actorId, supportId };
        var compiledSensors = GraphCompiler.Compile(GraphJson.Parse(GraphJson.Serialize(sensors)), sceneTriggers: sensorIds,
            sceneEntities: allSensorEntities, dynamicBodies: dynamicContacts, solidBodies: solidContacts);
        var sensorPair = GraphContactPair.Create(sensorId, actorId, true);
        if (!compiledSensors.ContactPairs.SequenceEqual([sensorPair])) throw new Exception("Directed sensor pair");
        var sensorInstance = compiledSensors.Instantiate();
        sensorInstance.Start();
        if (sensorInstance.ContactChanged(sensorPair, true, 256).Message != "Движение" ||
            sensorInstance.ContactChanged(sensorPair, false, 256).Message != "Покой" ||
            sensorInstance.ContactChanged(GraphContactPair.Create(actorId, sensorId, true), true, 256).Trace.Length != 0 ||
            sensorInstance.ContactChanged(GraphContactPair.Create(actorId, sensorId), true, 256).Trace.Length != 0)
            throw new Exception("Sensor dispatch direction or isolation from solid contacts");
        Reject(() => sensorInstance.ContactChanged(sensorPair, true, 1), "GRAPH_BUDGET");
        Reject(() => GraphCompiler.Compile(sensors, sceneTriggers: new HashSet<Guid>(), dynamicBodies: dynamicContacts,
            solidBodies: solidContacts), "GRAPH_REFERENCE");
        Reject(() => GraphCompiler.Compile(sensors, sceneTriggers: sensorIds, dynamicBodies: new HashSet<Guid>(),
            solidBodies: solidContacts), "GRAPH_REFERENCE");
        var duplicateSensor = Node(GraphNodeTypes.SensorEnter, ("entity_id", sensorId), ("other_entity_id", actorId));
        Reject(() => GraphCompiler.Compile(sensors with { Nodes = sensors.Nodes.Append(duplicateSensor).ToArray(),
            Events = sensors.Events.Append(Entry(duplicateSensor)).ToArray(), Connections = sensors.Connections.Append(Connect(duplicateSensor, "out", end)).ToArray() }), "GRAPH_EVENT");

        var speedChange = Node(GraphNodeTypes.PlayerSpeed, ("percent", 200));
        var readSpeed = Node(GraphNodeTypes.ReadGameInt, ("variable_id", variable), ("source", "speed_percent"));
        var readMoving = Node(GraphNodeTypes.ReadGameInt, ("variable_id", variable), ("source", "player_moving"));
        var speedGraph = graph with { Nodes = [start, speedChange, readSpeed, moveStart, readMoving, end],
            Events = [Entry(start), Entry(moveStart)], Connections = [Connect(start, "out", speedChange),
                Connect(speedChange, "out", readSpeed), Connect(readSpeed, "out", end),
                Connect(moveStart, "out", readMoving), Connect(readMoving, "out", end)] };
        var speedProgram = GraphCompiler.Compile(speedGraph).Instantiate();
        var speedResult = speedProgram.Start(new GraphGameSnapshot(100, 0, 0, 100, false));
        if (speedResult.Commands.Single() is not { Kind: GraphGameCommandKind.PlayerSpeed, Value: 200 } ||
            speedProgram.ReadInt(variable) != 100)
            throw new Exception("Deferred player speed and event snapshot");
        speedProgram.MovementChanged(true, 256, new GraphGameSnapshot(100, 0, 0, 200, true));
        if (speedProgram.ReadInt(variable) != 1) throw new Exception("Real movement snapshot");
        Reject(() => GraphCompiler.Compile(speedGraph with { Nodes = speedGraph.Nodes.Select(n => n.Id != speedChange.Id ? n :
            n with { Properties = new() { ["percent"] = JsonSerializer.SerializeToElement(401) } }).ToArray() }), "GRAPH_TYPE");

        // A successful graph event emits a typed impulse, never touches solver state itself.
        var bodyId = Guid.NewGuid();
        var impulse = Node(GraphNodeTypes.ApplyImpulse2D, ("entity_id", bodyId), ("x_tenths", 10), ("y_tenths", -20));
        var impulseGraph = graph with { Nodes = [start, impulse, end], Events = [Entry(start)],
            Connections = [Connect(start, "out", impulse), Connect(impulse, "out", end)] };
        var bodySet = new HashSet<Guid> { bodyId };
        var impulseProgram = GraphCompiler.Compile(GraphJson.Parse(GraphJson.Serialize(impulseGraph)),
            sceneEntities: bodySet, dynamicBodies: bodySet);
        if (impulseProgram.Instantiate().Start().Commands.Single() is not
            { Kind: GraphGameCommandKind.ApplyImpulse2D, Value: 10, SecondaryValue: -20, EntityId: Guid actualBody } ||
            actualBody != bodyId) throw new Exception("Typed impulse command");
        Reject(() => GraphCompiler.Compile(impulseGraph, sceneEntities: bodySet, dynamicBodies: new HashSet<Guid>()), "GRAPH_REFERENCE");
        Reject(() => GraphCompiler.Compile(impulseGraph, sceneEntities: new HashSet<Guid>(), dynamicBodies: bodySet), "GRAPH_REFERENCE");
        foreach (var (x, y) in new[] { (0, 0), (1001, 0), (1, -1001), (int.MinValue, 1) })
        {
            var invalid = impulse with { Properties = new() {
                ["entity_id"] = JsonSerializer.SerializeToElement(bodyId),
                ["x_tenths"] = JsonSerializer.SerializeToElement(x),
                ["y_tenths"] = JsonSerializer.SerializeToElement(y) } };
            Reject(() => GraphCompiler.Compile(impulseGraph with { Nodes = [start, invalid, end] }), "GRAPH_TYPE");
        }
        Reject(() => impulseProgram.Instantiate(maxSteps: 2).Start(), "GRAPH_BUDGET");

        // Angular commands are typed and reject locked/missing bodies, zero impulses and out-of-range values.
        foreach (var (type,kind,units) in new[] {
            (GraphNodeTypes.SetAngularVelocity2D,GraphGameCommandKind.SetAngularVelocity2D,0),
            (GraphNodeTypes.ApplyAngularImpulse2D,GraphGameCommandKind.ApplyAngularImpulse2D,-10) })
        {
            var angular=Node(type,("entity_id",bodyId),("angular_units",units));
            var angularGraph=impulseGraph with { Nodes=[start,angular,end],
                Connections=[Connect(start,"out",angular),Connect(angular,"out",end)] };
            var program=GraphCompiler.Compile(GraphJson.Parse(GraphJson.Serialize(angularGraph)),dynamicBodies:bodySet,angularBodies:bodySet);
            if(program.Instantiate().Start().Commands.Single() is not { EntityId: Guid target } command ||
                target!=bodyId || command.Kind!=kind || command.Value!=units)
                throw new Exception("Typed angular command");
            Reject(()=>GraphCompiler.Compile(angularGraph,dynamicBodies:bodySet,angularBodies:new HashSet<Guid>()),"GRAPH_REFERENCE");
            var invalid=angular with { Properties=new(angular.Properties) { ["angular_units"]=JsonSerializer.SerializeToElement(1001) } };
            Reject(()=>GraphCompiler.Compile(angularGraph with { Nodes=[start,invalid,end] }),"GRAPH_TYPE");
        }

        // Set velocity permits a deliberate stop and remains a typed, deferred event command.
        var stopBody = Node(GraphNodeTypes.SetVelocity2D, ("entity_id", bodyId), ("x_tenths", 0), ("y_tenths", 0));
        var velocityGraph = impulseGraph with { Nodes = [start, stopBody, end],
            Connections = [Connect(start,"out",stopBody), Connect(stopBody,"out",end)] };
        var velocityProgram = GraphCompiler.Compile(GraphJson.Parse(GraphJson.Serialize(velocityGraph)),
            sceneEntities:bodySet,dynamicBodies:bodySet);
        if (velocityProgram.Instantiate().Start().Commands.Single() is not
            { Kind: GraphGameCommandKind.SetVelocity2D, Value: 0, SecondaryValue: 0, EntityId: Guid stopped } ||
            stopped != bodyId) throw new Exception("Typed stop command");
        Reject(() => velocityProgram.Instantiate(maxSteps:2).Start(),"GRAPH_BUDGET");
        Reject(() => GraphCompiler.Compile(velocityGraph,dynamicBodies:new HashSet<Guid>()),"GRAPH_REFERENCE");
        foreach(var (x,y) in new[]{(1001,0),(0,-1001),(int.MinValue,0)})
        {
            var invalid=stopBody with { Properties=new() {
                ["entity_id"]=JsonSerializer.SerializeToElement(bodyId),
                ["x_tenths"]=JsonSerializer.SerializeToElement(x),
                ["y_tenths"]=JsonSerializer.SerializeToElement(y) } };
            Reject(()=>GraphCompiler.Compile(velocityGraph with { Nodes=[start,invalid,end] }),"GRAPH_TYPE");
        }


        // Position and rotation are bounded, typed absolute values and have a dedicated target allowlist.
        var position = Node(GraphNodeTypes.SetPosition2D, ("entity_id", bodyId), ("x", -123), ("y", 456));
        var rotation = Node(GraphNodeTypes.SetRotation2D, ("entity_id", bodyId), ("degrees", -90));
        var transformGraph = impulseGraph with { Nodes = [start, position, rotation, end],
            Connections = [Connect(start,"out",position), Connect(position,"out",rotation), Connect(rotation,"out",end)] };
        var transformProgram = GraphCompiler.Compile(GraphJson.Parse(GraphJson.Serialize(transformGraph)),
            sceneEntities: bodySet, transformTargets: bodySet);
        var transforms = transformProgram.Instantiate().Start().Commands;
        if (transforms.Length != 2 || transforms[0] is not { Kind: GraphGameCommandKind.SetPosition2D, Value: -123, SecondaryValue: 456 } ||
            transforms[1] is not { Kind: GraphGameCommandKind.SetRotation2D, Value: -90 } || transforms.Any(c => c.EntityId != bodyId))
            throw new Exception("Typed absolute transform commands");
        Reject(() => GraphCompiler.Compile(transformGraph, transformTargets: new HashSet<Guid>()), "GRAPH_REFERENCE");
        var badPosition = position with { Properties = new(position.Properties) { ["x"] = JsonSerializer.SerializeToElement(10001) } };
        Reject(() => GraphCompiler.Compile(transformGraph with { Nodes = [start,badPosition,rotation,end] }), "GRAPH_TYPE");
        var badRotation = rotation with { Properties = new(rotation.Properties) { ["degrees"] = JsonSerializer.SerializeToElement(-361) } };
        Reject(() => GraphCompiler.Compile(transformGraph with { Nodes = [start,position,badRotation,end] }), "GRAPH_TYPE");
        Reject(() => transformProgram.Instantiate(maxSteps:2).Start(), "GRAPH_BUDGET");

        var relativePosition = Node(GraphNodeTypes.Translate2D, ("entity_id", bodyId), ("x", 5), ("y", -3));
        var relativeRotation = Node(GraphNodeTypes.Rotate2D, ("entity_id", bodyId), ("degrees", 15));
        var relativeGraph = transformGraph with { Nodes=[start,relativePosition,relativeRotation,end],
            Connections=[Connect(start,"out",relativePosition),Connect(relativePosition,"out",relativeRotation),Connect(relativeRotation,"out",end)] };
        var relativeCommands = GraphCompiler.Compile(GraphJson.Parse(GraphJson.Serialize(relativeGraph)),transformTargets:bodySet).Instantiate().Start().Commands;
        if(relativeCommands.Length!=2 || relativeCommands[0] is not { Kind:GraphGameCommandKind.Translate2D,Value:5,SecondaryValue:-3 } ||
            relativeCommands[1] is not { Kind:GraphGameCommandKind.Rotate2D,Value:15 })
            throw new Exception("Typed relative transform commands");
        var badTranslate=relativePosition with { Properties=new(relativePosition.Properties) { ["x"]=JsonSerializer.SerializeToElement(10001) } };
        Reject(()=>GraphCompiler.Compile(relativeGraph with { Nodes=[start,badTranslate,relativeRotation,end] }),"GRAPH_TYPE");
        var zeroRotate=relativeRotation with { Properties=new(relativeRotation.Properties) { ["degrees"]=JsonSerializer.SerializeToElement(0) } };
        Reject(()=>GraphCompiler.Compile(relativeGraph with { Nodes=[start,relativePosition,zeroRotate,end] }),"GRAPH_TYPE");
        if(GraphNodeTypes.ValidTranslation2D(0,0)||GraphNodeTypes.ValidRotationDelta2D(3601)) throw new Exception("Invalid relative range");

        var scale = Node(GraphNodeTypes.SetScale2D, ("entity_id",bodyId), ("x",125), ("y",175));
        var scaleGraph=transformGraph with { Nodes=[start,scale,end],Connections=[Connect(start,"out",scale),Connect(scale,"out",end)] };
        if(GraphCompiler.Compile(GraphJson.Parse(GraphJson.Serialize(scaleGraph)),transformTargets:bodySet).Instantiate().Start().Commands.Single() is not
            { Kind:GraphGameCommandKind.SetScale2D, Value:125, SecondaryValue:175, EntityId:var scaleTarget } || scaleTarget!=bodyId)
            throw new Exception("Typed absolute scale command");
        foreach(var (x,y) in new[]{(0,100),(100,-1),(1001,100),(100,int.MaxValue)})
        {
            var invalid=scale with { Properties=new(scale.Properties) { ["x"]=JsonSerializer.SerializeToElement(x), ["y"]=JsonSerializer.SerializeToElement(y) } };
            Reject(()=>GraphCompiler.Compile(scaleGraph with { Nodes=[start,invalid,end] }),"GRAPH_TYPE");
        }
        Reject(()=>GraphCompiler.Compile(scaleGraph,transformTargets:new HashSet<Guid>()),"GRAPH_REFERENCE");

        // Independent source slots read the current dispatch transaction, not just initial variable values.
        Guid otherAxis=Guid.NewGuid();
        var writeX=Node(GraphNodeTypes.SetInt,("variable_id",variable),("value",int.MaxValue));
        var writeY=Node(GraphNodeTypes.SetInt,("variable_id",otherAxis),("value",int.MinValue));
        var zeroX=Node(GraphNodeTypes.SetInt,("variable_id",variable),("value",0));
        var zeroY=Node(GraphNodeTypes.SetInt,("variable_id",otherAxis),("value",0));
        var variablePosition=Node(GraphNodeTypes.SetPosition2D,("entity_id",bodyId),("operand_variable_id",variable),("secondary_operand_variable_id",otherAxis));
        var variableAngle=Node(GraphNodeTypes.SetRotation2D,("entity_id",bodyId),("operand_variable_id",variable));
        var variableScale=Node(GraphNodeTypes.SetScale2D,("entity_id",bodyId),("x",130),("secondary_operand_variable_id",otherAxis));
        var variableTranslate=Node(GraphNodeTypes.Translate2D,("entity_id",bodyId),("operand_variable_id",variable),("secondary_operand_variable_id",otherAxis));
        var variableRotate=Node(GraphNodeTypes.Rotate2D,("entity_id",bodyId),("operand_variable_id",variable));
        GraphDocument ChainedTransforms(params GraphNode[] chain)
        {
            GraphNode[] nodes=[start,..chain,end];
            return impulseGraph with { Variables=[..graph.Variables,new GraphVariable { Id=otherAxis,Name="Other axis",DataType="Int32",DefaultValue=JsonSerializer.SerializeToElement(2) }],
                Nodes=nodes,Connections=nodes.Zip(nodes.Skip(1),(from,to)=>Connect(from,"out",to)).ToArray() };
        }
        var variableTransforms=ChainedTransforms(writeX,writeY,variablePosition,variableAngle,variableScale,variableTranslate,variableRotate,zeroX,zeroY,
            variableTranslate with { Id=Guid.NewGuid() },variableRotate with { Id=Guid.NewGuid() });
        var variableCommands=GraphCompiler.Compile(GraphJson.Parse(GraphJson.Serialize(variableTransforms)),transformTargets:bodySet).Instantiate().Start().Commands;
        if(variableCommands.Length!=5 ||
           variableCommands[0] is not { Kind:GraphGameCommandKind.SetPosition2D,Value:10000,SecondaryValue:-10000 } ||
           variableCommands[1] is not { Kind:GraphGameCommandKind.SetRotation2D,Value:360 } ||
           variableCommands[2] is not { Kind:GraphGameCommandKind.SetScale2D,Value:130,SecondaryValue:1 } ||
           variableCommands[3] is not { Kind:GraphGameCommandKind.Translate2D,Value:10000,SecondaryValue:-10000 } ||
           variableCommands[4] is not { Kind:GraphGameCommandKind.Rotate2D,Value:3600 } ||
           variableCommands.Any(c=>c.EntityId!=bodyId))
            throw new Exception("Variable transform clamp, zero relative step, independent axes or transaction");
        foreach(string key in new[]{"operand_variable_id","secondary_operand_variable_id"})
        {
            var unknownTransform=variablePosition with { Properties=new(variablePosition.Properties) { [key]=JsonSerializer.SerializeToElement(Guid.NewGuid()) } };
            Reject(()=>GraphCompiler.Compile(ChainedTransforms(unknownTransform),transformTargets:bodySet),"GRAPH_REFERENCE");
        }
        var duplicateSource=variablePosition with { Properties=new(variablePosition.Properties) { ["x"]=JsonSerializer.SerializeToElement(50) } };
        Reject(()=>GraphCompiler.Compile(ChainedTransforms(duplicateSource)),"GRAPH_PROPERTY");
        var invalidMixed=variableScale with { Properties=new(variableScale.Properties) { ["x"]=JsonSerializer.SerializeToElement(0) } };
        Reject(()=>GraphCompiler.Compile(ChainedTransforms(invalidMixed)),"GRAPH_TYPE");
        var invalidSingle=variableAngle with { Properties=new(variableAngle.Properties) { ["secondary_operand_variable_id"]=JsonSerializer.SerializeToElement(otherAxis) } };
        Reject(()=>GraphCompiler.Compile(ChainedTransforms(invalidSingle)),"GRAPH_PROPERTY");

        // A live pose read can feed another node in the same graph transaction.
        foreach(var (field,expected) in new[]{("position_x",12),("position_y",-13),("rotation_degrees",-91),("scale_x_percent",125),("scale_y_percent",175)})
        {
            var readPose=Node(GraphNodeTypes.ReadTransform2D,("entity_id",bodyId),("variable_id",variable),("source",field));
            var poseGraph=ChainedTransforms(readPose,Node(GraphNodeTypes.SetPosition2D,("entity_id",bodyId),("operand_variable_id",variable),("y",20)));
            var program=GraphCompiler.Compile(GraphJson.Parse(GraphJson.Serialize(poseGraph)),sceneEntities:bodySet,transformTargets:bodySet);
            var poseReader=new TransformReader(true,new(11.5,-12.5,-90.5,1.25,1.75));
            var context=new GraphGameSnapshot(100,0,0){TransformReader=poseReader};
            var poseInstance=program.Instantiate();
            if(poseInstance.Start(context).Commands.Single() is not { Kind:GraphGameCommandKind.SetPosition2D,Value:var readValue,SecondaryValue:20 } ||
               readValue!=expected || poseInstance.ReadInt(variable)!=expected || poseReader.Last!=bodyId)
                throw new Exception("Typed pose field rounding or graph data flow");
            Reject(()=>program.Instantiate().Start(),"GRAPH_TRANSFORM");
            Reject(()=>program.Instantiate().Start(context with { TransformReader=new TransformReader(false,default) }),"GRAPH_TRANSFORM");
            Reject(()=>GraphCompiler.Compile(poseGraph,sceneEntities:new HashSet<Guid>()),"GRAPH_REFERENCE");
        }
        var invalidPoseField=Node(GraphNodeTypes.ReadTransform2D,("entity_id",bodyId),("variable_id",variable),("source","component_path"));
        Reject(()=>GraphCompiler.Compile(ChainedTransforms(invalidPoseField)),"GRAPH_TYPE");
        var unknownPoseVariable=Node(GraphNodeTypes.ReadTransform2D,("entity_id",bodyId),("variable_id",Guid.NewGuid()),("source","position_x"));
        Reject(()=>GraphCompiler.Compile(ChainedTransforms(unknownPoseVariable)),"GRAPH_REFERENCE");
        var readBadPose=Node(GraphNodeTypes.ReadTransform2D,("entity_id",bodyId),("variable_id",variable),("source","position_x"));
        var abortPose=GraphCompiler.Compile(ChainedTransforms(writeX,readBadPose)).Instantiate();
        int beforePose=abortPose.ReadInt(variable);
        Reject(()=>abortPose.Start(new GraphGameSnapshot(100,0,0){TransformReader=new TransformReader(true,new(double.NaN,0,0,1,1))}),"GRAPH_TRANSFORM");
        if(abortPose.ReadInt(variable)!=beforePose) throw new Exception("Failed pose query committed a partial variable write");
        Reject(()=>GraphCompiler.Compile(ChainedTransforms(readBadPose)).Instantiate().Start(new GraphGameSnapshot(100,0,0)
            { TransformReader=new TransformReader(true,new(double.MaxValue,0,0,1,1)) }),"GRAPH_TRANSFORM");

        // A committed cursor field can drive another command in the same graph transaction.
        var animSample=new GraphAnimationSample(clipId,2,4,5,7,62,true,false);
        var animContext=new GraphGameSnapshot(100,0,0){AnimationReader=new AnimationStateReader(bodyId,animSample)};
        foreach(var (field,expected) in new[]{("frame",2),("frame_count",4),("sequence",5),
            ("sequence_length",7),("progress_percent",62),("paused",1),("finished",0)})
        {
            var animationReadNode=Node(GraphNodeTypes.ReadAnimationState,("entity_id",bodyId),("variable_id",variable),("source",field));
            var stateGraph=ChainedTransforms(animationReadNode,Node(GraphNodeTypes.SetPosition2D,("entity_id",bodyId),("operand_variable_id",variable),("y",20)));
            var program=GraphCompiler.Compile(GraphJson.Parse(GraphJson.Serialize(stateGraph)),sceneEntities:bodySet,
                transformTargets:bodySet,sceneAnimations:bodySet);
            var animationStateInstance=program.Instantiate();
            if(animationStateInstance.Start(animContext).Commands.Single().Value!=expected||animationStateInstance.ReadInt(variable)!=expected)
                throw new Exception("Animation sample data flow");
            Reject(()=>program.Instantiate().Start(),"GRAPH_ANIMATION");
            Reject(()=>program.Instantiate().Start(animContext with {AnimationReader=new AnimationReader(bodyId,clipId)}),"GRAPH_ANIMATION");
            Reject(()=>program.Instantiate().Start(animContext with {AnimationReader=new AnimationStateReader(bodyId,animSample,false)}),"GRAPH_ANIMATION");
            Reject(()=>GraphCompiler.Compile(stateGraph,sceneAnimations:new HashSet<Guid>()),"GRAPH_REFERENCE");
        }
        var stateRead=Node(GraphNodeTypes.ReadAnimationState,("entity_id",bodyId),("variable_id",variable),("source","frame"));
        Reject(()=>GraphCompiler.Compile(ChainedTransforms(stateRead with {Properties=new(stateRead.Properties){["source"]=JsonSerializer.SerializeToElement("arbitrary")}})),"GRAPH_TYPE");
        Reject(()=>GraphCompiler.Compile(ChainedTransforms(stateRead with {Properties=new(stateRead.Properties){["variable_id"]=JsonSerializer.SerializeToElement(Guid.NewGuid())}})),"GRAPH_REFERENCE");
        var abortAnimation=GraphCompiler.Compile(ChainedTransforms(writeX,stateRead)).Instantiate();
        int beforeAnimation=abortAnimation.ReadInt(variable);
        Reject(()=>abortAnimation.Start(animContext with {AnimationReader=new AnimationStateReader(bodyId,animSample with {SequenceNumber=8})}),"GRAPH_ANIMATION");
        if(abortAnimation.ReadInt(variable)!=beforeAnimation) throw new Exception("Failed animation state read committed partial write");
        if(!(animSample with {ProgressPercent=100,Finished=true}).TryReadInt("finished",out int doneValue)||doneValue!=1)
            throw new Exception("Finished animation sample");

        // A variable can drive alpha after previous nodes in the current transaction; constants are strict.
        var opacity = Node(GraphNodeTypes.SetOpacity, ("entity_id", bodyId), ("percent", 35));
        var opacityGraph = impulseGraph with { Nodes = [start, opacity, end],
            Connections = [Connect(start, "out", opacity), Connect(opacity, "out", end)] };
        if (GraphCompiler.Compile(opacityGraph, sceneEntities: bodySet).Instantiate().Start().Commands.Single() is not
            { Kind: GraphGameCommandKind.SetOpacity, EntityId: var opacityTarget, Value: 35 } || opacityTarget != bodyId)
            throw new Exception("Typed opacity command");
        Reject(() => GraphCompiler.Compile(opacityGraph, sceneEntities: new HashSet<Guid>()), "GRAPH_REFERENCE");
        var badAlpha = Node(GraphNodeTypes.SetOpacity, ("entity_id", bodyId), ("percent", 101)) with { Id = opacity.Id };
        Reject(() => GraphCompiler.Compile(opacityGraph with { Nodes = [start, badAlpha, end] }), "GRAPH_TYPE");
        foreach (var (value, expected) in new[] { (-10, 0), (42, 42), (int.MaxValue, 100) })
        {
            var setAlpha = Node(GraphNodeTypes.SetInt, ("variable_id", variable), ("value", value));
            var variableAlpha = Node(GraphNodeTypes.SetOpacity, ("entity_id", bodyId), ("operand_variable_id", variable));
            var variableGraph = graph with { Nodes = [start, setAlpha, variableAlpha, end], Events = [Entry(start)],
                Connections = [Connect(start, "out", setAlpha), Connect(setAlpha, "out", variableAlpha), Connect(variableAlpha, "out", end)] };
            var program = GraphCompiler.Compile(GraphJson.Parse(GraphJson.Serialize(variableGraph)), sceneEntities: bodySet);
            if (program.Instantiate().Start().Commands.Single() is not { Kind: GraphGameCommandKind.SetOpacity, Value: var alpha } || alpha != expected)
                throw new Exception("Opacity variable clamp or current transaction");
            Reject(() => program.Instantiate(maxSteps: 3).Start(), "GRAPH_BUDGET");
        }

        // A reflection is a typed visual command with a strict authored mode and bounded variables.
        foreach (var (value, expected) in new[] { (-1, 0), (0, 0), (1, 1), (2, 2), (3, 3), (int.MaxValue, 3) })
        {
            var setMirror = Node(GraphNodeTypes.SetInt, ("variable_id", variable), ("value", value));
            var mirror = Node(GraphNodeTypes.SetMirror, ("entity_id", bodyId), ("operand_variable_id", variable));
            var variableGraph = graph with { Nodes = [start, setMirror, mirror, end], Events = [Entry(start)],
                Connections = [Connect(start, "out", setMirror), Connect(setMirror, "out", mirror), Connect(mirror, "out", end)] };
            var program = GraphCompiler.Compile(GraphJson.Parse(GraphJson.Serialize(variableGraph)), sceneEntities: bodySet);
            if (program.Instantiate().Start().Commands.Single() is not
                { Kind: GraphGameCommandKind.SetMirror, EntityId: var target, Value: var mode } || target != bodyId || mode != expected)
                throw new Exception("Reflection graph clamp or transaction");
            Reject(() => program.Instantiate(maxSteps: 3).Start(), "GRAPH_BUDGET");
        }
        var mirrorConstant = Node(GraphNodeTypes.SetMirror, ("entity_id", bodyId), ("mode", 3));
        var mirrorGraph = graph with { Nodes = [start, mirrorConstant, end], Events = [Entry(start)],
            Connections = [Connect(start, "out", mirrorConstant), Connect(mirrorConstant, "out", end)] };
        if (GraphCompiler.Compile(mirrorGraph, sceneEntities: bodySet).Instantiate().Start().Commands.Single().Value != 3)
            throw new Exception("Reflection constant");
        Reject(() => GraphCompiler.Compile(mirrorGraph, sceneEntities: new HashSet<Guid>()), "GRAPH_REFERENCE");
        var badMirror = Node(GraphNodeTypes.SetMirror, ("entity_id", bodyId), ("mode", 4)) with { Id = mirrorConstant.Id };
        Reject(() => GraphCompiler.Compile(mirrorGraph with { Nodes = [start, badMirror, end] }), "GRAPH_TYPE");
        var extraMirror = Node(GraphNodeTypes.SetMirror, ("entity_id", bodyId), ("mode", 1), ("operand_variable_id", variable)) with { Id = mirrorConstant.Id };
        Reject(() => GraphCompiler.Compile(mirrorGraph with { Nodes = [start, extraMirror, end] }), "GRAPH_PROPERTY");

        // A material tint is a packed RGB integer; clamping applies only to variables.
        foreach (var (value, expected) in new[] { (int.MinValue, 0), (0, 0), (0x1234AB, 0x1234AB), (int.MaxValue, 0xFFFFFF) })
        {
            var setTint = Node(GraphNodeTypes.SetInt, ("variable_id", variable), ("value", value));
            var tint = Node(GraphNodeTypes.SetTint, ("entity_id", bodyId), ("operand_variable_id", variable));
            var tintGraph = graph with { Nodes = [start, setTint, tint, end], Events = [Entry(start)],
                Connections = [Connect(start, "out", setTint), Connect(setTint, "out", tint), Connect(tint, "out", end)] };
            var program = GraphCompiler.Compile(GraphJson.Parse(GraphJson.Serialize(tintGraph)), sceneEntities: bodySet);
            if (program.Instantiate().Start().Commands.Single() is not
                { Kind: GraphGameCommandKind.SetTint, EntityId: var tintTarget, Value: var rgb } ||
                tintTarget != bodyId || rgb != expected)
                throw new Exception("Tint variable clamp or current transaction");
            Reject(() => program.Instantiate(maxSteps: 3).Start(), "GRAPH_BUDGET");
        }
        var tintConstant = Node(GraphNodeTypes.SetTint, ("entity_id", bodyId), ("rgb", 0xFFBD40));
        var constantTint = graph with { Nodes = [start, tintConstant, end], Events = [Entry(start)],
            Connections = [Connect(start, "out", tintConstant), Connect(tintConstant, "out", end)] };
        if (GraphCompiler.Compile(constantTint, sceneEntities: bodySet).Instantiate().Start().Commands.Single().Value != 0xFFBD40)
            throw new Exception("Tint constant");
        Reject(() => GraphCompiler.Compile(constantTint, sceneEntities: new HashSet<Guid>()), "GRAPH_REFERENCE");
        foreach (int bad in new[] {-1, 0x1000000})
        {
            var badTint = Node(GraphNodeTypes.SetTint, ("entity_id", bodyId), ("rgb", bad)) with { Id = tintConstant.Id };
            Reject(() => GraphCompiler.Compile(constantTint with { Nodes = [start, badTint, end] }), "GRAPH_TYPE");
        }
        var extraTint = Node(GraphNodeTypes.SetTint, ("entity_id", bodyId), ("rgb", 1), ("operand_variable_id", variable)) with { Id = tintConstant.Id };
        Reject(() => GraphCompiler.Compile(constantTint with { Nodes = [start, extraTint, end] }), "GRAPH_PROPERTY");

        // A 3D color command uses only the explicit 3D scene namespace and the current transaction.
        var color3D = Node(GraphNodeTypes.SetColor3D, ("object_3d_id", bodyId), ("rgb", 0x564738));
        var color3DGraph = graph with { Nodes=[start,color3D,end], Events=[Entry(start)],
            Connections=[Connect(start,"out",color3D),Connect(color3D,"out",end)] };
        if(GraphCompiler.Compile(color3DGraph,sceneEntities:new HashSet<Guid>(),sceneObjects3D:bodySet)
            .Instantiate().Start().Commands.Single() is not {Kind:GraphGameCommandKind.SetColor3D,EntityId:var objectId,Value:0x564738} || objectId!=bodyId)
            throw new Exception("3D color constant");
        Reject(()=>GraphCompiler.Compile(color3DGraph,sceneEntities:bodySet,sceneObjects3D:new HashSet<Guid>()),"GRAPH_REFERENCE");
        foreach(int bad in new[]{-1,0x1000000})
        {
            var badColor=Node(GraphNodeTypes.SetColor3D,("object_3d_id",bodyId),("rgb",bad)) with {Id=color3D.Id};
            Reject(()=>GraphCompiler.Compile(color3DGraph with {Nodes=[start,badColor,end]}),"GRAPH_TYPE");
        }
        foreach(var (input,expected) in new[]{(-1,0),(0x123456,0x123456),(0x1000000,0xFFFFFF)})
        {
            var setColorVariable=Node(GraphNodeTypes.SetInt,("variable_id",variable),("value",input));
            var fromVariable=Node(GraphNodeTypes.SetColor3D,("object_3d_id",bodyId),("operand_variable_id",variable));
            var program=GraphCompiler.Compile(color3DGraph with {Nodes=[start,setColorVariable,fromVariable,end],
                Connections=[Connect(start,"out",setColorVariable),Connect(setColorVariable,"out",fromVariable),Connect(fromVariable,"out",end)]},sceneObjects3D:bodySet);
            if(program.Instantiate().Start().Commands.Single().Value!=expected)throw new Exception("3D color variable clamp");
            Reject(()=>program.Instantiate(maxSteps:3).Start(),"GRAPH_BUDGET");
        }

        // Visibility is Boolean and uses the distinct 3D UUID namespace; no 2D command is emitted.
        foreach(bool visible in new[]{false,true})
        {
            var spatial=Node(GraphNodeTypes.SetVisible3D,("object_3d_id",bodyId),("visible",visible));
            var spatialGraph=color3DGraph with {Nodes=[start,spatial,end],Connections=[Connect(start,"out",spatial),Connect(spatial,"out",end)]};
            var spatialProgram=GraphCompiler.Compile(GraphJson.Parse(GraphJson.Serialize(spatialGraph)),
                sceneEntities:new HashSet<Guid>(),sceneObjects3D:bodySet);
            if(spatialProgram.Instantiate().Start().Commands.Single()!=new GraphGameCommand(GraphGameCommandKind.SetVisible3D,EntityId:bodyId,Visible:visible))
                throw new Exception("3D visibility typed command");
            Reject(()=>GraphCompiler.Compile(spatialGraph,sceneEntities:bodySet,sceneObjects3D:new HashSet<Guid>()),"GRAPH_REFERENCE");
            Reject(()=>GraphCompiler.Compile(spatialGraph with {Nodes=[start,spatial with {Properties=new(spatial.Properties)
                {["visible"]=JsonSerializer.SerializeToElement(1)}},end]}),"GRAPH_TYPE");
            Reject(()=>spatialProgram.Instantiate(maxSteps:2).Start(),"GRAPH_BUDGET");
        }

        // A 3D motion3D vector has three strict Int32 axes and a distinct dynamic spatial catalogue.
        foreach (var (type,kind,limit) in new[]{
            (GraphNodeTypes.SetVelocity3D,GraphGameCommandKind.SetVelocity3D,1000),
            (GraphNodeTypes.SetAngularVelocity3D,GraphGameCommandKind.SetAngularVelocity3D,250),
            (GraphNodeTypes.ApplyImpulse3D,GraphGameCommandKind.ApplyImpulse3D,100000),
            (GraphNodeTypes.ApplyAngularImpulse3D,GraphGameCommandKind.ApplyAngularImpulse3D,100000)})
        {
            var motion3D=Node(type,("object_3d_id",bodyId),("x_tenths",limit),("y_tenths",-limit),("z_tenths",17));
            var motionGraph=color3DGraph with {Nodes=[start,motion3D,end],Connections=[Connect(start,"out",motion3D),Connect(motion3D,"out",end)]};
            var compiledMotion=GraphCompiler.Compile(GraphJson.Parse(GraphJson.Serialize(motionGraph)),
                sceneEntities:new HashSet<Guid>(),sceneObjects3D:bodySet,dynamicBodies3D:bodySet);
            if(compiledMotion.Instantiate().Start().Commands.Single()!=new GraphGameCommand(kind,limit,EntityId:bodyId,SecondaryValue:-limit,TertiaryValue:17))
                throw new Exception("3D vector command transport");
            Reject(()=>GraphCompiler.Compile(motionGraph,sceneEntities:bodySet,sceneObjects3D:bodySet,dynamicBodies3D:new HashSet<Guid>()),"GRAPH_REFERENCE");
            Reject(()=>GraphCompiler.Compile(motionGraph,sceneEntities:bodySet,sceneObjects3D:new HashSet<Guid>(),dynamicBodies3D:bodySet),"GRAPH_REFERENCE");
            GraphDocument WithAxes(int x,int y,int z)=>motionGraph with {Nodes=[start,
                Node(type,("object_3d_id",bodyId),("x_tenths",x),("y_tenths",y),("z_tenths",z)) with{Id=motion3D.Id},end]};
            foreach(var bad in new[]{WithAxes(limit+1,0,0),WithAxes(0,int.MinValue,0),WithAxes(0,0,-limit-1)})
                Reject(()=>GraphCompiler.Compile(bad),"GRAPH_TYPE");
            if(type is GraphNodeTypes.ApplyImpulse3D or GraphNodeTypes.ApplyAngularImpulse3D)
                Reject(()=>GraphCompiler.Compile(WithAxes(0,0,0)),"GRAPH_TYPE");
            else if(GraphCompiler.Compile(WithAxes(0,0,0)).Instantiate().Start().Commands.Single()!=new GraphGameCommand(kind,EntityId:bodyId))
                throw new Exception("3D stop vector rejected");
            var noninteger=motion3D with {Properties=new(motion3D.Properties){["z_tenths"]=JsonSerializer.SerializeToElement(1.25)}};
            Reject(()=>GraphCompiler.Compile(motionGraph with{Nodes=[start,noninteger,end]}),"GRAPH_TYPE");
            var wrongNamespace=motion3D with {Properties=new(motion3D.Properties)};
            wrongNamespace.Properties.Remove("object_3d_id");
            wrongNamespace.Properties["entity_id"]=JsonSerializer.SerializeToElement(bodyId);
            Reject(()=>GraphCompiler.Compile(motionGraph with {Nodes=[start,wrongNamespace,end]}),"GRAPH_PROPERTY");
            Reject(()=>compiledMotion.Instantiate(maxSteps:2).Start(),"GRAPH_BUDGET");
        }

        // A burst is an allowlisted visual command with independently validated emitter identity.
        var particle = Node(GraphNodeTypes.ParticleBurst, ("entity_id", bodyId), ("count", 24));
        var burstGraph = graph with { Nodes = [start, particle, end], Events = [Entry(start)],
            Connections = [Connect(start, "out", particle), Connect(particle, "out", end)] };
        if (GraphCompiler.Compile(GraphJson.Parse(GraphJson.Serialize(burstGraph)), sceneEntities: bodySet, sceneEmitters: bodySet)
            .Instantiate().Start().Commands.Single() is not { Kind: GraphGameCommandKind.ParticleBurst, Value: 24, EntityId: var burstTarget } || burstTarget != bodyId)
            throw new Exception("Particle burst constant");
        Reject(() => GraphCompiler.Compile(burstGraph, sceneEntities: bodySet, sceneEmitters: new HashSet<Guid>()), "GRAPH_REFERENCE");
        var badBurst = Node(GraphNodeTypes.ParticleBurst, ("entity_id", bodyId), ("count", 129)) with { Id = particle.Id };
        Reject(() => GraphCompiler.Compile(burstGraph with { Nodes = [start, badBurst, end] }), "GRAPH_TYPE");
        foreach (var (amount, expectedBurst) in new[] { (-1, 0), (12, 12), (int.MaxValue, 128) })
        {
            var setBurst = Node(GraphNodeTypes.SetInt, ("variable_id", variable), ("value", amount));
            var variableBurst = Node(GraphNodeTypes.ParticleBurst, ("entity_id", bodyId), ("operand_variable_id", variable));
            var varBurstGraph = graph with { Nodes = [start, setBurst, variableBurst, end], Events = [Entry(start)],
                Connections = [Connect(start, "out", setBurst), Connect(setBurst, "out", variableBurst), Connect(variableBurst, "out", end)] };
            var compiledBurst = GraphCompiler.Compile(varBurstGraph, sceneEntities: bodySet, sceneEmitters: bodySet);
            if (compiledBurst.Instantiate().Start().Commands.Single().Value != expectedBurst)
                throw new Exception("Particle burst variable clamp");
            Reject(() => compiledBurst.Instantiate(maxSteps: 3).Start(), "GRAPH_BUDGET");
        }

        // Scene lighting targets are independently allowlisted; ambient has no entity reference.
        var intensity = Node(GraphNodeTypes.SetLightIntensity, ("entity_id", bodyId), ("percent", 27));
        var ambient = Node(GraphNodeTypes.SetAmbientLight, ("percent", 40));
        var lightGraph = graph with { Nodes = [start, intensity, ambient, end], Events = [Entry(start)],
            Connections = [Connect(start, "out", intensity), Connect(intensity, "out", ambient), Connect(ambient, "out", end)] };
        var lightCommands = GraphCompiler.Compile(GraphJson.Parse(GraphJson.Serialize(lightGraph)),
            sceneEntities: bodySet, sceneLights: bodySet).Instantiate().Start().Commands;
        if (lightCommands.Length != 2 || lightCommands[0] is not
            { Kind: GraphGameCommandKind.SetLightIntensity, EntityId: var lightTarget, Value: 27 } || lightTarget != bodyId ||
            lightCommands[1] is not { Kind: GraphGameCommandKind.SetAmbientLight, EntityId: null, Value: 40 })
            throw new Exception("Lighting graph command values");
        Reject(() => GraphCompiler.Compile(lightGraph, sceneEntities: bodySet, sceneLights: new HashSet<Guid>()), "GRAPH_REFERENCE");
        var invalidAmbient = Node(GraphNodeTypes.SetAmbientLight, ("percent", -1)) with { Id = ambient.Id };
        Reject(() => GraphCompiler.Compile(lightGraph with { Nodes = [start, intensity, invalidAmbient, end] }), "GRAPH_TYPE");
        foreach (var (value, expected) in new[] { (-10, 0), (42, 42), (int.MaxValue, 100) })
        {
            var setLightValue = Node(GraphNodeTypes.SetInt, ("variable_id", variable), ("value", value));
            var variableLight = Node(GraphNodeTypes.SetLightIntensity, ("entity_id", bodyId), ("operand_variable_id", variable));
            var variableAmbient = Node(GraphNodeTypes.SetAmbientLight, ("operand_variable_id", variable));
            var variableGraph = graph with { Nodes = [start, setLightValue, variableLight, variableAmbient, end], Events = [Entry(start)],
                Connections = [Connect(start, "out", setLightValue), Connect(setLightValue, "out", variableLight), Connect(variableLight, "out", variableAmbient), Connect(variableAmbient, "out", end)] };
            var program = GraphCompiler.Compile(variableGraph, sceneEntities: bodySet, sceneLights: bodySet);
            if (program.Instantiate().Start().Commands.Any(command => command.Value != expected))
                throw new Exception("Lighting variable clamp or current transaction");
            Reject(() => program.Instantiate(maxSteps: 3).Start(), "GRAPH_BUDGET");
        }

        // Cone accepts the same strictly scene-local sources, but degrees have their own bounds.
        var cone = Node(GraphNodeTypes.SetLightCone, ("entity_id", bodyId), ("degrees", 90));
        var coneGraph = graph with { Nodes = [start, cone, end], Events = [Entry(start)],
            Connections = [Connect(start, "out", cone), Connect(cone, "out", end)] };
        if (GraphCompiler.Compile(GraphJson.Parse(GraphJson.Serialize(coneGraph)), sceneEntities: bodySet, sceneLights: bodySet)
            .Instantiate().Start().Commands.Single() is not { Kind: GraphGameCommandKind.SetLightCone, EntityId: var coneTarget, Value: 90 } ||
            coneTarget != bodyId) throw new Exception("Light cone constant");
        Reject(() => GraphCompiler.Compile(coneGraph, sceneEntities: bodySet, sceneLights: new HashSet<Guid>()), "GRAPH_REFERENCE");
        foreach (int bad in new[] { int.MinValue, 9, 361, int.MaxValue })
            Reject(() => GraphCompiler.Compile(coneGraph with { Nodes = [start,
                Node(GraphNodeTypes.SetLightCone, ("entity_id", bodyId), ("degrees", bad)) with { Id = cone.Id }, end] }), "GRAPH_TYPE");
        Reject(() => GraphCompiler.Compile(coneGraph with { Nodes = [start,
            Node(GraphNodeTypes.SetLightCone, ("entity_id", bodyId), ("percent", 90)) with { Id = cone.Id }, end] }), "GRAPH_PROPERTY");
        Reject(() => GraphCompiler.Compile(coneGraph with { Nodes = [start,
            Node(GraphNodeTypes.SetLightCone, ("entity_id", bodyId), ("degrees", 90), ("operand_variable_id", variable)) with { Id = cone.Id }, end] }), "GRAPH_PROPERTY");
        foreach(var (value, expected) in new[] { (int.MinValue, 10), (10, 10), (125, 125), (360, 360), (int.MaxValue, 360) })
        {
            var setCone = Node(GraphNodeTypes.SetInt, ("variable_id", variable), ("value", value));
            var variableCone = Node(GraphNodeTypes.SetLightCone, ("entity_id", bodyId), ("operand_variable_id", variable));
            var program = GraphCompiler.Compile(graph with { Nodes = [start, setCone, variableCone, end], Events = [Entry(start)],
                Connections = [Connect(start, "out", setCone), Connect(setCone, "out", variableCone), Connect(variableCone, "out", end)] },
                sceneEntities: bodySet, sceneLights: bodySet);
            if(program.Instantiate().Start().Commands.Single().Value != expected) throw new Exception("Light cone variable clamp");
            Reject(() => program.Instantiate(maxSteps:3).Start(), "GRAPH_BUDGET");
        }


        // All remaining light parameters share strict target, operand and atomic step contracts.
        foreach (var (type, key, kind, low, high, normal) in new[]
        {
            (GraphNodeTypes.SetLightRadius, "radius", GraphGameCommandKind.SetLightRadius, 16, 2000, 174),
            (GraphNodeTypes.SetLightColor, "rgb", GraphGameCommandKind.SetLightColor, 0, 0xFFFFFF, 0x4C8AD2),
            (GraphNodeTypes.SetLightTint, "percent", GraphGameCommandKind.SetLightTint, 0, 100, 37)
        })
        {
            var property = Node(type, ("entity_id", bodyId), (key, normal));
            var propertyGraph = graph with { Nodes = [start, property, end], Events = [Entry(start)],
                Connections = [Connect(start, "out", property), Connect(property, "out", end)] };
            var command = GraphCompiler.Compile(GraphJson.Parse(GraphJson.Serialize(propertyGraph)),
                sceneEntities: bodySet, sceneLights: bodySet).Instantiate().Start().Commands.Single();
            if (command.Kind != kind || command.EntityId != bodyId || command.Value != normal)
                throw new Exception("Light property constant");
            Reject(() => GraphCompiler.Compile(propertyGraph, sceneEntities: bodySet, sceneLights: new HashSet<Guid>()), "GRAPH_REFERENCE");
            foreach (int bad in new[] { int.MinValue, low-1, high+1, int.MaxValue })
                Reject(() => GraphCompiler.Compile(propertyGraph with { Nodes = [start,
                    Node(type, ("entity_id", bodyId), (key, bad)) with { Id = property.Id }, end] }), "GRAPH_TYPE");
            Reject(() => GraphCompiler.Compile(propertyGraph with { Nodes = [start,
                Node(type, ("entity_id", bodyId), ("unknown", normal)) with { Id = property.Id }, end] }), "GRAPH_PROPERTY");
            Reject(() => GraphCompiler.Compile(propertyGraph with { Nodes = [start,
                Node(type, ("entity_id", bodyId), (key, normal), ("operand_variable_id", variable)) with { Id = property.Id }, end] }), "GRAPH_PROPERTY");
            foreach (var (value, expected) in new[] { (int.MinValue, low), (low, low), (normal, normal), (high, high), (int.MaxValue, high) })
            {
                var setLightProperty = Node(GraphNodeTypes.SetInt, ("variable_id", variable), ("value", value));
                var dynamicProperty = Node(type, ("entity_id", bodyId), ("operand_variable_id", variable));
                var program = GraphCompiler.Compile(graph with { Nodes = [start, setLightProperty, dynamicProperty, end], Events = [Entry(start)],
                    Connections = [Connect(start, "out", setLightProperty), Connect(setLightProperty, "out", dynamicProperty), Connect(dynamicProperty, "out", end)] },
                    sceneEntities: bodySet, sceneLights: bodySet);
                var result = program.Instantiate().Start().Commands.Single();
                if (result.Kind != kind || result.EntityId != bodyId || result.Value != expected)
                    throw new Exception("Light property variable clamp");
                Reject(() => program.Instantiate(maxSteps:3).Start(), "GRAPH_BUDGET");
            }
        }

        var session = new GraphSessionState();
        GraphDocument SessionWriter(string key, int value)
        {
            var setValue = Node(GraphNodeTypes.SetInt, ("variable_id", variable), ("value", value));
            var write = Node(GraphNodeTypes.StoreSessionInt, ("variable_id", variable), ("key", key));
            return graph with { GraphId = Guid.NewGuid(), Nodes = [start, setValue, write, end],
                Events = [Entry(start)], Connections = [Connect(start, "out", setValue), Connect(setValue, "out", write), Connect(write, "out", end)] };
        }
        var writer = GraphCompiler.Compile(SessionWriter("Экспедиция.Счёт", 37)).Instantiate(session: session);
        writer.Start();
        if (session.Read("Экспедиция.Счёт") != 37 || session.Read("unset") != 0) throw new Exception("Session store or default");
        var read = Node(GraphNodeTypes.LoadSessionInt, ("variable_id", variable), ("key", "Экспедиция.Счёт"));
        var reader = GraphCompiler.Compile(graph with { GraphId = Guid.NewGuid(), Nodes = [start, read, end],
            Events = [Entry(start)], Connections = [Connect(start, "out", read), Connect(read, "out", end)] });
        var nextWorld = reader.Instantiate(session: session); nextWorld.Start();
        var isolatedWorld = reader.Instantiate(); isolatedWorld.Start();
        if (nextWorld.ReadInt(variable) != 37 || isolatedWorld.ReadInt(variable) != 0) throw new Exception("Session world isolation");
        if (!session.TryWrite("Экспедиция.Счёт", 51)) throw new Exception("Host session write rejected");
        var afterHostWrite = reader.Instantiate(session: session); afterHostWrite.Start();
        if (afterHostWrite.ReadInt(variable) != 51) throw new Exception("Graph did not observe host write");
        var hostFault = GraphCompiler.Compile(SessionWriter("Экспедиция.Счёт", 99)).Instantiate(maxSteps: 3, session: session);
        Reject(() => hostFault.Start(), "GRAPH_BUDGET");
        if (!session.TryRead("Экспедиция.Счёт", out int afterFault) || afterFault != 51)
            throw new Exception("Failed graph event clobbered host write");
        writer = GraphCompiler.Compile(SessionWriter("Экспедиция.Счёт", 37)).Instantiate(session: session);
        writer.Start();
        if (!session.TryRead("Экспедиция.Счёт", out int hostRead) || hostRead != 37)
            throw new Exception("Host did not observe committed graph value");
        var checkpointState = session.Clone();
        var detachedSession = session.Inspect();
        detachedSession[0] = new("Экспедиция.Счёт", -1);
        if (session.Count != 1 || session.Read("Экспедиция.Счёт") != 37) throw new Exception("Session debugger leaked mutable state");
        var faulty = GraphCompiler.Compile(SessionWriter("Экспедиция.Счёт", 99)).Instantiate(maxSteps: 3, session: session);
        Reject(() => faulty.Start(), "GRAPH_BUDGET");
        if (session.Read("Экспедиция.Счёт") != 37 || faulty.ReadInt(variable) != 10)
            throw new Exception("Session event not atomic");
        GraphCompiler.Compile(SessionWriter("Экспедиция.Счёт", 77)).Instantiate(session: session).Start();
        if (checkpointState.Read("Экспедиция.Счёт") != 37) throw new Exception("Session checkpoint was mutated");
        Reject(() => GraphCompiler.Compile(SessionWriter("bad/key", 1)), "GRAPH_TYPE");
        for (int i = 0; i < GraphSessionState.MaxKeys - 1; i++)
            GraphCompiler.Compile(SessionWriter("key" + i, i)).Instantiate(session: session).Start();
        Reject(() => GraphCompiler.Compile(SessionWriter("overflow", 1)).Instantiate(session: session).Start(), "GRAPH_SESSION_LIMIT");
        if (session.Read("overflow") != 0 || session.Read("Экспедиция.Счёт") != 77) throw new Exception("Session overflow changed data");

        // Direct session operations use the same event transaction as graph locals, HUD and C#.
        GraphDocument DirectChain(params GraphNode[] nodes)
        {
            var chain = new[] {start}.Concat(nodes).Append(end).ToArray();
            return graph with {GraphId=Guid.NewGuid(),Nodes=chain,Events=[Entry(start)],
                Connections=chain.Zip(chain.Skip(1),(from,to)=>Connect(from,"out",to)).ToArray()};
        }
        GraphNode SessionCommand(string key,string operation,int value)=>Node(GraphNodeTypes.CommandSessionInt,
            ("key",key),("operation",operation),("value",value));
        var direct=new GraphSessionState();
        direct.TryWrite("Speed",90);
        var directVariableSet=Node(GraphNodeTypes.SetInt,("variable_id",variable),("value",30));
        var directAdd=Node(GraphNodeTypes.CommandSessionInt,("key","Speed"),("operation","add"),("operand_variable_id",variable));
        GraphCompiler.Compile(DirectChain(directVariableSet,directAdd,SessionCommand("Speed","subtract",15),SessionCommand("speed","set",-5)))
            .Instantiate(session:direct).Start();
        if(direct.Read("Speed")!=105||direct.Read("speed")!=-5||direct.Count!=2)throw new Exception("Direct session commands");
        var directYes=Node(GraphNodeTypes.Message,("text","yes"));var directNo=Node(GraphNodeTypes.Message,("text","no"));
        GraphDocument SessionCompare(GraphNode compare)=>graph with {GraphId=Guid.NewGuid(),Nodes=[start,compare,directYes,directNo,end],
            Events=[Entry(start)],Connections=[Connect(start,"out",compare),Connect(compare,"true",directYes),Connect(compare,"false",directNo),
                Connect(directYes,"out",end),Connect(directNo,"out",end)]};
        foreach(var (operation,limit,expected) in new (string,int,bool)[]{
            ("eq",105,true),("eq",104,false),("ne",104,true),("ne",105,false),("lt",106,true),("lt",105,false),
            ("le",105,true),("le",104,false),("gt",104,true),("gt",105,false),("ge",105,true),("ge",106,false)})
        {
            var compare=Node(GraphNodeTypes.BranchSessionInt,("key","Speed"),("operation",operation),("value",limit));
            var traceResult=GraphCompiler.Compile(SessionCompare(compare)).Instantiate(session:direct).Start();
            if(traceResult.Message!=(expected?"yes":"no"))throw new Exception("Session comparator "+operation);
        }
        var absentCompare=Node(GraphNodeTypes.BranchSessionInt,("key","Absent"),("operation","eq"),("value",0));
        if(GraphCompiler.Compile(SessionCompare(absentCompare)).Instantiate(session:direct).Start().Message!="yes"||
            direct.Count!=2||direct.Inspect().Any(p=>p.Key=="Absent")||!direct.TryRead("Absent",out int absent)||absent!=0)throw new Exception("Comparison created absent key");
        direct.TryWrite("Limit",int.MaxValue);
        var directChange=SessionCommand("Speed","set",2);var directOverflow=SessionCommand("Limit","add",1);
        Reject(()=>GraphCompiler.Compile(DirectChain(directChange,directOverflow)).Instantiate(session:direct).Start(),"GRAPH_OVERFLOW");
        Reject(()=>GraphCompiler.Compile(DirectChain(directChange,directAdd)).Instantiate(maxSteps:3,session:direct).Start(),"GRAPH_BUDGET");
        if(direct.Read("Speed")!=105||direct.Read("Limit")!=int.MaxValue)throw new Exception("Direct command rollback");
        Reject(()=>GraphCompiler.Compile(DirectChain(SessionCommand("bad/key","set",0))),"GRAPH_TYPE");
        Reject(()=>GraphCompiler.Compile(DirectChain(SessionCommand("Speed","eq",0))),"GRAPH_TYPE");
        Reject(()=>GraphCompiler.Compile(DirectChain(Node(GraphNodeTypes.CommandSessionInt,("key","Speed"),("operation","set"),
            ("operand_variable_id",Guid.NewGuid())))),"GRAPH_REFERENCE");
        Reject(()=>GraphCompiler.Compile(DirectChain(Node(GraphNodeTypes.CommandSessionInt,("key","Speed"),("operation","set"),
            ("value",0),("operand_variable_id",variable)))),"GRAPH_PROPERTY");
        GraphCompiler.Compile(DirectChain(SessionCommand("Экспедиция.Счёт","add",1))).Instantiate(session:session).Start();
        Reject(()=>GraphCompiler.Compile(DirectChain(SessionCommand("Экспедиция.Счёт","set",3),SessionCommand("new","add",1)))
            .Instantiate(session:session).Start(),"GRAPH_SESSION_LIMIT");
        if(session.Read("Экспедиция.Счёт")!=78||session.Count!=GraphSessionState.MaxKeys)throw new Exception("Full session update or rollback");

        var signalTarget=Guid.NewGuid();
        GraphNode Signal(string name,int value)=>Node(GraphNodeTypes.SendBehaviourInt,("entity_id",signalTarget),
            ("signal",name),("value",value));
        var directSignal=Signal(GraphNodeTypes.RotationSetAngleSignal,-425);
        var signalGraph=GraphCompiler.Compile(DirectChain(directSignal),sceneEntities:new HashSet<Guid>{signalTarget},
            behaviourSignals:new HashSet<Guid>{signalTarget});
        var signalCommand=signalGraph.Instantiate().Start().Commands.Single();
        if(signalCommand.Kind!=GraphGameCommandKind.SendBehaviourInt||signalCommand.EntityId!=signalTarget||
            signalCommand.Value!=-425||signalCommand.BehaviourSignal!=GraphNodeTypes.RotationSetAngleSignal)
            throw new Exception("Typed C# graph signal lost arguments");
        var variableSignal=Node(GraphNodeTypes.SendBehaviourInt,("entity_id",signalTarget),
            ("signal",GraphNodeTypes.RotationSetAngleSignal),("operand_variable_id",variable));
        signalCommand=GraphCompiler.Compile(DirectChain(directVariableSet,variableSignal)).Instantiate().Start().Commands.Single();
        if(signalCommand.Value!=30)throw new Exception("C# signal operand did not read event transaction");
        Reject(()=>signalGraph.Instantiate(maxSteps:2).Start(),"GRAPH_BUDGET");
        Reject(()=>GraphCompiler.Compile(DirectChain(directSignal),behaviourSignals:new HashSet<Guid>()),"GRAPH_REFERENCE");
        Reject(()=>GraphCompiler.Compile(DirectChain(Signal("System.Reflection",0))),"GRAPH_TYPE");
        var callbackNode=Node(GraphNodeTypes.BehaviourIntEvent,("entity_id",signalTarget),
            ("signal",GraphNodeTypes.RotationAngleSetEvent),("variable_id",variable));
        GraphDocument CallbackGraph(params GraphNode[] body)
        {
            var chain=new[]{callbackNode}.Concat(body).Append(end).ToArray();
            return graph with {GraphId=Guid.NewGuid(),Nodes=chain,Events=[Entry(callbackNode)],
                Connections=chain.Zip(chain.Skip(1),(from,to)=>Connect(from,"out",to)).ToArray()};
        }
        var callbackGraph=GraphCompiler.Compile(CallbackGraph(variableSignal),behaviourSignals:new HashSet<Guid>{signalTarget});
        var callbackInstance=callbackGraph.Instantiate();
        if(callbackInstance.BehaviourEvent(signalTarget,GraphNodeTypes.RotationAngleSetEvent,-135,8).Commands.Single().Value!=-135||
            callbackInstance.InspectVariables().Single(v=>v.Id==variable).Value!=-135||
            callbackInstance.BehaviourEvent(Guid.NewGuid(),GraphNodeTypes.RotationAngleSetEvent,7,8).Trace.Length!=0)
            throw new Exception("C# graph event payload or source isolation");
        Reject(()=>callbackInstance.BehaviourEvent(signalTarget,GraphNodeTypes.RotationAngleSetEvent,123,1),"GRAPH_BUDGET");
        if(callbackInstance.InspectVariables().Single(v=>v.Id==variable).Value!=-135)throw new Exception("C# payload escaped failed event transaction");
        Reject(()=>GraphCompiler.Compile(CallbackGraph(),behaviourSignals:new HashSet<Guid>()),"GRAPH_REFERENCE");
        var endpointMode=ProjectForge.GameSdk.GraphIntEndpointCatalog.SessionRotation;
        var kinds=new Dictionary<Guid,string>{[signalTarget]=endpointMode};
        var speedSignal=Signal(GraphNodeTypes.RotationSetSpeedSignal,400);
        var speedCommand=GraphCompiler.Compile(DirectChain(speedSignal),behaviourKinds:kinds).Instantiate().Start().Commands.Single();
        if(speedCommand.BehaviourSignal!=GraphNodeTypes.RotationSetSpeedSignal||speedCommand.Value!=400)
            throw new Exception("Second registered C# command");
        Reject(()=>GraphCompiler.Compile(DirectChain(speedSignal),behaviourKinds:new Dictionary<Guid,string>{[signalTarget]="bob"}),"GRAPH_REFERENCE");
        Reject(()=>GraphCompiler.Compile(DirectChain(Signal(GraphNodeTypes.RotationSpeedChangedEvent,0)),behaviourKinds:kinds),"GRAPH_TYPE");
        var speedEvent=Node(GraphNodeTypes.BehaviourIntEvent,("entity_id",signalTarget),
            ("signal",GraphNodeTypes.RotationSpeedChangedEvent),("variable_id",variable));
        GraphDocument TwoEvents(GraphNode second)=>graph with {GraphId=Guid.NewGuid(),Nodes=[callbackNode,second,end],Events=[Entry(callbackNode),Entry(second)],
            Connections=[Connect(callbackNode,"out",end),Connect(second,"out",end)]};
        var multiplexed=GraphCompiler.Compile(TwoEvents(speedEvent),behaviourKinds:kinds).Instantiate();
        multiplexed.BehaviourEvent(signalTarget,GraphNodeTypes.RotationAngleSetEvent,135,16);
        if(multiplexed.InspectVariables().Single(v=>v.Id==variable).Value!=135)throw new Exception("First source endpoint lost");
        multiplexed.BehaviourEvent(signalTarget,GraphNodeTypes.RotationSpeedChangedEvent,-720,16);
        if(multiplexed.InspectVariables().Single(v=>v.Id==variable).Value!=-720||
            multiplexed.BehaviourEvent(signalTarget,GraphNodeTypes.RotationSetSpeedSignal,11,16).Trace.Length!=0)
            throw new Exception("Second source endpoint lost or command accepted as event");
        Reject(()=>GraphCompiler.Compile(TwoEvents(callbackNode with {Id=Guid.NewGuid()}),behaviourKinds:kinds),"GRAPH_EVENT");
        Reject(()=>GraphCompiler.Compile(TwoEvents(speedEvent),behaviourKinds:new Dictionary<Guid,string>{[signalTarget]="bob"}),"GRAPH_REFERENCE");




    }
}
