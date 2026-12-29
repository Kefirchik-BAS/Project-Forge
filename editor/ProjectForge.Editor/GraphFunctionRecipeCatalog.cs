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

        // Common arithmetic/logic nodes remain ordinary editable cards, not hard-coded runtime helpers.
        GraphNode Arithmetic(string type,Guid destination,Guid operand,int column,double row)=>Node(type,40+column*330,row,
            ("variable_id",destination),("operand_variable_id",operand));
        GraphNode ArithmeticValue(string type,Guid destination,int operand,int column,double row)=>Node(type,40+column*330,row,
            ("variable_id",destination),("value",operand));
        void Chain(params GraphNode[] path)
        {
            for(int i=1;i<path.Length;i++)Link(path[i-1],path[i]);
        }

        // Direction/sign without subtracting numbers, valid even at the signed Int32 boundaries.
        {
            double y=3300;
            var value=Param("GraphRecipeValue");var result=Param("GraphRecipeResult");
            var entry=Node(GraphNodeTypes.FunctionEntry,40,y);Declare("GraphRecipeSign","GraphRecipeSignHelp",entry,[value],[result]);
            var negative=CompareValue(GraphNodeTypes.BranchIntLt,value.Id,0,1,y);
            var positive=CompareValue(GraphNodeTypes.BranchIntGt,value.Id,0,2,y+250);
            var minus=Value(result.Id,-1,2,y);var plus=Value(result.Id,1,3,y+250);
            var exit=Node(GraphNodeTypes.ReturnFunction,1360,y);
            Link(entry,negative);Link(negative,minus,"true");Link(minus,exit);
            Link(negative,positive,"false");Link(positive,plus,"true");Link(plus,exit);Link(positive,exit,"false");
        }
        // Absolute magnitude saturates rather than overflowing on the only unrepresentable result.
        {
            double y=4000;
            var value=Param("GraphRecipeValue");var result=Param("GraphRecipeResult");
            var entry=Node(GraphNodeTypes.FunctionEntry,40,y);Declare("GraphRecipeAbs","GraphRecipeAbsHelp",entry,[value],[result]);
            var minimum=CompareValue(GraphNodeTypes.BranchIntEq,value.Id,int.MinValue,1,y);
            var saturated=Value(result.Id,int.MaxValue,2,y);
            var copy=Set(result.Id,value.Id,2,y+250);
            var negative=CompareValue(GraphNodeTypes.BranchIntLt,result.Id,0,3,y+250);
            var negate=ArithmeticValue(GraphNodeTypes.MultiplyInt,result.Id,-1,4,y+500);
            var exit=Node(GraphNodeTypes.ReturnFunction,1690,y);
            Link(entry,minimum);Link(minimum,saturated,"true");Link(saturated,exit);
            Link(minimum,copy,"false");Link(copy,negative);Link(negative,negate,"true");Link(negate,exit);Link(negative,exit,"false");
        }
        // Conditional selection is usable as a switch for any two integer-configured states.
        {
            double y=4800;
            var condition=Param("GraphRecipeCondition");var yes=Param("GraphRecipeTrueValue",1);var no=Param("GraphRecipeFalseValue");var result=Param("GraphRecipeResult");
            var entry=Node(GraphNodeTypes.FunctionEntry,40,y);Declare("GraphRecipeSelect","GraphRecipeSelectHelp",entry,[condition,yes,no],[result]);
            var branch=CompareValue(GraphNodeTypes.BranchIntNe,condition.Id,0,1,y);
            var selectYes=Set(result.Id,yes.Id,2,y);var selectNo=Set(result.Id,no.Id,2,y+250);
            var exit=Node(GraphNodeTypes.ReturnFunction,1030,y);
            Link(entry,branch);Link(branch,selectYes,"true");Link(branch,selectNo,"false");Link(selectYes,exit);Link(selectNo,exit);
        }
        // Inclusive range membership; swap reversed limits using only private function parameters.
        {
            double y=5500;
            var value=Param("GraphRecipeValue");var min=Param("GraphRecipeMinimum");var max=Param("GraphRecipeMaximum",100);var result=Param("GraphRecipeResult");
            var entry=Node(GraphNodeTypes.FunctionEntry,40,y);Declare("GraphRecipeInRange","GraphRecipeInRangeHelp",entry,[value,min,max],[result]);
            var order=Compare(GraphNodeTypes.BranchIntGt,min.Id,max.Id,1,y);
            var tmp=Set(result.Id,min.Id,2,y+250);var swapMin=Set(min.Id,max.Id,3,y+250);var swapMax=Set(max.Id,result.Id,4,y+250);
            var zero=Value(result.Id,0,5,y);var lower=Compare(GraphNodeTypes.BranchIntGe,value.Id,min.Id,6,y);
            var upper=Compare(GraphNodeTypes.BranchIntLe,value.Id,max.Id,7,y);
            var one=Value(result.Id,1,8,y);var exit=Node(GraphNodeTypes.ReturnFunction,3010,y+250);
            Link(entry,order);Link(order,tmp,"true");Chain(tmp,swapMin,swapMax,zero);Link(order,zero,"false");Link(zero,lower);
            Link(lower,upper,"true");Link(lower,exit,"false");Link(upper,one,"true");Link(one,exit);Link(upper,exit,"false");
        }
        // Normalize any nonzero value to true; deliver ALL and ANY results for combining conditions.
        {
            double y=6300;
            var a=Param("GraphRecipeFirst");var b=Param("GraphRecipeSecond");var all=Param("GraphRecipeAll");var any=Param("GraphRecipeAny");
            var entry=Node(GraphNodeTypes.FunctionEntry,40,y);Declare("GraphRecipeLogic","GraphRecipeLogicHelp",entry,[a,b],[all,any]);
            var first=CompareValue(GraphNodeTypes.BranchIntNe,a.Id,0,1,y);
            var anyA=Value(any.Id,1,2,y);var both=CompareValue(GraphNodeTypes.BranchIntNe,b.Id,0,3,y);
            var onlyB=CompareValue(GraphNodeTypes.BranchIntNe,b.Id,0,2,y+250);
            var allOne=Value(all.Id,1,4,y);var anyB=Value(any.Id,1,3,y+250);var exit=Node(GraphNodeTypes.ReturnFunction,1690,y+250);
            Link(entry,first);Link(first,anyA,"true");Link(anyA,both);Link(both,allOne,"true");Link(allOne,exit);Link(both,exit,"false");
            Link(first,onlyB,"false");Link(onlyB,anyB,"true");Link(anyB,exit);Link(onlyB,exit,"false");
        }
        // Division returns an explicit validity flag rather than executing an invalid divide or overflowing.
        {
            double y=7100;
            var dividend=Param("GraphRecipeDividend");var divisor=Param("GraphRecipeDivisor",1);var quotient=Param("GraphRecipeQuotient");
            var remainder=Param("GraphRecipeRemainder");var valid=Param("GraphRecipeValid");
            var entry=Node(GraphNodeTypes.FunctionEntry,40,y);Declare("GraphRecipeSafeDivide","GraphRecipeSafeDivideHelp",entry,[dividend,divisor],[quotient,remainder,valid]);
            var nonzero=CompareValue(GraphNodeTypes.BranchIntNe,divisor.Id,0,1,y);
            var minimum=CompareValue(GraphNodeTypes.BranchIntEq,dividend.Id,int.MinValue,2,y);
            var minusOne=CompareValue(GraphNodeTypes.BranchIntEq,divisor.Id,-1,3,y+250);
            var copyQ=Set(quotient.Id,dividend.Id,4,y);var divide=Arithmetic(GraphNodeTypes.DivideInt,quotient.Id,divisor.Id,5,y);
            var copyR=Set(remainder.Id,dividend.Id,6,y);var modulo=Arithmetic(GraphNodeTypes.ModuloInt,remainder.Id,divisor.Id,7,y);
            var ok=Value(valid.Id,1,8,y);var exit=Node(GraphNodeTypes.ReturnFunction,3010,y+250);
            Link(entry,nonzero);Link(nonzero,minimum,"true");Link(nonzero,exit,"false");Link(minimum,minusOne,"true");Link(minimum,copyQ,"false");
            Link(minusOne,exit,"true");Link(minusOne,copyQ,"false");Chain(copyQ,divide,copyR,modulo,ok,exit);
        }
        // Generic purchase/spend: never subtract a negative amount or reduce an insufficient balance.
        {
            double y=7900;
            var stock=Param("GraphRecipeStock");var cost=Param("GraphRecipeCost",1);var remaining=Param("GraphRecipeRemaining");var paid=Param("GraphRecipePaid");
            var entry=Node(GraphNodeTypes.FunctionEntry,40,y);Declare("GraphRecipeSpend","GraphRecipeSpendHelp",entry,[stock,cost],[remaining,paid]);
            var copy=Set(remaining.Id,stock.Id,1,y);var nonnegative=CompareValue(GraphNodeTypes.BranchIntGe,cost.Id,0,2,y);
            var enough=Compare(GraphNodeTypes.BranchIntGe,stock.Id,cost.Id,3,y);
            var subtract=Arithmetic(GraphNodeTypes.SubtractInt,remaining.Id,cost.Id,4,y);var ok=Value(paid.Id,1,5,y);
            var exit=Node(GraphNodeTypes.ReturnFunction,2020,y+250);
            Chain(entry,copy,nonnegative);Link(nonnegative,enough,"true");Link(nonnegative,exit,"false");
            Link(enough,subtract,"true");Link(enough,exit,"false");Chain(subtract,ok,exit);
        }
        // Saturating addition: compare to an overflow-safe boundary before the actual sum.
        {
            double y=8700;
            var a=Param("GraphRecipeFirst");var b=Param("GraphRecipeSecond");var result=Param("GraphRecipeResult");
            var entry=Node(GraphNodeTypes.FunctionEntry,40,y);Declare("GraphRecipeSaturatingAdd","GraphRecipeSaturatingAddHelp",entry,[a,b],[result]);
            var positive=CompareValue(GraphNodeTypes.BranchIntGt,b.Id,0,1,y);
            var max=Value(result.Id,int.MaxValue,2,y);var min=Value(result.Id,int.MinValue,2,y+600);
            var upper=Arithmetic(GraphNodeTypes.SubtractInt,result.Id,b.Id,3,y);var lower=Arithmetic(GraphNodeTypes.SubtractInt,result.Id,b.Id,3,y+600);
            var above=Compare(GraphNodeTypes.BranchIntGt,a.Id,result.Id,4,y);var below=Compare(GraphNodeTypes.BranchIntLt,a.Id,result.Id,4,y+600);
            var high=Value(result.Id,int.MaxValue,5,y);var low=Value(result.Id,int.MinValue,5,y+600);
            var copy=Set(result.Id,a.Id,5,y+300);var add=Arithmetic(GraphNodeTypes.AddInt,result.Id,b.Id,6,y+300);var exit=Node(GraphNodeTypes.ReturnFunction,2350,y+300);
            Link(entry,positive);Link(positive,max,"true");Link(positive,min,"false");Chain(max,upper,above);Chain(min,lower,below);
            Link(above,high,"true");Link(high,exit);Link(below,low,"true");Link(low,exit);
            Link(above,copy,"false");Link(below,copy,"false");Chain(copy,add,exit);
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
