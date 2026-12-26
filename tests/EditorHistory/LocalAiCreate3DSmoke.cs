using System.Numerics;
using System.Text.Json;

namespace ProjectForge.Editor;

/// <summary>Strict 3D advisor primitive contract and trusted insertion boundary, without any real model.</summary>
internal static class LocalAiCreate3DSmoke
{
    internal const string ValidReply="""{"schema":"forge.advisor.create3d.v1","name":"Новый куб","kind":"cube","position":[1.25,2,-3],"scale":[1,2,3],"rgb":7846877}""";

    /// <summary>Verify four presets, rejected model payloads, exact active scene, capacity, and serialization.</summary>
    internal static LocalAiCreate3DDraft Verify(ForgeSceneManifest scene)
    {
        var context=LocalAiContext.Capture(scene,false);
        if(!LocalAiCreate3DDraft.TryParse(new(ValidReply,false),context,out var draft)||
            draft.Position!=new Vector3(1.25f,2,-3)||draft.Scale!=new Vector3(1,2,3)||draft.Rgb!=7846877)
            throw new Exception("3D create draft values");
        foreach(string kind in new[]{"cube","plane","sphere","cylinder"})
            if(!LocalAiCreate3DDraft.TryParse(new(ValidReply.Replace("cube",kind),false),context,out var value)||value.Kind!=kind)
                throw new Exception("3D create known primitive");
        foreach(string malformed in new[]{
            "null",ValidReply+"{}",ValidReply.Replace("create3d.v1","create3d.v2"),
            ValidReply.Replace("cube","obj"),ValidReply.Replace("Новый куб","../file"),
            ValidReply.Replace("Новый куб","Новый куб\u202E"),ValidReply.Replace("1.25","100.001"),
            ValidReply.Replace("1.25","1e999"),ValidReply.Replace("[1,2,3]","[0.049999999,2,3]"),
            ValidReply.Replace("[1,2,3]","[1,2]"),ValidReply.Replace("7846877","16777216"),
            ValidReply.Replace("7846877","1.5"),ValidReply.Replace("\"kind\":","\"asset\":\"model.obj\",\"kind\":"),
            ValidReply.Replace("\"kind\":","\"kind\":\"cube\",\"kind\":"),
            ValidReply.Replace("\"kind\":","\"body\":{\"motion\":\"dynamic\"},\"kind\":"),
            new string(' ',LocalAiCreate3DDraft.MaxBytes)+ValidReply})
            if(LocalAiCreate3DDraft.TryParse(new(malformed,false),context,out _))
                throw new Exception("3D create accepted invalid reply");
        if(LocalAiCreate3DDraft.TryParse(new(ValidReply,true),context,out _)||
            LocalAiCreate3DDraft.TryParse(new(ValidReply,false),null,out _)||
            LocalAiCreate3DDraft.ValidContext(LocalAiContext.Capture(scene,false,graph:LocalAiSmoke.GraphFixture())))
            throw new Exception("3D create accepted stale/graph/disabled context");
        var old=ScenePrimitives3D.Read(scene);
        var full=ScenePrimitives3D.Write(scene,Enumerable.Range(0,ScenePrimitives3D.Limit).Select(i=>old[0] with{Id=Guid.NewGuid(),Name="P"+i}).ToArray());
        if(LocalAiCreate3DDraft.ValidContext(LocalAiContext.Capture(full,false))||LocalAiCreate3DProposal.Create(full,draft) is not null)
            throw new Exception("3D create exceeded scene capacity");
        var dense=ScenePrimitives3D.Write(scene,Enumerable.Range(0,36).Select(i=>old[0] with{Id=Guid.NewGuid(),Name="S"+i,Kind="sphere",Enabled=false}).ToArray());
        if(LocalAiCreate3DProposal.Create(dense,draft with{Kind="sphere"}) is not null)
            throw new Exception("3D create exceeded built-in triangle budget");
        var mesh=old[0] with{Id=Guid.NewGuid(),Name="Mesh",Kind="obj",AssetPath="Assets/Meshes/test.obj"};
        var imported=ScenePrimitives3D.Write(scene,[mesh]);
        var meshProposal=LocalAiCreate3DProposal.Create(imported,draft)??throw new Exception("3D create imported scene binding");
        string root=Path.Combine(Path.GetTempPath(),"forge-3d-advisor-budget-"+Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path.Combine(root,"Assets","Meshes"));
        try
        {
            string meshFile=Path.Combine(root,"Assets","Meshes","test.obj");
            if(meshProposal.TryPlan(imported,out _,out _)||meshProposal.TryPlan(imported,out _,out _,root))
                throw new Exception("3D create accepted unverified existing OBJ budget");
            const string meshData="v 0 0 0\nv 1 0 0\nv 0 1 0\nf 1 2 3\n";
            File.WriteAllText(meshFile,meshData);
            if(!meshProposal.TryPlan(imported,out var withMesh,out _,root)||
                ScenePrimitives3D.Read(withMesh)[0]!=mesh||File.ReadAllText(meshFile)!=meshData)
                throw new Exception("3D create existing OBJ budget or resource mutation");
            // 4096 triangles per instance, both disabled; a new primitive must still respect the 8192 limit.
            string denseMesh="v 0 0 0\nv 1 0 0\nv 0 1 0\n"+string.Concat(Enumerable.Repeat("f 1 2 3\n",ProjectMeshAssets.MaxTriangles));
            File.WriteAllText(meshFile,denseMesh);
            var meshFull=ScenePrimitives3D.Write(scene,[mesh with{Enabled=false},mesh with{Id=Guid.NewGuid(),Name="Mesh2",Enabled=false}]);
            var meshFullProposal=LocalAiCreate3DProposal.Create(meshFull,draft)??throw new Exception("3D create dense model precheck");
            if(meshFullProposal.TryPlan(meshFull,out _,out _,root))throw new Exception("3D create exceeded actual imported triangle budget");
        }
        finally{Directory.Delete(root,true);}
        var conflicting3d=ScenePrimitives3D.Write(scene,[(old[0] with{Name="новый куб"})]);
        var conflicting2d=scene with{Entities=[scene.Entities[0] with{Name="новый куб"},scene.Entities[1]]};
        var malformedScene=scene with{Settings=new(scene.Settings!){[ScenePrimitives3D.Key]=JsonSerializer.SerializeToElement(new{version=999,items=Array.Empty<object>()})}};
        if(LocalAiCreate3DProposal.Create(conflicting3d,draft) is not null||
            LocalAiCreate3DProposal.Create(conflicting2d,draft) is not null||LocalAiCreate3DProposal.Create(malformedScene,draft) is not null)
            throw new Exception("3D create ignored collision or malformed geometry");
        var proposal=LocalAiCreate3DProposal.Create(scene,draft)??throw new Exception("3D create host proposal");
        if(proposal.TryPlan(scene with{Name="other"},out _,out _)||!proposal.TryPlan(scene,out var authored,out var id)||
            id==Guid.Empty||!ReferenceEquals(authored.Entities,scene.Entities)||proposal.TryPlan(authored,out _,out _))
            throw new Exception("3D create stale scene, 2D edit or replay");
        var items=ScenePrimitives3D.Read(authored);
        if(items.Length!=old.Length+1||items[0]!=old[0]||items[^1].Id!=id||items[^1].Name!=draft.Name||
            items[^1].Kind!=draft.Kind||items[^1].Position!=draft.Position||items[^1].Scale!=draft.Scale||items[^1].Rgb!=draft.Rgb||
            items[^1].Body is not null||items[^1].AssetPath is not null||items[^1].Rotation!=Vector3.Zero||items[^1].Character is not null)
            throw new Exception("3D create primitive changed source or introduced other capabilities");
        if(authored.Settings!["unknown.secret"] as string!=scene.Settings!["unknown.secret"] as string)
            throw new Exception("3D create changed unrelated settings");
        return draft;
    }
    internal const string LayoutReply="""{"schema":"forge.advisor.layout3d.v1","objects":[{"name":"Платформа","kind":"plane","position":[-3,0,2],"scale":[6,1,4],"rgb":123456},{"name":"Колонна","kind":"cylinder","position":[3,2,2],"scale":[1,4,1],"rgb":7846877}]}""";

    /// <summary>Verify strict nested contract, complete capacity/budget, atomic identity and stale replay protection.</summary>
    internal static LocalAiLayout3DDraft VerifyLayout(ForgeSceneManifest scene)
    {
        var context=LocalAiContext.Capture(scene,false);
        if(!LocalAiLayout3DDraft.TryParse(new(LayoutReply,false),context,out var draft)||draft is null||draft.Objects.Count!=2||
            draft.Objects[0].Position!=new Vector3(-3,0,2)||draft.Objects[1].Scale!=new Vector3(1,4,1))throw new Exception("3D layout contract");
        string JsonFor(int n,string kind="cube")=>JsonSerializer.Serialize(new{schema=LocalAiLayout3DDraft.Schema,objects=Enumerable.Range(0,n).Select(i=>new{name="Group "+i,kind,position=new[]{i,0,0},scale=new[]{1,1,1},rgb=123456})});
        if(!LocalAiLayout3DDraft.TryParse(new(JsonFor(6),false),context,out var six)||six is null||six.Objects.Count!=6)
            throw new Exception("3D layout upper bound");
        foreach(string invalid in new[]{JsonFor(1),JsonFor(7),LayoutReply.Replace("Колонна","платформа"),LayoutReply.Replace("cylinder","obj"),
            LayoutReply.Replace("[1,4,1]","[0,4,1]"),LayoutReply.Replace("[3,2,2]","[101,2,2]"),
            LayoutReply.Replace("\"kind\":","\"asset\":\"x.obj\",\"kind\":"),LayoutReply.Replace("\"kind\":","\"kind\":\"cube\",\"kind\":"),
            LayoutReply.Replace("\"objects\":","\"extra\":true,\"objects\":"),LayoutReply+"{}",new string(' ',LocalAiLayout3DDraft.MaxBytes)+LayoutReply})
            if(LocalAiLayout3DDraft.TryParse(new(invalid,false),context,out _))throw new Exception("3D layout accepted malformed group");
        if(LocalAiLayout3DDraft.TryParse(new(LayoutReply,true),context,out _)||LocalAiLayout3DDraft.TryParse(new(LayoutReply,false),null,out _)||
            LocalAiLayout3DDraft.ValidContext(LocalAiContext.Capture(scene,false,graph:LocalAiSmoke.GraphFixture())))throw new Exception("3D layout context gate");
        var old=ScenePrimitives3D.Read(scene);
        ForgeSceneManifest Populate(int n,string kind)=>ScenePrimitives3D.Write(scene,Enumerable.Range(0,n).Select(i=>old[0] with{Id=Guid.NewGuid(),Name="Existing "+i,Kind=kind,Enabled=false}).ToArray());
        var almostFull=Populate(ScenePrimitives3D.Limit-1,"cube");
        if(LocalAiLayout3DDraft.ValidContext(LocalAiContext.Capture(almostFull,false))||LocalAiLayout3DProposal.Create(almostFull,draft) is not null)
            throw new Exception("3D layout exceeded object capacity");
        var nearBudget=Populate(35,"sphere");
        if(!LocalAiLayout3DDraft.TryParse(new(JsonFor(2,"sphere"),false),context,out var twoSpheres)||twoSpheres is null||
            LocalAiCreate3DProposal.Create(nearBudget,twoSpheres.Objects[0]) is null||LocalAiLayout3DProposal.Create(nearBudget,twoSpheres) is not null)
            throw new Exception("3D aggregate built-in triangle budget");
        var conflicting=scene with{Entities=[scene.Entities[0] with{Name="колонна"},scene.Entities[1]]};
        if(LocalAiLayout3DProposal.Create(conflicting,draft) is not null)throw new Exception("3D layout allowed partial insertion with conflict");
        var mesh=old[0] with{Id=Guid.NewGuid(),Name="Mesh",Kind="obj",AssetPath="Assets/Meshes/test.obj",Enabled=false};
        var imported=ScenePrimitives3D.Write(Populate(18,"sphere"),ScenePrimitives3D.Read(Populate(18,"sphere")).Append(mesh).ToArray());
        var meshProposal=LocalAiLayout3DProposal.Create(imported,six)??throw new Exception("3D layout imported scene binding");
        string root=Path.Combine(Path.GetTempPath(),"forge-layout3d-"+Guid.NewGuid().ToString("N"));Directory.CreateDirectory(Path.Combine(root,"Assets","Meshes"));
        try
        {
            string file=Path.Combine(root,"Assets","Meshes","test.obj");
            string data="v 0 0 0\nv 1 0 0\nv 0 1 0\n"+string.Concat(Enumerable.Repeat("f 1 2 3\n",ProjectMeshAssets.MaxTriangles));
            File.WriteAllText(file,data);
            if(meshProposal.TryPlan(imported,out var unchanged,out var none,root)||!ReferenceEquals(unchanged,imported)||none.Length!=0||File.ReadAllText(file)!=data)
                throw new Exception("3D layout exceeded real aggregate OBJ budget");
        }
        finally{Directory.Delete(root,true);}
        var proposal=LocalAiLayout3DProposal.Create(scene,draft)??throw new Exception("3D layout binding");
        if(proposal.TryPlan(scene with{Name="changed"},out _,out _)||!proposal.TryPlan(scene,out var authored,out var ids)||ids.Distinct().Count()!=2||
            !ReferenceEquals(authored.Entities,scene.Entities)||proposal.TryPlan(authored,out _,out _))throw new Exception("3D layout atomic plan or replay");
        var items=ScenePrimitives3D.Read(authored);
        if(items.Length!=old.Length+2||!items.Take(old.Length).SequenceEqual(old)||!items.TakeLast(2).SequenceEqual(draft.Objects.Select((d,j)=>d.Primitive(ids[j]))))
            throw new Exception("3D layout geometry or unrelated changes");
        return draft;
    }

}
