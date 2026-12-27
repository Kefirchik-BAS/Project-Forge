using System.Text.Json;
using ProjectForge.VisualLogic;

namespace ProjectForge.Editor;

/// <summary>Editable, parameter-only starter functions. They are ordinary graph declarations, not special engine operations.</summary>
internal static class GraphFunctionRecipeCatalog
{
    /// <summary>Build a verified catalog graph; each function is imported through the same portable closure path as a saved scene.</summary>
    internal static GraphDocument Create()
    {
        string T(string key)=>EditorLocalization.Get(key);
        var functions=new List<GraphFunction>();
        var nodes=new List<GraphNode>();
        var edges=new List<GraphConnection>();
        var notes=new Dictionary<Guid,string>();
        GraphNode Node(string type,double x,double y,params (string Key,object Value)[] properties)
        {
            var node=new GraphNode{Id=Guid.NewGuid(),NodeTypeId=type,NodeVersion=1,Position=new(){X=x,Y=y},
                Properties=properties.ToDictionary(p=>p.Key,p=>JsonSerializer.SerializeToElement(p.Value)),Ports=GraphNodeTypes.Ports(type)};
            nodes.Add(node);return node;
        }
        void Link(GraphNode from,GraphNode to,string port="out")=>edges.Add(new(){Id=Guid.NewGuid(),
            FromNodeId=from.Id,FromPortId=port,ToNodeId=to.Id,ToPortId="in"});
        GraphFunctionParameter Param(string key,int value=0)=>new(Guid.NewGuid(),T(key),value);
        GraphFunction Declare(string name,string description,GraphNode entry,GraphFunctionParameter[] inputs,GraphFunctionParameter[] outputs)
        {
            var function=new GraphFunction(Guid.NewGuid(),T(name),entry.Id,T(description)){Inputs=inputs,Outputs=outputs};
            functions.Add(function);notes.Add(entry.Id,T(description));return function;
        }
        GraphNode Set(Guid destination,Guid source,int column,double row)=>Node(GraphNodeTypes.SetInt,40+column*330,row,
            ("variable_id",destination),("operand_variable_id",source));
        GraphNode Value(Guid destination,int value,int column,double row)=>Node(GraphNodeTypes.SetInt,40+column*330,row,
            ("variable_id",destination),("value",value));
        GraphNode Compare(string type,Guid first,Guid second,int column,double row)=>Node(type,40+column*330,row,
            ("variable_id",first),("operand_variable_id",second));
        GraphNode CompareValue(string type,Guid first,int second,int column,double row)=>Node(type,40+column*330,row,
            ("variable_id",first),("value",second));

        // Min/max is ordered without subtraction and therefore safe over the complete Int32 range.
        {
            double y=400;
            GraphFunctionParameter a=Param("GraphRecipeFirst"),b=Param("GraphRecipeSecond"),min=Param("GraphRecipeMinimum"),max=Param("GraphRecipeMaximum");
            var entry=Node(GraphNodeTypes.FunctionEntry,40,y);Declare("GraphRecipeMinMax","GraphRecipeMinMaxHelp",entry,[a,b],[min,max]);
            var branch=Compare(GraphNodeTypes.BranchIntLe,a.Id,b.Id,1,y);
            GraphNode minA=Set(min.Id,a.Id,2,y),maxB=Set(max.Id,b.Id,3,y);
            GraphNode minB=Set(min.Id,b.Id,2,y+250),maxA=Set(max.Id,a.Id,3,y+250);
            var exit=Node(GraphNodeTypes.ReturnFunction,1360,y);
            Link(entry,branch);Link(branch,minA,"true");Link(minA,maxB);Link(maxB,exit);
            Link(branch,minB,"false");Link(minB,maxA);Link(maxA,exit);
        }
        // Normalize reversed limits using the private output as temporary storage, then clamp without overflow.
        {
            double y=1100;
            GraphFunctionParameter value=Param("GraphRecipeValue"),min=Param("GraphRecipeMinimum"),max=Param("GraphRecipeMaximum",100),result=Param("GraphRecipeResult");
            var entry=Node(GraphNodeTypes.FunctionEntry,40,y);Declare("GraphRecipeClamp","GraphRecipeClampHelp",entry,[value,min,max],[result]);
            var order=Compare(GraphNodeTypes.BranchIntGt,min.Id,max.Id,1,y);
            GraphNode temporary=Set(result.Id,min.Id,2,y+250),swapMin=Set(min.Id,max.Id,3,y+250),swapMax=Set(max.Id,result.Id,4,y+250);
            var below=Compare(GraphNodeTypes.BranchIntLt,value.Id,min.Id,5,y);
            var above=Compare(GraphNodeTypes.BranchIntGt,value.Id,max.Id,6,y+250);
            GraphNode low=Set(result.Id,min.Id,6,y),high=Set(result.Id,max.Id,7,y+250),middle=Set(result.Id,value.Id,7,y+500);
            var exit=Node(GraphNodeTypes.ReturnFunction,40+8*330,y+250);
            Link(entry,order);Link(order,temporary,"true");Link(temporary,swapMin);Link(swapMin,swapMax);Link(swapMax,below);
            Link(order,below,"false");Link(below,low,"true");Link(low,exit);
            Link(below,above,"false");Link(above,high,"true");Link(high,exit);Link(above,middle,"false");Link(middle,exit);
        }
        // Mathematical modulo for positive count, including negative values and Int32.MinValue; invalid count returns 0.
        {
            double y=1900;
            GraphFunctionParameter index=Param("GraphRecipeIndex"),count=Param("GraphRecipeCount",4),result=Param("GraphRecipeResult");
            var entry=Node(GraphNodeTypes.FunctionEntry,40,y);Declare("GraphRecipeWrap","GraphRecipeWrapHelp",entry,[index,count],[result]);
            var valid=CompareValue(GraphNodeTypes.BranchIntGt,count.Id,0,1,y);
            var assign=Set(result.Id,index.Id,2,y);
            var modulo=Node(GraphNodeTypes.ModuloInt,1030,y,("variable_id",result.Id),("operand_variable_id",count.Id));
            var negative=CompareValue(GraphNodeTypes.BranchIntLt,result.Id,0,4,y);
            var offset=Node(GraphNodeTypes.AddInt,1690,y+250,("variable_id",result.Id),("operand_variable_id",count.Id));
            var exit=Node(GraphNodeTypes.ReturnFunction,2020,y);
            Link(entry,valid);Link(valid,assign,"true");Link(valid,exit,"false");Link(assign,modulo);Link(modulo,negative);
            Link(negative,offset,"true");Link(offset,exit);Link(negative,exit,"false");
        }
        // Toggle a normalized boolean: zero becomes one; any nonzero value becomes zero.
        {
            double y=2600;
            GraphFunctionParameter value=Param("GraphRecipeValue"),result=Param("GraphRecipeResult");
            var entry=Node(GraphNodeTypes.FunctionEntry,40,y);Declare("GraphRecipeToggle","GraphRecipeToggleHelp",entry,[value],[result]);
            var zero=CompareValue(GraphNodeTypes.BranchIntEq,value.Id,0,1,y);
            var one=Value(result.Id,1,2,y);
            var exit=Node(GraphNodeTypes.ReturnFunction,1030,y);
            Link(entry,zero);Link(zero,one,"true");Link(one,exit);Link(zero,exit,"false");
        }

        // Catalog functions are not called until the user imports and wires one into a scene.
        var start=Node(GraphNodeTypes.Start,40,40);var end=Node(GraphNodeTypes.End,370,40);Link(start,end);
        var graph=new GraphDocument{Format="forge-graph",SchemaVersion=1,GraphId=Guid.NewGuid(),Name=T("GraphFunctionLibraryBuiltIn"),
            Variables=[],Functions=functions.Select(f=>f.Write()).ToArray(),Events=[new GraphEvent{Id=Guid.NewGuid(),
                EntryNodeId=start.Id,EventTypeId=GraphNodeTypes.Start,Name="Start",PayloadParameters=[]}],
            Nodes=nodes.ToArray(),Connections=edges.ToArray(),ExposedParameters=[]};
        graph=GraphNodeNotes.Write(graph,notes);
        GraphCompiler.Compile(graph);
        return graph;
    }
}
