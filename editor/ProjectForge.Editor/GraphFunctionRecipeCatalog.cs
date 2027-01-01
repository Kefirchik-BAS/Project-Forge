using System.Text.Json;
using ProjectForge.VisualLogic;

namespace ProjectForge.Editor;

/// <summary>Editable, parameter-only starter functions. They are ordinary graph declarations, not special engine operations.</summary>
internal static class GraphFunctionRecipeCatalog
{
    internal enum Group { Basic, Resources, States, Motion, Progression, Interface, Character, Commerce, Decisions, Spatial, Timing, Numbers }
    /// <summary>One expected total for the whole ready-function library and its window regression.</summary>
    internal const int TotalReadyFunctionCount=78;
    /// <summary>Build a verified catalog graph; each function is imported through the same portable closure path as a saved scene.</summary>
    internal static GraphDocument Create()=>CreateCore(Group.Basic);

    /// <summary>A separate library group avoids imposing a graph's function count on the entire catalog.</summary>
    internal static GraphDocument CreateGameplay()=>CreateCore(Group.Resources);

    /// <summary>State transitions, timers and edge detection, independently importable.</summary>
    internal static GraphDocument CreateStates()=>CreateCore(Group.States);

    /// <summary>Movement and input helpers, independently importable with ordinary integer graph nodes.</summary>
    internal static GraphDocument CreateMotion()=>CreateCore(Group.Motion);

    /// <summary>Progression, claim flags, rewards, crafting and inventory arithmetic as independent editable functions.</summary>
    internal static GraphDocument CreateProgression()=>CreateCore(Group.Progression);

    /// <summary>List, inventory grid and page navigation as reusable ordinary graph functions.</summary>
    internal static GraphDocument CreateInterface()=>CreateCore(Group.Interface);

    /// <summary>Reusable integer character status and temporary-effect helpers.</summary>
    internal static GraphDocument CreateCharacter()=>CreateCore(Group.Character);

    /// <summary>Shop and inventory arithmetic with checked integer bounds and editable outputs.</summary>
    internal static GraphDocument CreateCommerce()=>CreateCore(Group.Commerce);

    /// <summary>Reusable multicondition decisions and state flags, with no scene dependencies.</summary>
    internal static GraphDocument CreateDecisions()=>CreateCore(Group.Decisions);

    /// <summary>Integer-space and grid utilities without scene or renderer dependencies.</summary>
    internal static GraphDocument CreateSpatial()=>CreateCore(Group.Spatial);

    /// <summary>Time, animation and periodic-state arithmetic at a caller-selected tick rate.</summary>
    internal static GraphDocument CreateTiming()=>CreateCore(Group.Timing);

    /// <summary>Checked integer arithmetic and fair distribution for reusable game parameters.</summary>
    internal static GraphDocument CreateNumbers()=>CreateCore(Group.Numbers);

    internal sealed record Snapshot(GraphDocument Document,IReadOnlyDictionary<Guid,string> Keys);
    /// <summary>Expose language-independent catalog keys without making runtime function IDs permanent or changing package remapping.</summary>
    internal static Snapshot CreateSnapshot(Group group)
    {
        var keys=new Dictionary<Guid,string>();
        var graph=CreateCore(group,keys);
        if(keys.Count!=graph.Functions.Length||keys.Values.Any(key=>!ValidStableKey(key))||
            keys.Values.Distinct(StringComparer.Ordinal).Count()!=keys.Count)
            throw new InvalidDataException(EditorLocalization.Get("GraphReadyDuplicateKey"));
        return new(graph,keys);
    }
    /// <summary>Only bounded catalog labels are stored in local preferences. A key is used only when present in an actual source snapshot.</summary>
    internal static bool ValidStableKey(string? key)=>key is {Length:>11 and <=100}&&
        key.StartsWith("GraphRecipe",StringComparison.Ordinal)&&key.All(char.IsAsciiLetterOrDigit);

    private static GraphDocument CreateCore(Group group,Dictionary<Guid,string>? keys=null)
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
            functions.Add(function);notes.Add(entry.Id,T(description));keys?.Add(function.Id,name);return function;
        }
        GraphNode Set(Guid destination,Guid source,int column,double row)=>Node(GraphNodeTypes.SetInt,40+column*330,row,
            ("variable_id",destination),("operand_variable_id",source));
        GraphNode Value(Guid destination,int value,int column,double row)=>Node(GraphNodeTypes.SetInt,40+column*330,row,
            ("variable_id",destination),("value",value));
        GraphNode Compare(string type,Guid first,Guid second,int column,double row)=>Node(type,40+column*330,row,
            ("variable_id",first),("operand_variable_id",second));
        GraphNode CompareValue(string type,Guid first,int second,int column,double row)=>Node(type,40+column*330,row,
            ("variable_id",first),("value",second));

        GraphNode Arithmetic(string type,Guid destination,Guid operand,int column,double row)=>Node(type,40+column*330,row,
            ("variable_id",destination),("operand_variable_id",operand));
        GraphNode ArithmeticValue(string type,Guid destination,int operand,int column,double row)=>Node(type,40+column*330,row,
            ("variable_id",destination),("value",operand));
        void Chain(params GraphNode[] path)
        {
            for(int i=1;i<path.Length;i++)Link(path[i-1],path[i]);
        }
        if(group==Group.Basic)
        {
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

        }
        else if(group==Group.Resources)
        {
            // Valid stock and amount only. Compute free capacity before adding, so Int32 addition is safe.
            {
                double y=400;
                GraphFunctionParameter stock=Param("GraphRecipeStock"),amount=Param("GraphRecipeAmount",1),capacity=Param("GraphRecipeCapacity",100);
                GraphFunctionParameter total=Param("GraphRecipeTotal"),added=Param("GraphRecipeAdded"),unused=Param("GraphRecipeUnused");
                GraphNode entry=Node(GraphNodeTypes.FunctionEntry,40,y);Declare("GraphRecipeCollect","GraphRecipeCollectHelp",entry,[stock,amount,capacity],[total,added,unused]);
                GraphNode copy=Set(total.Id,stock.Id,1,y);GraphNode offered=Set(unused.Id,amount.Id,2,y);
                GraphNode positive=CompareValue(GraphNodeTypes.BranchIntGe,amount.Id,0,3,y),stockValid=CompareValue(GraphNodeTypes.BranchIntGe,stock.Id,0,4,y);
                GraphNode fits=Compare(GraphNodeTypes.BranchIntLe,stock.Id,capacity.Id,5,y);
                GraphNode free=Set(added.Id,capacity.Id,6,y),subtract=Arithmetic(GraphNodeTypes.SubtractInt,added.Id,stock.Id,7,y);
                GraphNode smaller=Compare(GraphNodeTypes.BranchIntLt,amount.Id,added.Id,8,y),choose=Set(added.Id,amount.Id,9,y+250);
                GraphNode increase=Arithmetic(GraphNodeTypes.AddInt,total.Id,added.Id,10,y),rest=Arithmetic(GraphNodeTypes.SubtractInt,unused.Id,added.Id,11,y);
                GraphNode exit=Node(GraphNodeTypes.ReturnFunction,40+12*330,y+250);
                Chain(entry,copy,offered,positive);Link(positive,stockValid,"true");Link(positive,exit,"false");
                Link(stockValid,fits,"true");Link(stockValid,exit,"false");Link(fits,free,"true");Link(fits,exit,"false");
                Chain(free,subtract,smaller);Link(smaller,choose,"true");Link(smaller,increase,"false");Chain(choose,increase,rest,exit);
            }
            // Partial loss (health, energy, durability): never go below zero and expose exact applied amount.
            {
                double y=1300;
                GraphFunctionParameter stock=Param("GraphRecipeStock"),amount=Param("GraphRecipeAmount",1),remaining=Param("GraphRecipeRemaining"),applied=Param("GraphRecipeApplied"),empty=Param("GraphRecipeEmpty");
                GraphNode entry=Node(GraphNodeTypes.FunctionEntry,40,y);Declare("GraphRecipeLoss","GraphRecipeLossHelp",entry,[stock,amount],[remaining,applied,empty]);
                GraphNode copy=Set(remaining.Id,stock.Id,1,y);GraphNode valid=CompareValue(GraphNodeTypes.BranchIntGe,stock.Id,0,2,y);
                GraphNode nonnegative=CompareValue(GraphNodeTypes.BranchIntGe,amount.Id,0,3,y);
                GraphNode enough=Compare(GraphNodeTypes.BranchIntGe,stock.Id,amount.Id,4,y);
                GraphNode requested=Set(applied.Id,amount.Id,5,y),available=Set(applied.Id,stock.Id,5,y+250);
                GraphNode subtract=Arithmetic(GraphNodeTypes.SubtractInt,remaining.Id,applied.Id,6,y);
                GraphNode zero=CompareValue(GraphNodeTypes.BranchIntEq,remaining.Id,0,7,y),flag=Value(empty.Id,1,8,y);
                GraphNode exit=Node(GraphNodeTypes.ReturnFunction,3010,y+250);
                Chain(entry,copy,valid);Link(valid,nonnegative,"true");Link(valid,exit,"false");Link(nonnegative,enough,"true");Link(nonnegative,zero,"false");
                Link(enough,requested,"true");Link(enough,available,"false");Link(requested,subtract);Link(available,subtract);Link(subtract,zero);
                Link(zero,flag,"true");Link(zero,exit,"false");Link(flag,exit);
            }
            // Consume a cost from a primary reserve first, then a secondary one; reveal any unmet remainder.
            {
                double y=2100;
                GraphFunctionParameter primary=Param("GraphRecipePrimary"),secondary=Param("GraphRecipeSecondary"),cost=Param("GraphRecipeCost",1);
                GraphFunctionParameter leftA=Param("GraphRecipePrimaryLeft"),leftB=Param("GraphRecipeSecondaryLeft"),unmet=Param("GraphRecipeUnmet");
                GraphNode entry=Node(GraphNodeTypes.FunctionEntry,40,y);Declare("GraphRecipeSplitCost","GraphRecipeSplitCostHelp",entry,[primary,secondary,cost],[leftA,leftB,unmet]);
                GraphNode copyA=Set(leftA.Id,primary.Id,1,y),copyB=Set(leftB.Id,secondary.Id,2,y),copyCost=Set(unmet.Id,cost.Id,3,y);
                GraphNode va=CompareValue(GraphNodeTypes.BranchIntGe,primary.Id,0,4,y),vb=CompareValue(GraphNodeTypes.BranchIntGe,secondary.Id,0,5,y),vc=CompareValue(GraphNodeTypes.BranchIntGe,cost.Id,0,6,y);
                GraphNode enoughA=Compare(GraphNodeTypes.BranchIntGe,primary.Id,cost.Id,7,y);
                GraphNode payA=Arithmetic(GraphNodeTypes.SubtractInt,leftA.Id,cost.Id,8,y),zero=Value(unmet.Id,0,9,y);
                GraphNode useA=Arithmetic(GraphNodeTypes.SubtractInt,unmet.Id,primary.Id,8,y+250),emptyA=Value(leftA.Id,0,9,y+250);
                GraphNode enoughB=Compare(GraphNodeTypes.BranchIntGe,secondary.Id,unmet.Id,10,y+250);
                GraphNode payB=Arithmetic(GraphNodeTypes.SubtractInt,leftB.Id,unmet.Id,11,y+250);
                GraphNode useB=Arithmetic(GraphNodeTypes.SubtractInt,unmet.Id,secondary.Id,11,y+500),emptyB=Value(leftB.Id,0,12,y+500);
                GraphNode exit=Node(GraphNodeTypes.ReturnFunction,40+13*330,y+250);
                Chain(entry,copyA,copyB,copyCost,va);Link(va,vb,"true");Link(vb,vc,"true");Link(vc,enoughA,"true");
                Link(va,exit,"false");Link(vb,exit,"false");Link(vc,exit,"false");Link(enoughA,payA,"true");Chain(payA,zero,exit);
                Link(enoughA,useA,"false");Chain(useA,emptyA,enoughB);Link(enoughB,payB,"true");Link(payB,zero);
                Link(enoughB,useB,"false");Chain(useB,emptyB,exit);
            }
            // Completion check supports quests, construction, capture points and cooldowns without division.
            {
                double y=3000;
                GraphFunctionParameter current=Param("GraphRecipeProgress"),goal=Param("GraphRecipeGoal",100),remaining=Param("GraphRecipeRemaining"),complete=Param("GraphRecipeComplete");
                GraphNode entry=Node(GraphNodeTypes.FunctionEntry,40,y);Declare("GraphRecipeGoalStatus","GraphRecipeGoalStatusHelp",entry,[current,goal],[remaining,complete]);
                GraphNode normal=CompareValue(GraphNodeTypes.BranchIntGe,current.Id,0,1,y),normalize=Value(current.Id,0,2,y+250);
                GraphNode done=Compare(GraphNodeTypes.BranchIntGe,current.Id,goal.Id,3,y),yes=Value(complete.Id,1,4,y);
                GraphNode copy=Set(remaining.Id,goal.Id,4,y+250),subtract=Arithmetic(GraphNodeTypes.SubtractInt,remaining.Id,current.Id,5,y+250);
                GraphNode exit=Node(GraphNodeTypes.ReturnFunction,2020,y);
                Link(entry,normal);Link(normal,done,"true");Link(normal,normalize,"false");Link(normalize,done);
                Link(done,yes,"true");Link(done,copy,"false");Chain(yes,exit);Chain(copy,subtract,exit);
            }
            // Atomic conversion: spend a price and grant a reward only if both resource bounds permit it.
            {
                double y=3800;
                GraphFunctionParameter stock=Param("GraphRecipeStock"),cost=Param("GraphRecipeCost",1),inventory=Param("GraphRecipeInventory"),reward=Param("GraphRecipeReward",1),capacity=Param("GraphRecipeCapacity",100);
                GraphFunctionParameter balance=Param("GraphRecipeRemaining"),total=Param("GraphRecipeTotal"),paid=Param("GraphRecipePaid");
                GraphNode entry=Node(GraphNodeTypes.FunctionEntry,40,y);Declare("GraphRecipeExchange","GraphRecipeExchangeHelp",entry,[stock,cost,inventory,reward,capacity],[balance,total,paid]);
                GraphNode copyA=Set(balance.Id,stock.Id,1,y),copyB=Set(total.Id,inventory.Id,2,y);
                GraphNode price=CompareValue(GraphNodeTypes.BranchIntGe,cost.Id,0,3,y),enough=Compare(GraphNodeTypes.BranchIntGe,stock.Id,cost.Id,4,y);
                GraphNode validReward=CompareValue(GraphNodeTypes.BranchIntGe,reward.Id,0,5,y),validInventory=CompareValue(GraphNodeTypes.BranchIntGe,inventory.Id,0,6,y),fits=Compare(GraphNodeTypes.BranchIntGe,capacity.Id,inventory.Id,7,y);
                GraphNode free=Arithmetic(GraphNodeTypes.SubtractInt,capacity.Id,inventory.Id,8,y),hasRoom=Compare(GraphNodeTypes.BranchIntGe,capacity.Id,reward.Id,9,y);
                GraphNode spend=Arithmetic(GraphNodeTypes.SubtractInt,balance.Id,cost.Id,10,y),grant=Arithmetic(GraphNodeTypes.AddInt,total.Id,reward.Id,11,y),ok=Value(paid.Id,1,12,y);
                GraphNode exit=Node(GraphNodeTypes.ReturnFunction,40+13*330,y+250);
                Chain(entry,copyA,copyB,price);Link(price,enough,"true");Link(enough,validReward,"true");Link(validReward,validInventory,"true");
                Link(validInventory,fits,"true");Link(fits,free,"true");Chain(free,hasRoom);Link(hasRoom,spend,"true");Chain(spend,grant,ok,exit);
                foreach(var branch in new[]{price,enough,validReward,validInventory,fits,hasRoom}) Link(branch,exit,"false");
            }
            // Crossing an upward threshold once; optionally reuse the flag as a condition in a rule.
            {
                double y=4600;
                GraphFunctionParameter previous=Param("GraphRecipePrevious"),current=Param("GraphRecipeProgress"),threshold=Param("GraphRecipeThreshold",1),crossed=Param("GraphRecipeCrossed");
                GraphNode entry=Node(GraphNodeTypes.FunctionEntry,40,y);Declare("GraphRecipeCrossUp","GraphRecipeCrossUpHelp",entry,[previous,current,threshold],[crossed]);
                GraphNode below=Compare(GraphNodeTypes.BranchIntLt,previous.Id,threshold.Id,1,y),now=Compare(GraphNodeTypes.BranchIntGe,current.Id,threshold.Id,2,y);
                GraphNode yes=Value(crossed.Id,1,3,y),exit=Node(GraphNodeTypes.ReturnFunction,1360,y);
                Link(entry,below);Link(below,now,"true");Link(below,exit,"false");Link(now,yes,"true");Link(now,exit,"false");Link(yes,exit);
            }
        }

        else if(group==Group.States)
        {
            // Compare-and-transition: an event may change its current state only from the expected origin.
            {
                double y=400;
                GraphFunctionParameter current=Param("GraphRecipeState"),expected=Param("GraphRecipeExpectedState"),next=Param("GraphRecipeNextState",1),result=Param("GraphRecipeResult"),changed=Param("GraphRecipeChanged");
                var entry=Node(GraphNodeTypes.FunctionEntry,40,y);Declare("GraphRecipeTransition","GraphRecipeTransitionHelp",entry,[current,expected,next],[result,changed]);
                var copy=Set(result.Id,current.Id,1,y);var matches=Compare(GraphNodeTypes.BranchIntEq,current.Id,expected.Id,2,y);
                var differs=Compare(GraphNodeTypes.BranchIntNe,current.Id,next.Id,3,y);
                var advance=Set(result.Id,next.Id,4,y);var flag=Value(changed.Id,1,5,y);var exit=Node(GraphNodeTypes.ReturnFunction,2020,y+250);
                Chain(entry,copy,matches);Link(matches,differs,"true");Link(matches,exit,"false");
                Link(differs,advance,"true");Link(differs,exit,"false");Chain(advance,flag,exit);
            }
            // Advance one state in a zero-based sequence, normalizing an invalid current state to zero.
            {
                double y=1200;
                GraphFunctionParameter current=Param("GraphRecipeState"),count=Param("GraphRecipeCount",3),result=Param("GraphRecipeResult");
                var entry=Node(GraphNodeTypes.FunctionEntry,40,y);Declare("GraphRecipeCycleState","GraphRecipeCycleStateHelp",entry,[current,count],[result]);
                var countValid=CompareValue(GraphNodeTypes.BranchIntGt,count.Id,0,1,y);
                var floor=CompareValue(GraphNodeTypes.BranchIntGe,current.Id,0,2,y);
                var last=ArithmeticValue(GraphNodeTypes.SubtractInt,count.Id,1,3,y);
                var before=Compare(GraphNodeTypes.BranchIntLt,current.Id,count.Id,4,y);
                var copy=Set(result.Id,current.Id,5,y);var increment=ArithmeticValue(GraphNodeTypes.AddInt,result.Id,1,6,y);
                var exit=Node(GraphNodeTypes.ReturnFunction,2350,y+250);
                Link(entry,countValid);Link(countValid,floor,"true");Link(countValid,exit,"false");
                Link(floor,last,"true");Link(floor,exit,"false");Link(last,before);Link(before,copy,"true");Link(before,exit,"false");Chain(copy,increment,exit);
            }
            // A tick-based cooldown never becomes negative; negative elapsed time is ignored.
            {
                double y=2000;
                GraphFunctionParameter remaining=Param("GraphRecipeRemaining"),elapsed=Param("GraphRecipeElapsed",1),result=Param("GraphRecipeResult"),ready=Param("GraphRecipeReady");
                var entry=Node(GraphNodeTypes.FunctionEntry,40,y);Declare("GraphRecipeCooldown","GraphRecipeCooldownHelp",entry,[remaining,elapsed],[result,ready]);
                var positive=CompareValue(GraphNodeTypes.BranchIntGt,remaining.Id,0,1,y);
                var elapsedPositive=CompareValue(GraphNodeTypes.BranchIntGt,elapsed.Id,0,2,y);
                var done=Compare(GraphNodeTypes.BranchIntGe,elapsed.Id,remaining.Id,3,y);
                var copy=Set(result.Id,remaining.Id,4,y+250);var subtract=Arithmetic(GraphNodeTypes.SubtractInt,result.Id,elapsed.Id,5,y+250);
                var keep=Set(result.Id,remaining.Id,3,y+500);var flag=Value(ready.Id,1,5,y);var exit=Node(GraphNodeTypes.ReturnFunction,2350,y+250);
                Link(entry,positive);Link(positive,elapsedPositive,"true");Link(positive,flag,"false");
                Link(elapsedPositive,done,"true");Link(elapsedPositive,keep,"false");Link(keep,exit);
                Link(done,flag,"true");Link(done,copy,"false");Chain(copy,subtract,exit);Link(flag,exit);
            }
            // Stable threshold switch: normalize reversed bounds, keep the old state inside the band.
            {
                double y=3000;
                GraphFunctionParameter previous=Param("GraphRecipePrevious"),value=Param("GraphRecipeValue"),low=Param("GraphRecipeMinimum"),high=Param("GraphRecipeMaximum",100),result=Param("GraphRecipeResult");
                var entry=Node(GraphNodeTypes.FunctionEntry,40,y);Declare("GraphRecipeHysteresis","GraphRecipeHysteresisHelp",entry,[previous,value,low,high],[result]);
                var order=Compare(GraphNodeTypes.BranchIntGt,low.Id,high.Id,1,y);
                var tmp=Set(result.Id,low.Id,2,y+250);var swapLow=Set(low.Id,high.Id,3,y+250);var swapHigh=Set(high.Id,result.Id,4,y+250);
                var upper=Compare(GraphNodeTypes.BranchIntGe,value.Id,high.Id,5,y);
                var lower=Compare(GraphNodeTypes.BranchIntLe,value.Id,low.Id,6,y+250);
                var wasOn=CompareValue(GraphNodeTypes.BranchIntNe,previous.Id,0,7,y+500);
                var on=Value(result.Id,1,8,y);var off=Value(result.Id,0,8,y+500);var exit=Node(GraphNodeTypes.ReturnFunction,3010,y+250);
                Link(entry,order);Link(order,tmp,"true");Chain(tmp,swapLow,swapHigh,upper);Link(order,upper,"false");
                Link(upper,on,"true");Link(upper,lower,"false");Link(lower,off,"true");Link(lower,wasOn,"false");
                Link(wasOn,on,"true");Link(wasOn,off,"false");Link(on,exit);Link(off,exit);
            }
            // Boolean edge detection normalizes nonzero values, so changes between two nonzero values are not edges.
            {
                double y=3900;
                GraphFunctionParameter previous=Param("GraphRecipePrevious"),current=Param("GraphRecipeState"),rise=Param("GraphRecipeRising"),fall=Param("GraphRecipeFalling"),changed=Param("GraphRecipeChanged");
                var entry=Node(GraphNodeTypes.FunctionEntry,40,y);Declare("GraphRecipeEdges","GraphRecipeEdgesHelp",entry,[previous,current],[rise,fall,changed]);
                var wasOn=CompareValue(GraphNodeTypes.BranchIntNe,previous.Id,0,1,y);
                var nowOff=CompareValue(GraphNodeTypes.BranchIntEq,current.Id,0,2,y);var nowOn=CompareValue(GraphNodeTypes.BranchIntNe,current.Id,0,2,y+250);
                var down=Value(fall.Id,1,3,y);var up=Value(rise.Id,1,3,y+250);var flag=Value(changed.Id,1,4,y+250);var exit=Node(GraphNodeTypes.ReturnFunction,1690,y+250);
                Link(entry,wasOn);Link(wasOn,nowOff,"true");Link(wasOn,nowOn,"false");
                Link(nowOff,down,"true");Link(nowOn,up,"true");Link(nowOff,exit,"false");Link(nowOn,exit,"false");
                Link(down,flag);Link(up,flag);Link(flag,exit);
            }
            // Downward crossing complements the resource group's upward crossing.
            {
                double y=4700;
                GraphFunctionParameter previous=Param("GraphRecipePrevious"),current=Param("GraphRecipeProgress"),threshold=Param("GraphRecipeThreshold",1),crossed=Param("GraphRecipeCrossed");
                var entry=Node(GraphNodeTypes.FunctionEntry,40,y);Declare("GraphRecipeCrossDown","GraphRecipeCrossDownHelp",entry,[previous,current,threshold],[crossed]);
                var above=Compare(GraphNodeTypes.BranchIntGt,previous.Id,threshold.Id,1,y);
                var now=Compare(GraphNodeTypes.BranchIntLe,current.Id,threshold.Id,2,y);var yes=Value(crossed.Id,1,3,y);var exit=Node(GraphNodeTypes.ReturnFunction,1360,y);
                Link(entry,above);Link(above,now,"true");Link(above,exit,"false");Link(now,yes,"true");Link(now,exit,"false");Link(yes,exit);
            }
        }

        else if(group==Group.Motion)
        {
            // Opposing nonzero input flags cancel; a non-positive speed is always zero.
            {
                double y=400;
                GraphFunctionParameter negative=Param("GraphRecipeNegativeInput"),positive=Param("GraphRecipePositiveInput"),speed=Param("GraphRecipeSpeed",10),result=Param("GraphRecipeResult");
                GraphNode entry=Node(GraphNodeTypes.FunctionEntry,40,y);Declare("GraphRecipeAxis","GraphRecipeAxisHelp",entry,[negative,positive,speed],[result]);
                GraphNode valid=CompareValue(GraphNodeTypes.BranchIntGt,speed.Id,0,1,y),neg=CompareValue(GraphNodeTypes.BranchIntNe,negative.Id,0,2,y);
                GraphNode posWith=CompareValue(GraphNodeTypes.BranchIntNe,positive.Id,0,3,y),posWithout=CompareValue(GraphNodeTypes.BranchIntNe,positive.Id,0,3,y+250);
                GraphNode reverse=Arithmetic(GraphNodeTypes.SubtractInt,result.Id,speed.Id,4,y),forward=Set(result.Id,speed.Id,4,y+250);
                GraphNode exit=Node(GraphNodeTypes.ReturnFunction,1690,y+250);
                Link(entry,valid);Link(valid,exit,"false");Link(valid,neg,"true");Link(neg,posWith,"true");Link(neg,posWithout,"false");
                Link(posWith,exit,"true");Link(posWith,reverse,"false");Link(posWithout,forward,"true");Link(posWithout,exit,"false");Link(reverse,exit);Link(forward,exit);
            }
            // Move a bounded positive step toward the target; test the arithmetic bound before adding/subtracting.
            {
                double y=1100;
                GraphFunctionParameter current=Param("GraphRecipeValue"),target=Param("GraphRecipeTarget"),step=Param("GraphRecipeStep",1),result=Param("GraphRecipeResult");
                GraphNode entry=Node(GraphNodeTypes.FunctionEntry,40,y);Declare("GraphRecipeApproach","GraphRecipeApproachHelp",entry,[current,target,step],[result]);
                GraphNode init=Set(result.Id,current.Id,1,y),valid=CompareValue(GraphNodeTypes.BranchIntGt,step.Id,0,2,y);
                GraphNode below=Compare(GraphNodeTypes.BranchIntLt,current.Id,target.Id,3,y),above=Compare(GraphNodeTypes.BranchIntGt,current.Id,target.Id,4,y+500);
                GraphNode max=Value(result.Id,int.MaxValue,4,y),maxStep=Arithmetic(GraphNodeTypes.SubtractInt,result.Id,step.Id,5,y);
                GraphNode over=Compare(GraphNodeTypes.BranchIntGt,current.Id,result.Id,6,y),copyUp=Set(result.Id,current.Id,7,y+250),add=Arithmetic(GraphNodeTypes.AddInt,result.Id,step.Id,8,y+250);
                GraphNode crossedUp=Compare(GraphNodeTypes.BranchIntGe,result.Id,target.Id,9,y+250);
                GraphNode min=Value(result.Id,int.MinValue,5,y+500),minStep=Arithmetic(GraphNodeTypes.AddInt,result.Id,step.Id,6,y+500);
                GraphNode under=Compare(GraphNodeTypes.BranchIntLt,current.Id,result.Id,7,y+500),copyDown=Set(result.Id,current.Id,8,y+500),sub=Arithmetic(GraphNodeTypes.SubtractInt,result.Id,step.Id,9,y+500);
                GraphNode crossedDown=Compare(GraphNodeTypes.BranchIntLe,result.Id,target.Id,10,y+500);
                GraphNode snap=Set(result.Id,target.Id,11,y),exit=Node(GraphNodeTypes.ReturnFunction,4000,y+250);
                Chain(entry,init,valid);Link(valid,exit,"false");Link(valid,below,"true");Link(below,max,"true");Chain(max,maxStep,over);
                Link(over,snap,"true");Link(over,copyUp,"false");Chain(copyUp,add,crossedUp);Link(crossedUp,snap,"true");Link(crossedUp,exit,"false");
                Link(below,above,"false");Link(above,exit,"false");Link(above,min,"true");Chain(min,minStep,under);
                Link(under,snap,"true");Link(under,copyDown,"false");Chain(copyDown,sub,crossedDown);Link(crossedDown,snap,"true");Link(crossedDown,exit,"false");Link(snap,exit);
            }
            // Inclusive symmetric deadzone, with no absolute-value overflow for Int32.MinValue.
            {
                double y=2200;
                GraphFunctionParameter value=Param("GraphRecipeValue"),threshold=Param("GraphRecipeThreshold",2),result=Param("GraphRecipeResult");
                GraphNode entry=Node(GraphNodeTypes.FunctionEntry,40,y);Declare("GraphRecipeDeadzone","GraphRecipeDeadzoneHelp",entry,[value,threshold],[result]);
                GraphNode valid=CompareValue(GraphNodeTypes.BranchIntGt,threshold.Id,0,1,y),above=Compare(GraphNodeTypes.BranchIntGt,value.Id,threshold.Id,2,y);
                GraphNode negate=ArithmeticValue(GraphNodeTypes.MultiplyInt,threshold.Id,-1,3,y+250),below=Compare(GraphNodeTypes.BranchIntLt,value.Id,threshold.Id,4,y+250);
                GraphNode keep=Set(result.Id,value.Id,5,y),exit=Node(GraphNodeTypes.ReturnFunction,2020,y+250);
                Link(entry,valid);Link(valid,above,"true");Link(valid,keep,"false");Link(above,keep,"true");Link(above,negate,"false");Chain(negate,below);
                Link(below,keep,"true");Link(below,exit,"false");Link(keep,exit);
            }
            // Advance in [0,count-1] and reverse at either endpoint, without repeating the endpoint.
            {
                double y=3000;
                GraphFunctionParameter current=Param("GraphRecipeIndex"),count=Param("GraphRecipeCount",4),direction=Param("GraphRecipeDirection",1);
                GraphFunctionParameter result=Param("GraphRecipeResult"),nextDirection=Param("GraphRecipeNextDirection");
                GraphNode entry=Node(GraphNodeTypes.FunctionEntry,40,y);Declare("GraphRecipePingPong","GraphRecipePingPongHelp",entry,[current,count,direction],[result,nextDirection]);
                GraphNode initDirection=Value(nextDirection.Id,1,1,y),valid=CompareValue(GraphNodeTypes.BranchIntGt,count.Id,1,2,y);
                GraphNode last=ArithmeticValue(GraphNodeTypes.SubtractInt,count.Id,1,3,y),nonnegative=CompareValue(GraphNodeTypes.BranchIntGe,current.Id,0,4,y);
                GraphNode floor=Value(current.Id,0,5,y+250),inside=Compare(GraphNodeTypes.BranchIntLe,current.Id,count.Id,6,y),ceiling=Set(current.Id,count.Id,7,y+250);
                GraphNode init=Set(result.Id,current.Id,8,y),forward=CompareValue(GraphNodeTypes.BranchIntGe,direction.Id,0,9,y);
                GraphNode notLast=Compare(GraphNodeTypes.BranchIntLt,current.Id,count.Id,10,y),notFirst=CompareValue(GraphNodeTypes.BranchIntGt,current.Id,0,10,y+500);
                GraphNode up=ArithmeticValue(GraphNodeTypes.AddInt,result.Id,1,11,y),down=ArithmeticValue(GraphNodeTypes.SubtractInt,result.Id,1,11,y+500);
                GraphNode rev=Value(nextDirection.Id,-1,12,y+500),exit=Node(GraphNodeTypes.ReturnFunction,4330,y+250);
                Chain(entry,initDirection,valid);Link(valid,exit,"false");Link(valid,last,"true");Chain(last,nonnegative);
                Link(nonnegative,inside,"true");Link(nonnegative,floor,"false");Link(floor,inside);Link(inside,init,"true");Link(inside,ceiling,"false");Link(ceiling,init);
                Chain(init,forward);Link(forward,notLast,"true");Link(forward,notFirst,"false");
                Link(notLast,up,"true");Link(notLast,down,"false");Link(notFirst,down,"true");Link(notFirst,up,"false");Link(up,exit);Chain(down,rev,exit);
            }
            // Grid snapping toward zero uses only a safe positive divisor and bounded quotient product.
            {
                double y=4100;
                GraphFunctionParameter value=Param("GraphRecipeValue"),grid=Param("GraphRecipeGrid",10),result=Param("GraphRecipeResult");
                GraphNode entry=Node(GraphNodeTypes.FunctionEntry,40,y);Declare("GraphRecipeGridSnap","GraphRecipeGridSnapHelp",entry,[value,grid],[result]);
                GraphNode copy=Set(result.Id,value.Id,1,y),valid=CompareValue(GraphNodeTypes.BranchIntGt,grid.Id,0,2,y);
                GraphNode divide=Arithmetic(GraphNodeTypes.DivideInt,result.Id,grid.Id,3,y),multiply=Arithmetic(GraphNodeTypes.MultiplyInt,result.Id,grid.Id,4,y);
                GraphNode exit=Node(GraphNodeTypes.ReturnFunction,1690,y);
                Chain(entry,copy,valid);Link(valid,divide,"true");Link(valid,exit,"false");Chain(divide,multiply,exit);
            }
            // Inclusive distance tolerance using checked bounds instead of overflowing subtraction.
            {
                double y=4800;
                GraphFunctionParameter value=Param("GraphRecipeValue"),target=Param("GraphRecipeTarget"),tolerance=Param("GraphRecipeTolerance",1),result=Param("GraphRecipeResult");
                GraphNode entry=Node(GraphNodeTypes.FunctionEntry,40,y);Declare("GraphRecipeNear","GraphRecipeNearHelp",entry,[value,target,tolerance],[result]);
                GraphNode valid=CompareValue(GraphNodeTypes.BranchIntGe,tolerance.Id,0,1,y),above=Compare(GraphNodeTypes.BranchIntGe,value.Id,target.Id,2,y);
                GraphNode max=Value(result.Id,int.MaxValue,3,y),maxTol=Arithmetic(GraphNodeTypes.SubtractInt,result.Id,tolerance.Id,4,y);
                GraphNode hi=Compare(GraphNodeTypes.BranchIntGt,target.Id,result.Id,5,y),copyHi=Set(result.Id,target.Id,6,y),upper=Arithmetic(GraphNodeTypes.AddInt,result.Id,tolerance.Id,7,y);
                GraphNode inUpper=Compare(GraphNodeTypes.BranchIntLe,value.Id,result.Id,8,y);
                GraphNode min=Value(result.Id,int.MinValue,3,y+500),minTol=Arithmetic(GraphNodeTypes.AddInt,result.Id,tolerance.Id,4,y+500);
                GraphNode lo=Compare(GraphNodeTypes.BranchIntLt,target.Id,result.Id,5,y+500),copyLo=Set(result.Id,target.Id,6,y+500),lower=Arithmetic(GraphNodeTypes.SubtractInt,result.Id,tolerance.Id,7,y+500);
                GraphNode inLower=Compare(GraphNodeTypes.BranchIntGe,value.Id,result.Id,8,y+500);
                GraphNode yes=Value(result.Id,1,9,y),no=Value(result.Id,0,9,y+500),exit=Node(GraphNodeTypes.ReturnFunction,3340,y+250);
                Link(entry,valid);Link(valid,no,"false");Link(valid,above,"true");Link(above,max,"true");Link(above,min,"false");
                Chain(max,maxTol,hi);Link(hi,yes,"true");Link(hi,copyHi,"false");Chain(copyHi,upper,inUpper);Link(inUpper,yes,"true");Link(inUpper,no,"false");
                Chain(min,minTol,lo);Link(lo,yes,"true");Link(lo,copyLo,"false");Chain(copyLo,lower,inLower);Link(inLower,yes,"true");Link(inLower,no,"false");Link(yes,exit);Link(no,exit);
            }
        }

        else if(group==Group.Progression)
        {
            // Fixed XP thresholds convert accumulated experience into all earned levels, preserving unused XP.
            {
                double y=400;
                GraphFunctionParameter xp=Param("GraphRecipeExperience"),threshold=Param("GraphRecipeXpPerLevel",100);
                GraphFunctionParameter levels=Param("GraphRecipeLevels"),left=Param("GraphRecipeRemaining"),valid=Param("GraphRecipeValid");
                GraphNode entry=Node(GraphNodeTypes.FunctionEntry,40,y);Declare("GraphRecipeExperienceLevels","GraphRecipeExperienceLevelsHelp",entry,[xp,threshold],[levels,left,valid]);
                GraphNode copy=Set(left.Id,xp.Id,1,y),positive=CompareValue(GraphNodeTypes.BranchIntGe,xp.Id,0,2,y),divisor=CompareValue(GraphNodeTypes.BranchIntGt,threshold.Id,0,3,y);
                GraphNode gain=Set(levels.Id,xp.Id,4,y),divide=Arithmetic(GraphNodeTypes.DivideInt,levels.Id,threshold.Id,5,y);
                GraphNode remainder=Arithmetic(GraphNodeTypes.ModuloInt,left.Id,threshold.Id,6,y),ok=Value(valid.Id,1,7,y),exit=Node(GraphNodeTypes.ReturnFunction,2680,y+250);
                Chain(entry,copy,positive);Link(positive,divisor,"true");Link(positive,exit,"false");Link(divisor,gain,"true");Link(divisor,exit,"false");Chain(gain,divide,remainder,ok,exit);
            }
            // An explicit grant signal and normalized claim flag prevent issuing a finished quest reward twice.
            {
                double y=1200;
                GraphFunctionParameter ready=Param("GraphRecipeReady"),claimed=Param("GraphRecipeClaimed"),grant=Param("GraphRecipeGrant"),next=Param("GraphRecipeNextClaimed");
                GraphNode entry=Node(GraphNodeTypes.FunctionEntry,40,y);Declare("GraphRecipeClaimOnce","GraphRecipeClaimOnceHelp",entry,[ready,claimed],[grant,next]);
                GraphNode already=CompareValue(GraphNodeTypes.BranchIntNe,claimed.Id,0,1,y),complete=CompareValue(GraphNodeTypes.BranchIntNe,ready.Id,0,2,y+250);
                GraphNode issue=Value(grant.Id,1,3,y+250),mark=Value(next.Id,1,4,y),exit=Node(GraphNodeTypes.ReturnFunction,1690,y+250);
                Link(entry,already);Link(already,mark,"true");Link(already,complete,"false");Link(complete,issue,"true");Link(complete,exit,"false");Chain(issue,mark,exit);
            }
            // Bound a nonnegative product before multiplication (cap / multiplier), including zero.
            {
                double y=2000;
                GraphFunctionParameter amount=Param("GraphRecipeAmount",1),multiplier=Param("GraphRecipeMultiplier",2),cap=Param("GraphRecipeCapacity",int.MaxValue);
                GraphFunctionParameter result=Param("GraphRecipeTotal"),valid=Param("GraphRecipeValid");
                GraphNode entry=Node(GraphNodeTypes.FunctionEntry,40,y);Declare("GraphRecipeRewardMultiplier","GraphRecipeRewardMultiplierHelp",entry,[amount,multiplier,cap],[result,valid]);
                GraphNode nonnegative=CompareValue(GraphNodeTypes.BranchIntGe,amount.Id,0,1,y),factor=CompareValue(GraphNodeTypes.BranchIntGe,multiplier.Id,0,2,y);
                GraphNode limit=CompareValue(GraphNodeTypes.BranchIntGe,cap.Id,0,3,y),ok=Value(valid.Id,1,4,y),zero=CompareValue(GraphNodeTypes.BranchIntEq,multiplier.Id,0,5,y);
                GraphNode copy=Set(result.Id,cap.Id,6,y),divide=Arithmetic(GraphNodeTypes.DivideInt,result.Id,multiplier.Id,7,y),over=Compare(GraphNodeTypes.BranchIntGt,amount.Id,result.Id,8,y);
                GraphNode saturate=Set(result.Id,cap.Id,9,y),baseValue=Set(result.Id,amount.Id,9,y+250),product=Arithmetic(GraphNodeTypes.MultiplyInt,result.Id,multiplier.Id,10,y+250);
                GraphNode exit=Node(GraphNodeTypes.ReturnFunction,3670,y+500);
                Link(entry,nonnegative);Link(nonnegative,factor,"true");Link(nonnegative,exit,"false");Link(factor,limit,"true");Link(factor,exit,"false");
                Link(limit,ok,"true");Link(limit,exit,"false");Chain(ok,zero);Link(zero,exit,"true");Link(zero,copy,"false");Chain(copy,divide,over);
                Link(over,saturate,"true");Link(saturate,exit);Link(over,baseValue,"false");Chain(baseValue,product,exit);
            }
            // Craft up to the requested count from a stock; product is bounded by the initial balance.
            {
                double y=3000;
                GraphFunctionParameter stock=Param("GraphRecipeStock"),cost=Param("GraphRecipeUnitCost",1),requested=Param("GraphRecipeRequested",1);
                GraphFunctionParameter made=Param("GraphRecipeProduced"),left=Param("GraphRecipeRemaining"),valid=Param("GraphRecipeValid");
                GraphNode entry=Node(GraphNodeTypes.FunctionEntry,40,y);Declare("GraphRecipeBatchCraft","GraphRecipeBatchCraftHelp",entry,[stock,cost,requested],[made,left,valid]);
                GraphNode copy=Set(left.Id,stock.Id,1,y),nonnegative=CompareValue(GraphNodeTypes.BranchIntGe,stock.Id,0,2,y);
                GraphNode unit=CompareValue(GraphNodeTypes.BranchIntGt,cost.Id,0,3,y),request=CompareValue(GraphNodeTypes.BranchIntGe,requested.Id,0,4,y);
                GraphNode count=Set(made.Id,stock.Id,5,y),divide=Arithmetic(GraphNodeTypes.DivideInt,made.Id,cost.Id,6,y);
                GraphNode over=Compare(GraphNodeTypes.BranchIntGt,made.Id,requested.Id,7,y),choose=Set(made.Id,requested.Id,8,y+250);
                GraphNode spend=Arithmetic(GraphNodeTypes.MultiplyInt,cost.Id,made.Id,9,y),rest=Arithmetic(GraphNodeTypes.SubtractInt,left.Id,cost.Id,10,y),ok=Value(valid.Id,1,11,y);
                GraphNode exit=Node(GraphNodeTypes.ReturnFunction,4000,y+250);
                Chain(entry,copy,nonnegative);Link(nonnegative,unit,"true");Link(nonnegative,exit,"false");Link(unit,request,"true");Link(unit,exit,"false");
                Link(request,count,"true");Link(request,exit,"false");Chain(count,divide,over);Link(over,choose,"true");Link(over,spend,"false");Chain(choose,spend);Chain(spend,rest,ok,exit);
            }
            // Exact floored percentage discount via quotient and remainder (never multiply the full price).
            {
                double y=4100;
                GraphFunctionParameter price=Param("GraphRecipePrice",100),percent=Param("GraphRecipePercent",10);
                GraphFunctionParameter final=Param("GraphRecipeFinalPrice"),discount=Param("GraphRecipeDiscountAmount"),valid=Param("GraphRecipeValid");
                GraphNode entry=Node(GraphNodeTypes.FunctionEntry,40,y);Declare("GraphRecipePriceDiscount","GraphRecipePriceDiscountHelp",entry,[price,percent],[final,discount,valid]);
                GraphNode init=Set(final.Id,price.Id,1,y),nonnegative=CompareValue(GraphNodeTypes.BranchIntGe,price.Id,0,2,y);
                GraphNode lower=CompareValue(GraphNodeTypes.BranchIntGe,percent.Id,0,3,y),upper=CompareValue(GraphNodeTypes.BranchIntLe,percent.Id,100,4,y);
                GraphNode copy=Set(discount.Id,price.Id,5,y),quotient=ArithmeticValue(GraphNodeTypes.DivideInt,discount.Id,100,6,y);
                GraphNode product=Arithmetic(GraphNodeTypes.MultiplyInt,discount.Id,percent.Id,7,y),mod=ArithmeticValue(GraphNodeTypes.ModuloInt,price.Id,100,8,y);
                GraphNode partial=Arithmetic(GraphNodeTypes.MultiplyInt,price.Id,percent.Id,9,y),round=ArithmeticValue(GraphNodeTypes.DivideInt,price.Id,100,10,y);
                GraphNode add=Arithmetic(GraphNodeTypes.AddInt,discount.Id,price.Id,11,y),reduce=Arithmetic(GraphNodeTypes.SubtractInt,final.Id,discount.Id,12,y),ok=Value(valid.Id,1,13,y);
                GraphNode exit=Node(GraphNodeTypes.ReturnFunction,4660,y+250);
                Chain(entry,init,nonnegative);Link(nonnegative,lower,"true");Link(nonnegative,exit,"false");Link(lower,upper,"true");Link(lower,exit,"false");
                Link(upper,copy,"true");Link(upper,exit,"false");Chain(copy,quotient,product,mod,partial,round,add,reduce,ok,exit);
            }
            // Partial inventory transfer conserves both stocks and never exceeds receiving capacity.
            {
                double y=5300;
                GraphFunctionParameter stock=Param("GraphRecipeSourceStock"),target=Param("GraphRecipeTargetStock"),capacity=Param("GraphRecipeCapacity",100),requested=Param("GraphRecipeRequested",1);
                GraphFunctionParameter left=Param("GraphRecipeSourceRemaining"),total=Param("GraphRecipeTargetTotal"),moved=Param("GraphRecipeTransferred");
                GraphNode entry=Node(GraphNodeTypes.FunctionEntry,40,y);Declare("GraphRecipeStackTransfer","GraphRecipeStackTransferHelp",entry,[stock,target,capacity,requested],[left,total,moved]);
                GraphNode init=Set(left.Id,stock.Id,1,y),initTarget=Set(total.Id,target.Id,2,y);
                GraphNode sourceOk=CompareValue(GraphNodeTypes.BranchIntGe,stock.Id,0,3,y),targetOk=CompareValue(GraphNodeTypes.BranchIntGe,target.Id,0,4,y),
                    capacityOk=Compare(GraphNodeTypes.BranchIntLe,target.Id,capacity.Id,5,y),requestOk=CompareValue(GraphNodeTypes.BranchIntGe,requested.Id,0,6,y);
                GraphNode offer=Set(moved.Id,requested.Id,7,y),available=Compare(GraphNodeTypes.BranchIntGt,moved.Id,stock.Id,8,y),stockLimit=Set(moved.Id,stock.Id,9,y+250);
                GraphNode space=Arithmetic(GraphNodeTypes.SubtractInt,capacity.Id,target.Id,10,y),fits=Compare(GraphNodeTypes.BranchIntGt,moved.Id,capacity.Id,11,y),
                    spaceLimit=Set(moved.Id,capacity.Id,12,y+250);
                GraphNode debit=Arithmetic(GraphNodeTypes.SubtractInt,left.Id,moved.Id,13,y),credit=Arithmetic(GraphNodeTypes.AddInt,total.Id,moved.Id,14,y),exit=Node(GraphNodeTypes.ReturnFunction,4990,y+250);
                Chain(entry,init,initTarget,sourceOk);Link(sourceOk,targetOk,"true");Link(sourceOk,exit,"false");Link(targetOk,capacityOk,"true");Link(targetOk,exit,"false");
                Link(capacityOk,requestOk,"true");Link(capacityOk,exit,"false");Link(requestOk,offer,"true");Link(requestOk,exit,"false");Chain(offer,available);
                Link(available,stockLimit,"true");Link(available,space,"false");Chain(stockLimit,space,fits);Link(fits,spaceLimit,"true");Link(fits,debit,"false");Chain(spaceLimit,debit,credit,exit);
            }
        }

        else if(group==Group.Interface)
        {
            // ceil(count / pageSize) without overflowing the usual count + pageSize - 1 formula.
            {
                double y=400;
                var count=Param("GraphRecipeCount",12);var size=Param("GraphRecipePageSize",5);
                var pages=Param("GraphRecipePages");var valid=Param("GraphRecipeValid");
                var entry=Node(GraphNodeTypes.FunctionEntry,40,y);Declare("GraphRecipePageCount","GraphRecipePageCountHelp",entry,[count,size],[pages,valid]);
                var countOk=CompareValue(GraphNodeTypes.BranchIntGe,count.Id,0,1,y);var sizeOk=CompareValue(GraphNodeTypes.BranchIntGt,size.Id,0,2,y);
                var ok=Value(valid.Id,1,3,y);var nonempty=CompareValue(GraphNodeTypes.BranchIntGt,count.Id,0,4,y);
                var copy=Set(pages.Id,count.Id,5,y);var less=ArithmeticValue(GraphNodeTypes.SubtractInt,pages.Id,1,6,y);
                var divide=Arithmetic(GraphNodeTypes.DivideInt,pages.Id,size.Id,7,y);var plus=ArithmeticValue(GraphNodeTypes.AddInt,pages.Id,1,8,y);
                var exit=Node(GraphNodeTypes.ReturnFunction,3010,y+250);
                Link(entry,countOk);Link(countOk,sizeOk,"true");Link(countOk,exit,"false");Link(sizeOk,ok,"true");Link(sizeOk,exit,"false");
                Chain(ok,nonempty);Link(nonempty,copy,"true");Link(nonempty,exit,"false");Chain(copy,less,divide,plus,exit);
            }
            // Clamp the requested page, return a valid half-open item range even for the final partial page.
            {
                double y=1300;
                var count=Param("GraphRecipeCount",12);var size=Param("GraphRecipePageSize",5);var requested=Param("GraphRecipeRequestedPage");
                var page=Param("GraphRecipePage");var first=Param("GraphRecipeFirstIndex");var endIndex=Param("GraphRecipeEndIndex");var valid=Param("GraphRecipeValid");
                var entry=Node(GraphNodeTypes.FunctionEntry,40,y);Declare("GraphRecipePageRange","GraphRecipePageRangeHelp",entry,[count,size,requested],[page,first,endIndex,valid]);
                var countOk=CompareValue(GraphNodeTypes.BranchIntGe,count.Id,0,1,y);var sizeOk=CompareValue(GraphNodeTypes.BranchIntGt,size.Id,0,2,y);
                var ok=Value(valid.Id,1,3,y);var nonempty=CompareValue(GraphNodeTypes.BranchIntGt,count.Id,0,4,y);
                var maxPage=Set(page.Id,count.Id,5,y);var last=ArithmeticValue(GraphNodeTypes.SubtractInt,page.Id,1,6,y);
                var divide=Arithmetic(GraphNodeTypes.DivideInt,page.Id,size.Id,7,y);
                var negative=CompareValue(GraphNodeTypes.BranchIntLt,requested.Id,0,8,y);var zero=Value(page.Id,0,9,y+250);
                var over=Compare(GraphNodeTypes.BranchIntGt,requested.Id,page.Id,9,y);var choose=Set(page.Id,requested.Id,10,y+500);
                var firstIndexNode=Set(first.Id,page.Id,11,y);var multiply=Arithmetic(GraphNodeTypes.MultiplyInt,first.Id,size.Id,12,y);
                var remaining=Set(endIndex.Id,count.Id,13,y);var subtract=Arithmetic(GraphNodeTypes.SubtractInt,endIndex.Id,first.Id,14,y);
                var tooMany=Compare(GraphNodeTypes.BranchIntGt,endIndex.Id,size.Id,15,y);var shorten=Set(endIndex.Id,size.Id,16,y+250);
                var add=Arithmetic(GraphNodeTypes.AddInt,endIndex.Id,first.Id,17,y);var exit=Node(GraphNodeTypes.ReturnFunction,5980,y+250);
                Link(entry,countOk);Link(countOk,sizeOk,"true");Link(countOk,exit,"false");Link(sizeOk,ok,"true");Link(sizeOk,exit,"false");
                Chain(ok,nonempty);Link(nonempty,maxPage,"true");Link(nonempty,exit,"false");Chain(maxPage,last,divide,negative);
                Link(negative,zero,"true");Chain(zero,firstIndexNode);Link(negative,over,"false");Link(over,firstIndexNode,"true");Link(over,choose,"false");Chain(choose,firstIndexNode);
                Chain(firstIndexNode,multiply,remaining,subtract,tooMany);Link(tooMany,shorten,"true");Link(tooMany,add,"false");Chain(shorten,add,exit);
            }
            // Clicking an already selected valid item clears selection; invalid clicks never alter the previous index.
            {
                double y=2600;
                var current=Param("GraphRecipeCurrentIndex",-1);var candidate=Param("GraphRecipeCandidateIndex");var count=Param("GraphRecipeCount",12);
                var result=Param("GraphRecipeSelectedIndex",-1);var changed=Param("GraphRecipeChanged");
                var entry=Node(GraphNodeTypes.FunctionEntry,40,y);Declare("GraphRecipeSelectItem","GraphRecipeSelectItemHelp",entry,[current,candidate,count],[result,changed]);
                var copy=Set(result.Id,current.Id,1,y);var nonnegative=CompareValue(GraphNodeTypes.BranchIntGe,candidate.Id,0,2,y);
                var inRange=Compare(GraphNodeTypes.BranchIntLt,candidate.Id,count.Id,3,y);var same=Compare(GraphNodeTypes.BranchIntEq,current.Id,candidate.Id,4,y);
                var clear=Value(result.Id,-1,5,y);var select=Set(result.Id,candidate.Id,5,y+250);
                var ok=Value(changed.Id,1,6,y);var exit=Node(GraphNodeTypes.ReturnFunction,2350,y+250);
                Chain(entry,copy,nonnegative);Link(nonnegative,inRange,"true");Link(nonnegative,exit,"false");
                Link(inRange,same,"true");Link(inRange,exit,"false");Link(same,clear,"true");Link(same,select,"false");Chain(clear,ok,exit);Link(select,ok);
            }
            // Move a normalized list index by any signed delta, clamping before arithmetic can overflow.
            {
                double y=3500;
                var current=Param("GraphRecipeCurrentIndex");var count=Param("GraphRecipeCount",12);var delta=Param("GraphRecipeIndexDelta",1);
                var result=Param("GraphRecipeSelectedIndex",-1);
                var entry=Node(GraphNodeTypes.FunctionEntry,40,y);Declare("GraphRecipeListMove","GraphRecipeListMoveHelp",entry,[current,count,delta],[result]);
                var nonempty=CompareValue(GraphNodeTypes.BranchIntGt,count.Id,0,1,y);var last=ArithmeticValue(GraphNodeTypes.SubtractInt,count.Id,1,2,y);
                var below=CompareValue(GraphNodeTypes.BranchIntLt,current.Id,0,3,y);var zero=Value(result.Id,0,4,y+250);
                var above=Compare(GraphNodeTypes.BranchIntGt,current.Id,count.Id,4,y);var maximum=Set(result.Id,count.Id,5,y);var copy=Set(result.Id,current.Id,5,y+500);
                var positive=CompareValue(GraphNodeTypes.BranchIntGe,delta.Id,0,6,y);
                var room=Set(current.Id,count.Id,7,y);var remaining=Arithmetic(GraphNodeTypes.SubtractInt,current.Id,result.Id,8,y);
                var tooFar=Compare(GraphNodeTypes.BranchIntGt,delta.Id,current.Id,9,y);var high=Set(result.Id,count.Id,10,y);
                var zeroTemp=Value(current.Id,0,7,y+500);var lower=Arithmetic(GraphNodeTypes.SubtractInt,current.Id,result.Id,8,y+500);
                var tooLow=Compare(GraphNodeTypes.BranchIntLt,delta.Id,current.Id,9,y+500);var low=Value(result.Id,0,10,y+500);
                var add=Arithmetic(GraphNodeTypes.AddInt,result.Id,delta.Id,11,y+250);var exit=Node(GraphNodeTypes.ReturnFunction,4000,y+250);
                Link(entry,nonempty);Link(nonempty,last,"true");Link(nonempty,exit,"false");Link(last,below);
                Link(below,zero,"true");Link(below,above,"false");Link(above,maximum,"true");Link(above,copy,"false");
                Link(zero,positive);Link(maximum,positive);Link(copy,positive);
                Link(positive,room,"true");Chain(room,remaining,tooFar);Link(tooFar,high,"true");Link(tooFar,add,"false");Link(high,exit);
                Link(positive,zeroTemp,"false");Chain(zeroTemp,lower,tooLow);Link(tooLow,low,"true");Link(tooLow,add,"false");Link(low,exit);Link(add,exit);
            }
            // Convert an authored row and column into a zero-based inventory slot. Validate multiplication before executing it.
            {
                double y=4800;
                var row=Param("GraphRecipeRow");var column=Param("GraphRecipeColumn");var columns=Param("GraphRecipeColumns",4);var count=Param("GraphRecipeCount",12);
                var index=Param("GraphRecipeIndex",-1);var valid=Param("GraphRecipeValid");
                var entry=Node(GraphNodeTypes.FunctionEntry,40,y);Declare("GraphRecipeGridIndex","GraphRecipeGridIndexHelp",entry,[row,column,columns,count],[index,valid]);
                var rowOk=CompareValue(GraphNodeTypes.BranchIntGe,row.Id,0,1,y);var columnOk=CompareValue(GraphNodeTypes.BranchIntGe,column.Id,0,2,y);
                var widthOk=Compare(GraphNodeTypes.BranchIntLt,column.Id,columns.Id,3,y);var countOk=Compare(GraphNodeTypes.BranchIntLt,column.Id,count.Id,4,y);
                var last=ArithmeticValue(GraphNodeTypes.SubtractInt,count.Id,1,5,y);var space=Arithmetic(GraphNodeTypes.SubtractInt,count.Id,column.Id,6,y);
                var maxRow=Arithmetic(GraphNodeTypes.DivideInt,count.Id,columns.Id,7,y);var rowFits=Compare(GraphNodeTypes.BranchIntLe,row.Id,count.Id,8,y);
                var copy=Set(index.Id,row.Id,9,y);var multiply=Arithmetic(GraphNodeTypes.MultiplyInt,index.Id,columns.Id,10,y);
                var add=Arithmetic(GraphNodeTypes.AddInt,index.Id,column.Id,11,y);var ok=Value(valid.Id,1,12,y);
                var exit=Node(GraphNodeTypes.ReturnFunction,4330,y+250);
                Chain(entry,rowOk);Link(rowOk,columnOk,"true");Link(rowOk,exit,"false");Link(columnOk,widthOk,"true");Link(columnOk,exit,"false");
                Link(widthOk,countOk,"true");Link(widthOk,exit,"false");Link(countOk,last,"true");Link(countOk,exit,"false");
                Chain(last,space,maxRow,rowFits);Link(rowFits,copy,"true");Link(rowFits,exit,"false");Chain(copy,multiply,add,ok,exit);
            }
            // Inverse mapping: the last partial row never exposes a nonexistent selectable cell.
            {
                double y=5900;
                var index=Param("GraphRecipeIndex");var columns=Param("GraphRecipeColumns",4);var count=Param("GraphRecipeCount",12);
                var row=Param("GraphRecipeRow",-1);var column=Param("GraphRecipeColumn",-1);var valid=Param("GraphRecipeValid");
                var entry=Node(GraphNodeTypes.FunctionEntry,40,y);Declare("GraphRecipeGridCell","GraphRecipeGridCellHelp",entry,[index,columns,count],[row,column,valid]);
                var nonnegative=CompareValue(GraphNodeTypes.BranchIntGe,index.Id,0,1,y);var width=CompareValue(GraphNodeTypes.BranchIntGt,columns.Id,0,2,y);
                var inRange=Compare(GraphNodeTypes.BranchIntLt,index.Id,count.Id,3,y);var copyRow=Set(row.Id,index.Id,4,y);
                var div=Arithmetic(GraphNodeTypes.DivideInt,row.Id,columns.Id,5,y);var copyCol=Set(column.Id,index.Id,6,y);
                var mod=Arithmetic(GraphNodeTypes.ModuloInt,column.Id,columns.Id,7,y);var ok=Value(valid.Id,1,8,y);
                var exit=Node(GraphNodeTypes.ReturnFunction,3010,y+250);
                Link(entry,nonnegative);Link(nonnegative,width,"true");Link(nonnegative,exit,"false");Link(width,inRange,"true");Link(width,exit,"false");
                Link(inRange,copyRow,"true");Link(inRange,exit,"false");Chain(copyRow,div,copyCol,mod,ok,exit);
            }
        }


        else if(group==Group.Character)
        {
            // Damage first consumes shield; invalid negatives leave the authored state unchanged.
            {
                double y=400;
                var hp=Param("GraphRecipeHealth",100);var shield=Param("GraphRecipeShield",25);var damage=Param("GraphRecipeDamage",10);
                var hpLeft=Param("GraphRecipeHealthLeft");var shieldLeft=Param("GraphRecipeShieldLeft");var defeated=Param("GraphRecipeDefeated");
                var entry=Node(GraphNodeTypes.FunctionEntry,40,y);Declare("GraphRecipeShieldDamage","GraphRecipeShieldDamageHelp",entry,[hp,shield,damage],[hpLeft,shieldLeft,defeated]);
                var copyHp=Set(hpLeft.Id,hp.Id,1,y);var copyShield=Set(shieldLeft.Id,shield.Id,2,y);
                var hpOk=CompareValue(GraphNodeTypes.BranchIntGe,hp.Id,0,3,y);var shieldOk=CompareValue(GraphNodeTypes.BranchIntGe,shield.Id,0,4,y);var damageOk=CompareValue(GraphNodeTypes.BranchIntGe,damage.Id,0,5,y);
                var alive=CompareValue(GraphNodeTypes.BranchIntGt,hp.Id,0,6,y);var covered=Compare(GraphNodeTypes.BranchIntGe,shield.Id,damage.Id,7,y);
                var spendShield=Arithmetic(GraphNodeTypes.SubtractInt,shieldLeft.Id,damage.Id,8,y);
                var uncovered=Arithmetic(GraphNodeTypes.SubtractInt,damage.Id,shield.Id,8,y+250);var clearShield=Value(shieldLeft.Id,0,9,y+250);
                var lethal=Compare(GraphNodeTypes.BranchIntGe,damage.Id,hp.Id,10,y+250);var clearHp=Value(hpLeft.Id,0,11,y+250);
                var spendHp=Arithmetic(GraphNodeTypes.SubtractInt,hpLeft.Id,damage.Id,11,y+500);var dead=Value(defeated.Id,1,12,y+250);
                var exit=Node(GraphNodeTypes.ReturnFunction,4330,y+500);
                Chain(entry,copyHp,copyShield,hpOk);Link(hpOk,shieldOk,"true");Link(hpOk,exit,"false");Link(shieldOk,damageOk,"true");Link(shieldOk,exit,"false");
                Link(damageOk,alive,"true");Link(damageOk,exit,"false");Link(alive,covered,"true");Link(alive,dead,"false");
                Link(covered,spendShield,"true");Link(spendShield,exit);Link(covered,uncovered,"false");Chain(uncovered,clearShield,lethal);
                Link(lethal,clearHp,"true");Chain(clearHp,dead,exit);Link(lethal,spendHp,"false");Link(spendHp,exit);
            }
            // Regeneration never revives or exceeds capacity; return the actual applied gain.
            {
                double y=1500;
                var hp=Param("GraphRecipeHealth",75);var cap=Param("GraphRecipeMaximum",100);var amount=Param("GraphRecipeAmount",5);var enabled=Param("GraphRecipeEnabled",1);
                var result=Param("GraphRecipeHealthLeft");var gained=Param("GraphRecipeGained");
                var entry=Node(GraphNodeTypes.FunctionEntry,40,y);Declare("GraphRecipeRegenerateHealth","GraphRecipeRegenerateHealthHelp",entry,[hp,cap,amount,enabled],[result,gained]);
                var copy=Set(result.Id,hp.Id,1,y);var live=CompareValue(GraphNodeTypes.BranchIntGt,hp.Id,0,2,y);var capacity=Compare(GraphNodeTypes.BranchIntLe,hp.Id,cap.Id,3,y);
                var positive=CompareValue(GraphNodeTypes.BranchIntGe,amount.Id,0,4,y);var on=CompareValue(GraphNodeTypes.BranchIntNe,enabled.Id,0,5,y);
                var room=Arithmetic(GraphNodeTypes.SubtractInt,cap.Id,hp.Id,6,y);var fits=Compare(GraphNodeTypes.BranchIntLe,amount.Id,cap.Id,7,y);
                var full=Set(gained.Id,amount.Id,8,y);var limited=Set(gained.Id,cap.Id,8,y+250);var add=Arithmetic(GraphNodeTypes.AddInt,result.Id,gained.Id,9,y);
                var exit=Node(GraphNodeTypes.ReturnFunction,3340,y+250);
                Chain(entry,copy,live);Link(live,capacity,"true");Link(live,exit,"false");Link(capacity,positive,"true");Link(capacity,exit,"false");
                Link(positive,on,"true");Link(positive,exit,"false");Link(on,room,"true");Link(on,exit,"false");Chain(room,fits);
                Link(fits,full,"true");Link(fits,limited,"false");Link(full,add);Link(limited,add);Link(add,exit);
            }
            // Gate a held action on both the request and a separate allow flag; no negative cost can refill stamina.
            {
                double y=2500;
                var stamina=Param("GraphRecipeStamina",100);var cost=Param("GraphRecipeCost",1);var requested=Param("GraphRecipeRequested",1);var allowed=Param("GraphRecipeEnabled",1);
                var remaining=Param("GraphRecipeRemaining");var active=Param("GraphRecipeActive");
                var entry=Node(GraphNodeTypes.FunctionEntry,40,y);Declare("GraphRecipeStaminaGate","GraphRecipeStaminaGateHelp",entry,[stamina,cost,requested,allowed],[remaining,active]);
                var copy=Set(remaining.Id,stamina.Id,1,y);var request=CompareValue(GraphNodeTypes.BranchIntNe,requested.Id,0,2,y);var permit=CompareValue(GraphNodeTypes.BranchIntNe,allowed.Id,0,3,y);
                var positive=CompareValue(GraphNodeTypes.BranchIntGe,cost.Id,0,4,y);var enough=Compare(GraphNodeTypes.BranchIntGe,stamina.Id,cost.Id,5,y);
                var spend=Arithmetic(GraphNodeTypes.SubtractInt,remaining.Id,cost.Id,6,y);var activate=Value(active.Id,1,7,y);var exit=Node(GraphNodeTypes.ReturnFunction,2680,y+250);
                Chain(entry,copy,request);Link(request,permit,"true");Link(request,exit,"false");Link(permit,positive,"true");Link(permit,exit,"false");
                Link(positive,enough,"true");Link(positive,exit,"false");Link(enough,spend,"true");Link(enough,exit,"false");Chain(spend,activate,exit);
            }
            // The ending flag fires only on a real positive-to-zero duration transition.
            {
                double y=3400;
                var duration=Param("GraphRecipeDuration",60);var elapsed=Param("GraphRecipeElapsed",1);
                var left=Param("GraphRecipeRemaining");var active=Param("GraphRecipeActive");var ended=Param("GraphRecipeEnded");
                var entry=Node(GraphNodeTypes.FunctionEntry,40,y);Declare("GraphRecipeEffectTick","GraphRecipeEffectTickHelp",entry,[duration,elapsed],[left,active,ended]);
                var copy=Set(left.Id,duration.Id,1,y);var present=CompareValue(GraphNodeTypes.BranchIntGt,duration.Id,0,2,y);
                var enabled=Value(active.Id,1,3,y);var forward=CompareValue(GraphNodeTypes.BranchIntGe,elapsed.Id,0,4,y);
                var expires=Compare(GraphNodeTypes.BranchIntGe,elapsed.Id,duration.Id,5,y);var zero=Value(left.Id,0,6,y);
                var disable=Value(active.Id,0,7,y);var finish=Value(ended.Id,1,8,y);var spend=Arithmetic(GraphNodeTypes.SubtractInt,left.Id,elapsed.Id,6,y+250);
                var exit=Node(GraphNodeTypes.ReturnFunction,3010,y+250);
                Chain(entry,copy,present);Link(present,enabled,"true");Link(present,exit,"false");Chain(enabled,forward);Link(forward,expires,"true");Link(forward,exit,"false");
                Link(expires,zero,"true");Chain(zero,disable,finish,exit);Link(expires,spend,"false");Link(spend,exit);
            }
            // Add one status stack to a bounded count and retain the longer of old/refreshed durations.
            {
                double y=4300;
                var current=Param("GraphRecipeStacks");var cap=Param("GraphRecipeMaximum",3);var time=Param("GraphRecipeDuration");var refresh=Param("GraphRecipeRefreshDuration",60);
                var stacks=Param("GraphRecipeStacksAfter");var duration=Param("GraphRecipeRemaining");var valid=Param("GraphRecipeValid");
                var entry=Node(GraphNodeTypes.FunctionEntry,40,y);Declare("GraphRecipeEffectStack","GraphRecipeEffectStackHelp",entry,[current,cap,time,refresh],[stacks,duration,valid]);
                var init=Set(stacks.Id,current.Id,1,y);var initTime=Set(duration.Id,time.Id,2,y);
                var nonnegative=CompareValue(GraphNodeTypes.BranchIntGe,current.Id,0,3,y);var positive=CompareValue(GraphNodeTypes.BranchIntGt,cap.Id,0,4,y);
                var countOk=Compare(GraphNodeTypes.BranchIntLe,current.Id,cap.Id,5,y);var timeOk=CompareValue(GraphNodeTypes.BranchIntGe,time.Id,0,6,y);var refreshOk=CompareValue(GraphNodeTypes.BranchIntGt,refresh.Id,0,7,y);
                var room=Compare(GraphNodeTypes.BranchIntLt,current.Id,cap.Id,8,y);var add=ArithmeticValue(GraphNodeTypes.AddInt,stacks.Id,1,9,y);
                var longer=Compare(GraphNodeTypes.BranchIntGt,refresh.Id,time.Id,10,y);var extend=Set(duration.Id,refresh.Id,11,y);
                var ok=Value(valid.Id,1,12,y);var exit=Node(GraphNodeTypes.ReturnFunction,4330,y+250);
                Chain(entry,init,initTime,nonnegative);Link(nonnegative,positive,"true");Link(nonnegative,exit,"false");Link(positive,countOk,"true");Link(positive,exit,"false");
                Link(countOk,timeOk,"true");Link(countOk,exit,"false");Link(timeOk,refreshOk,"true");Link(timeOk,exit,"false");Link(refreshOk,room,"true");Link(refreshOk,exit,"false");
                Link(room,add,"true");Link(room,longer,"false");Link(add,longer);Link(longer,extend,"true");Link(longer,ok,"false");Chain(extend,ok,exit);
            }
            // Revive only exactly zero health, positive capacity and an explicit allow flag.
            {
                double y=5300;
                var health=Param("GraphRecipeHealth");var cap=Param("GraphRecipeMaximum",100);var restore=Param("GraphRecipeAmount",25);var permit=Param("GraphRecipeEnabled",1);
                var result=Param("GraphRecipeHealthLeft");var revived=Param("GraphRecipeRevived");
                var entry=Node(GraphNodeTypes.FunctionEntry,40,y);Declare("GraphRecipeRevive","GraphRecipeReviveHelp",entry,[health,cap,restore,permit],[result,revived]);
                var copy=Set(result.Id,health.Id,1,y);var dead=CompareValue(GraphNodeTypes.BranchIntEq,health.Id,0,2,y);var maxOk=CompareValue(GraphNodeTypes.BranchIntGt,cap.Id,0,3,y);
                var amountOk=CompareValue(GraphNodeTypes.BranchIntGt,restore.Id,0,4,y);var allowed=CompareValue(GraphNodeTypes.BranchIntNe,permit.Id,0,5,y);
                var fits=Compare(GraphNodeTypes.BranchIntLe,restore.Id,cap.Id,6,y);var normal=Set(result.Id,restore.Id,7,y);var limited=Set(result.Id,cap.Id,7,y+250);
                var ok=Value(revived.Id,1,8,y);var exit=Node(GraphNodeTypes.ReturnFunction,3010,y+250);
                Chain(entry,copy,dead);Link(dead,maxOk,"true");Link(dead,exit,"false");Link(maxOk,amountOk,"true");Link(maxOk,exit,"false");Link(amountOk,allowed,"true");Link(amountOk,exit,"false");
                Link(allowed,fits,"true");Link(allowed,exit,"false");Link(fits,normal,"true");Link(fits,limited,"false");Link(normal,ok);Link(limited,ok);Link(ok,exit);
            }
        }

        else if(group==Group.Commerce)
        {
            // Validate nonnegative quantities and cap the purchasable amount by all three independent constraints.
            {
                double y=400;
                var wallet=Param("GraphRecipeWallet",100);var price=Param("GraphRecipeUnitPrice",10);var stock=Param("GraphRecipeStock",20);var space=Param("GraphRecipeFreeSpace",10);
                var quantity=Param("GraphRecipeMaxPurchase");var valid=Param("GraphRecipeValid");
                var entry=Node(GraphNodeTypes.FunctionEntry,40,y);Declare("GraphRecipePurchaseLimit","GraphRecipePurchaseLimitHelp",entry,[wallet,price,stock,space],[quantity,valid]);
                var walletOk=CompareValue(GraphNodeTypes.BranchIntGe,wallet.Id,0,1,y);var priceOk=CompareValue(GraphNodeTypes.BranchIntGe,price.Id,0,2,y);
                var stockOk=CompareValue(GraphNodeTypes.BranchIntGe,stock.Id,0,3,y);var spaceOk=CompareValue(GraphNodeTypes.BranchIntGe,space.Id,0,4,y);
                var copy=Set(quantity.Id,stock.Id,5,y);var lessSpace=Compare(GraphNodeTypes.BranchIntLt,space.Id,quantity.Id,6,y);
                var capSpace=Set(quantity.Id,space.Id,7,y);var free=CompareValue(GraphNodeTypes.BranchIntEq,price.Id,0,8,y);
                var affordable=Arithmetic(GraphNodeTypes.DivideInt,wallet.Id,price.Id,9,y+250);var lessMoney=Compare(GraphNodeTypes.BranchIntLt,wallet.Id,quantity.Id,10,y+250);
                var capWallet=Set(quantity.Id,wallet.Id,11,y+250);var ok=Value(valid.Id,1,12,y);var exit=Node(GraphNodeTypes.ReturnFunction,4330,y+500);
                Link(entry,walletOk);Link(walletOk,priceOk,"true");Link(walletOk,exit,"false");Link(priceOk,stockOk,"true");Link(priceOk,exit,"false");
                Link(stockOk,spaceOk,"true");Link(stockOk,exit,"false");Link(spaceOk,copy,"true");Link(spaceOk,exit,"false");Link(copy,lessSpace);
                Link(lessSpace,capSpace,"true");Link(capSpace,free);Link(lessSpace,free,"false");
                Link(free,ok,"true");Link(free,affordable,"false");Link(affordable,lessMoney);
                Link(lessMoney,capWallet,"true");Link(capWallet,ok);Link(lessMoney,ok,"false");Link(ok,exit);
            }
            // Exact all-or-nothing purchase; compare with the affordable quotient before multiplying.
            {
                double y=1400;
                var wallet=Param("GraphRecipeWallet",100);var price=Param("GraphRecipeUnitPrice",10);var count=Param("GraphRecipeCount",1);var stock=Param("GraphRecipeStock",20);var space=Param("GraphRecipeFreeSpace",10);
                var balance=Param("GraphRecipeWalletAfter");var remaining=Param("GraphRecipeStockAfter");var freeSpace=Param("GraphRecipeSpaceAfter");var charged=Param("GraphRecipeCharged");var success=Param("GraphRecipePaid");
                var entry=Node(GraphNodeTypes.FunctionEntry,40,y);Declare("GraphRecipePurchase","GraphRecipePurchaseHelp",entry,[wallet,price,count,stock,space],[balance,remaining,freeSpace,charged,success]);
                var copyWallet=Set(balance.Id,wallet.Id,1,y);var copyStock=Set(remaining.Id,stock.Id,2,y);var copySpace=Set(freeSpace.Id,space.Id,3,y);
                var walletOk=CompareValue(GraphNodeTypes.BranchIntGe,wallet.Id,0,4,y);var priceOk=CompareValue(GraphNodeTypes.BranchIntGe,price.Id,0,5,y);
                var countOk=CompareValue(GraphNodeTypes.BranchIntGt,count.Id,0,6,y);var stockOk=Compare(GraphNodeTypes.BranchIntGe,stock.Id,count.Id,7,y);
                var spaceOk=Compare(GraphNodeTypes.BranchIntGe,space.Id,count.Id,8,y);var zero=CompareValue(GraphNodeTypes.BranchIntEq,price.Id,0,9,y);
                var affordable=Arithmetic(GraphNodeTypes.DivideInt,wallet.Id,price.Id,10,y+250);var enough=Compare(GraphNodeTypes.BranchIntGe,wallet.Id,count.Id,11,y+250);
                var charge=Set(charged.Id,price.Id,12,y+250);var total=Arithmetic(GraphNodeTypes.MultiplyInt,charged.Id,count.Id,13,y+250);
                var pay=Arithmetic(GraphNodeTypes.SubtractInt,balance.Id,charged.Id,14,y+250);
                var take=Arithmetic(GraphNodeTypes.SubtractInt,remaining.Id,count.Id,15,y);var occupy=Arithmetic(GraphNodeTypes.SubtractInt,freeSpace.Id,count.Id,16,y);
                var ok=Value(success.Id,1,17,y);var exit=Node(GraphNodeTypes.ReturnFunction,5980,y+500);
                Chain(entry,copyWallet,copyStock,copySpace,walletOk);Link(walletOk,priceOk,"true");Link(walletOk,exit,"false");
                Link(priceOk,countOk,"true");Link(priceOk,exit,"false");Link(countOk,stockOk,"true");Link(countOk,exit,"false");
                Link(stockOk,spaceOk,"true");Link(stockOk,exit,"false");Link(spaceOk,zero,"true");Link(spaceOk,exit,"false");
                Link(zero,take,"true");Link(zero,affordable,"false");Link(affordable,enough);Link(enough,charge,"true");Link(enough,exit,"false");
                Chain(charge,total,pay,take,occupy,ok,exit);
            }
            // Exact sale only if the entire revenue fits into the balance; zero price is an explicit free transfer.
            {
                double y=2400;
                var wallet=Param("GraphRecipeWallet",100);var price=Param("GraphRecipeUnitPrice",10);var count=Param("GraphRecipeCount",1);var stock=Param("GraphRecipeStock",20);
                var balance=Param("GraphRecipeWalletAfter");var remaining=Param("GraphRecipeStockAfter");var gained=Param("GraphRecipeRevenue");var success=Param("GraphRecipePaid");
                var entry=Node(GraphNodeTypes.FunctionEntry,40,y);Declare("GraphRecipeSale","GraphRecipeSaleHelp",entry,[wallet,price,count,stock],[balance,remaining,gained,success]);
                var copyWallet=Set(balance.Id,wallet.Id,1,y);var copyStock=Set(remaining.Id,stock.Id,2,y);
                var walletOk=CompareValue(GraphNodeTypes.BranchIntGe,wallet.Id,0,3,y);var priceOk=CompareValue(GraphNodeTypes.BranchIntGe,price.Id,0,4,y);
                var countOk=CompareValue(GraphNodeTypes.BranchIntGt,count.Id,0,5,y);var stockOk=Compare(GraphNodeTypes.BranchIntGe,stock.Id,count.Id,6,y);
                var zero=CompareValue(GraphNodeTypes.BranchIntEq,price.Id,0,7,y);var room=Value(wallet.Id,int.MaxValue,8,y+250);
                var subtract=Arithmetic(GraphNodeTypes.SubtractInt,wallet.Id,balance.Id,9,y+250);var divide=Arithmetic(GraphNodeTypes.DivideInt,wallet.Id,price.Id,10,y+250);
                var fits=Compare(GraphNodeTypes.BranchIntGe,wallet.Id,count.Id,11,y+250);var earn=Set(gained.Id,price.Id,12,y+250);
                var total=Arithmetic(GraphNodeTypes.MultiplyInt,gained.Id,count.Id,13,y+250);var pay=Arithmetic(GraphNodeTypes.AddInt,balance.Id,gained.Id,14,y+250);
                var take=Arithmetic(GraphNodeTypes.SubtractInt,remaining.Id,count.Id,15,y);var ok=Value(success.Id,1,16,y);
                var exit=Node(GraphNodeTypes.ReturnFunction,5650,y+500);
                Chain(entry,copyWallet,copyStock,walletOk);Link(walletOk,priceOk,"true");Link(walletOk,exit,"false");
                Link(priceOk,countOk,"true");Link(priceOk,exit,"false");Link(countOk,stockOk,"true");Link(countOk,exit,"false");
                Link(stockOk,zero,"true");Link(stockOk,exit,"false");Link(zero,take,"true");Link(zero,room,"false");
                Chain(room,subtract,divide,fits);Link(fits,earn,"true");Link(fits,exit,"false");Chain(earn,total,pay,take,ok,exit);
            }
            // Packed slots: quotient and remainder avoid the overflowing (count + size - 1) formula.
            {
                double y=3400;
                var count=Param("GraphRecipeCount",25);var size=Param("GraphRecipeStackSize",10);
                var full=Param("GraphRecipeFullStacks");var tail=Param("GraphRecipeTail");var slots=Param("GraphRecipeOccupiedSlots");var valid=Param("GraphRecipeValid");
                var entry=Node(GraphNodeTypes.FunctionEntry,40,y);Declare("GraphRecipeStackLayout","GraphRecipeStackLayoutHelp",entry,[count,size],[full,tail,slots,valid]);
                var countOk=CompareValue(GraphNodeTypes.BranchIntGe,count.Id,0,1,y);var sizeOk=CompareValue(GraphNodeTypes.BranchIntGt,size.Id,0,2,y);
                var assign=Set(full.Id,count.Id,3,y);var divide=Arithmetic(GraphNodeTypes.DivideInt,full.Id,size.Id,4,y);
                var assignTail=Set(tail.Id,count.Id,5,y);var modulo=Arithmetic(GraphNodeTypes.ModuloInt,tail.Id,size.Id,6,y);
                var used=Set(slots.Id,full.Id,7,y);var partial=CompareValue(GraphNodeTypes.BranchIntGt,tail.Id,0,8,y);
                var next=ArithmeticValue(GraphNodeTypes.AddInt,slots.Id,1,9,y+250);var ok=Value(valid.Id,1,10,y);
                var exit=Node(GraphNodeTypes.ReturnFunction,3670,y+500);
                Link(entry,countOk);Link(countOk,sizeOk,"true");Link(countOk,exit,"false");Link(sizeOk,assign,"true");Link(sizeOk,exit,"false");
                Chain(assign,divide,assignTail,modulo,used,partial);Link(partial,next,"true");Link(next,ok);Link(partial,ok,"false");Link(ok,exit);
            }
            // Calculate remaining packed inventory capacity without ever multiplying beyond Int32.
            // A true capacity larger than Int32.MaxValue saturates only after subtracting the existing stock.
            {
                double y=4400;
                var slots=Param("GraphRecipeSlots",10);var size=Param("GraphRecipeStackSize",10);var stock=Param("GraphRecipeStock",25);
                var available=Param("GraphRecipeFreeSpace");var valid=Param("GraphRecipeValid");
                var entry=Node(GraphNodeTypes.FunctionEntry,40,y);Declare("GraphRecipeStackSpace","GraphRecipeStackSpaceHelp",entry,[slots,size,stock],[available,valid]);
                var slotsOk=CompareValue(GraphNodeTypes.BranchIntGe,slots.Id,0,1,y);var sizeOk=CompareValue(GraphNodeTypes.BranchIntGt,size.Id,0,2,y);
                var stockOk=CompareValue(GraphNodeTypes.BranchIntGe,stock.Id,0,3,y);
                var copy=Set(available.Id,stock.Id,4,y);var divide=Arithmetic(GraphNodeTypes.DivideInt,available.Id,size.Id,5,y);
                var mod=Arithmetic(GraphNodeTypes.ModuloInt,stock.Id,size.Id,6,y);var fits=Compare(GraphNodeTypes.BranchIntGe,slots.Id,available.Id,7,y);
                var subtract=Arithmetic(GraphNodeTypes.SubtractInt,slots.Id,available.Id,8,y);var reset=Value(available.Id,0,9,y);
                var tail=CompareValue(GraphNodeTypes.BranchIntGt,stock.Id,0,10,y);var room=CompareValue(GraphNodeTypes.BranchIntGt,slots.Id,0,11,y+250);
                var useSlot=ArithmeticValue(GraphNodeTypes.SubtractInt,slots.Id,1,12,y+250);var partial=Set(available.Id,size.Id,13,y+250);
                var subtractTail=Arithmetic(GraphNodeTypes.SubtractInt,available.Id,stock.Id,14,y+250);
                var max=Value(stock.Id,int.MaxValue,15,y);var capacity=Arithmetic(GraphNodeTypes.SubtractInt,stock.Id,available.Id,16,y);
                var limit=Arithmetic(GraphNodeTypes.DivideInt,stock.Id,size.Id,17,y);var overflow=Compare(GraphNodeTypes.BranchIntGt,slots.Id,stock.Id,18,y);
                var saturate=Value(available.Id,int.MaxValue,19,y);var multiply=Arithmetic(GraphNodeTypes.MultiplyInt,slots.Id,size.Id,19,y+250);
                var add=Arithmetic(GraphNodeTypes.AddInt,available.Id,slots.Id,20,y+250);var ok=Value(valid.Id,1,21,y);
                var clear=Value(available.Id,0,8,y+500);var exit=Node(GraphNodeTypes.ReturnFunction,7300,y+500);
                Link(entry,slotsOk);Link(slotsOk,sizeOk,"true");Link(slotsOk,exit,"false");Link(sizeOk,stockOk,"true");Link(sizeOk,exit,"false");
                Link(stockOk,copy,"true");Link(stockOk,exit,"false");Chain(copy,divide,mod,fits);
                Link(fits,subtract,"true");Link(fits,clear,"false");Link(clear,exit);Chain(subtract,reset,tail);
                Link(tail,room,"true");Link(tail,max,"false");Link(room,useSlot,"true");Link(room,exit,"false");Chain(useSlot,partial,subtractTail,max,capacity,limit,overflow);
                Link(overflow,saturate,"true");Link(saturate,ok);Link(overflow,multiply,"false");Chain(multiply,add,ok,exit);
            }
            // Restock a bounded shop or container only while stock falls below a configured threshold.
            {
                double y=5400;
                var stock=Param("GraphRecipeStock",5);var threshold=Param("GraphRecipeRestockThreshold",10);var batch=Param("GraphRecipeRestockBatch",3);var capacity=Param("GraphRecipeCapacity",30);
                var after=Param("GraphRecipeStockAfter");var added=Param("GraphRecipeRestocked");var active=Param("GraphRecipeActive");
                var entry=Node(GraphNodeTypes.FunctionEntry,40,y);Declare("GraphRecipeRestock","GraphRecipeRestockHelp",entry,[stock,threshold,batch,capacity],[after,added,active]);
                var copy=Set(after.Id,stock.Id,1,y);var stockOk=CompareValue(GraphNodeTypes.BranchIntGe,stock.Id,0,2,y);
                var thresholdOk=CompareValue(GraphNodeTypes.BranchIntGe,threshold.Id,0,3,y);var capacityOk=Compare(GraphNodeTypes.BranchIntGe,capacity.Id,stock.Id,4,y);
                var thresholdFits=Compare(GraphNodeTypes.BranchIntGe,capacity.Id,threshold.Id,5,y);var positive=CompareValue(GraphNodeTypes.BranchIntGt,batch.Id,0,6,y);
                var below=Compare(GraphNodeTypes.BranchIntLt,stock.Id,threshold.Id,7,y);var room=Arithmetic(GraphNodeTypes.SubtractInt,capacity.Id,stock.Id,8,y);
                var fits=Compare(GraphNodeTypes.BranchIntLe,batch.Id,capacity.Id,9,y);var full=Set(added.Id,batch.Id,10,y);
                var limited=Set(added.Id,capacity.Id,10,y+250);var add=Arithmetic(GraphNodeTypes.AddInt,after.Id,added.Id,11,y);
                var ok=Value(active.Id,1,12,y);var exit=Node(GraphNodeTypes.ReturnFunction,4330,y+500);
                Chain(entry,copy,stockOk);Link(stockOk,thresholdOk,"true");Link(stockOk,exit,"false");Link(thresholdOk,capacityOk,"true");Link(thresholdOk,exit,"false");
                Link(capacityOk,thresholdFits,"true");Link(capacityOk,exit,"false");Link(thresholdFits,positive,"true");Link(thresholdFits,exit,"false");
                Link(positive,below,"true");Link(positive,exit,"false");Link(below,room,"true");Link(below,exit,"false");Link(room,fits);
                Link(fits,full,"true");Link(fits,limited,"false");Link(full,add);Link(limited,add);Chain(add,ok,exit);
            }
        }

        else if(group==Group.Decisions)
        {
            // Shared authoring helper: every nonzero signal contributes exactly one to an independent result.
            GraphNode CountFlags(GraphNode entry,GraphFunctionParameter[] flags,GraphFunctionParameter result,double y)
            {
                GraphNode previous=entry;
                for(int i=0;i<flags.Length;i++)
                {
                    var branch=CompareValue(GraphNodeTypes.BranchIntNe,flags[i].Id,0,i*3+1,y);
                    var add=ArithmeticValue(GraphNodeTypes.AddInt,result.Id,1,i*3+2,y);
                    var join=Node(GraphNodeTypes.AddInt,40+(i*3+3)*330,y+250,("variable_id",result.Id),("value",0));
                    Link(previous,branch);Link(branch,add,"true");Link(branch,join,"false");Link(add,join);
                    previous=join;
                }
                return previous;
            }
            {
                double y=400;
                var a=Param("GraphRecipeFirst");var b=Param("GraphRecipeSecond");var c=Param("GraphRecipeThird");var count=Param("GraphRecipeCount");
                var entry=Node(GraphNodeTypes.FunctionEntry,40,y);Declare("GraphRecipeFlagCount","GraphRecipeFlagCountHelp",entry,[a,b,c],[count]);
                Link(CountFlags(entry,[a,b,c],count,y),Node(GraphNodeTypes.ReturnFunction,3340,y+250));
            }
            {
                double y=1300;
                var a=Param("GraphRecipeFirst");var b=Param("GraphRecipeSecond");var c=Param("GraphRecipeThird");
                var required=Param("GraphRecipeRequiredCount",2);var count=Param("GraphRecipeCount");var result=Param("GraphRecipeResult");
                var entry=Node(GraphNodeTypes.FunctionEntry,40,y);Declare("GraphRecipeQuorum","GraphRecipeQuorumHelp",entry,[a,b,c,required],[count,result]);
                var branch=Compare(GraphNodeTypes.BranchIntGe,count.Id,required.Id,10,y);
                var yes=Value(result.Id,1,11,y);var exit=Node(GraphNodeTypes.ReturnFunction,4000,y+250);
                Link(CountFlags(entry,[a,b,c],count,y),branch);Link(branch,yes,"true");Link(yes,exit);Link(branch,exit,"false");
            }
            {
                double y=2200;
                var a=Param("GraphRecipeFirst");var b=Param("GraphRecipeSecond");var c=Param("GraphRecipeThird");var result=Param("GraphRecipeResult");
                var entry=Node(GraphNodeTypes.FunctionEntry,40,y);Declare("GraphRecipePriorityFlag","GraphRecipePriorityFlagHelp",entry,[a,b,c],[result]);
                var first=CompareValue(GraphNodeTypes.BranchIntNe,a.Id,0,1,y);var second=CompareValue(GraphNodeTypes.BranchIntNe,b.Id,0,2,y+250);
                var third=CompareValue(GraphNodeTypes.BranchIntNe,c.Id,0,3,y+500);var one=Value(result.Id,1,2,y);
                var two=Value(result.Id,2,3,y+250);var three=Value(result.Id,3,4,y+500);var exit=Node(GraphNodeTypes.ReturnFunction,1690,y+250);
                Link(entry,first);Link(first,one,"true");Link(first,second,"false");Link(second,two,"true");Link(second,third,"false");
                Link(third,three,"true");Link(third,exit,"false");Link(one,exit);Link(two,exit);Link(three,exit);
            }
            {
                double y=3100;
                var previous=Param("GraphRecipePrevious");var set=Param("GraphRecipeSetSignal");var reset=Param("GraphRecipeResetSignal");var result=Param("GraphRecipeResult");
                var entry=Node(GraphNodeTypes.FunctionEntry,40,y);Declare("GraphRecipeLatchFlag","GraphRecipeLatchFlagHelp",entry,[previous,set,reset],[result]);
                var off=CompareValue(GraphNodeTypes.BranchIntNe,reset.Id,0,1,y);var on=CompareValue(GraphNodeTypes.BranchIntNe,set.Id,0,2,y);
                var held=CompareValue(GraphNodeTypes.BranchIntNe,previous.Id,0,3,y+250);var yes=Value(result.Id,1,4,y);var exit=Node(GraphNodeTypes.ReturnFunction,1690,y+500);
                Link(entry,off);Link(off,exit,"true");Link(off,on,"false");Link(on,yes,"true");Link(on,held,"false");Link(held,yes,"true");Link(held,exit,"false");Link(yes,exit);
            }
            {
                double y=4000;
                var a=Param("GraphRecipeFirst");var b=Param("GraphRecipeSecond");var blocked=Param("GraphRecipeBlockSignal");var result=Param("GraphRecipeResult");
                var entry=Node(GraphNodeTypes.FunctionEntry,40,y);Declare("GraphRecipeVetoGate","GraphRecipeVetoGateHelp",entry,[a,b,blocked],[result]);
                var guard=CompareValue(GraphNodeTypes.BranchIntEq,blocked.Id,0,1,y);var first=CompareValue(GraphNodeTypes.BranchIntNe,a.Id,0,2,y);
                var second=CompareValue(GraphNodeTypes.BranchIntNe,b.Id,0,3,y);var yes=Value(result.Id,1,4,y);var exit=Node(GraphNodeTypes.ReturnFunction,1690,y+250);
                Link(entry,guard);Link(guard,first,"true");Link(first,second,"true");Link(second,yes,"true");Link(yes,exit);
                foreach(var branch in new[]{guard,first,second})Link(branch,exit,"false");
            }
            {
                double y=4900;
                var a=Param("GraphRecipeFirst");var b=Param("GraphRecipeSecond");var result=Param("GraphRecipeResult");
                var entry=Node(GraphNodeTypes.FunctionEntry,40,y);Declare("GraphRecipeExclusiveFlag","GraphRecipeExclusiveFlagHelp",entry,[a,b],[result]);
                var first=CompareValue(GraphNodeTypes.BranchIntNe,a.Id,0,1,y);var onlyA=CompareValue(GraphNodeTypes.BranchIntEq,b.Id,0,2,y);
                var onlyB=CompareValue(GraphNodeTypes.BranchIntNe,b.Id,0,2,y+300);var yes=Value(result.Id,1,3,y);var exit=Node(GraphNodeTypes.ReturnFunction,1360,y+250);
                Link(entry,first);Link(first,onlyA,"true");Link(first,onlyB,"false");
                Link(onlyA,yes,"true");Link(onlyB,yes,"true");Link(onlyA,exit,"false");Link(onlyB,exit,"false");Link(yes,exit);
            }
        }

        else if(group==Group.Spatial)
        {
            // Ordered guard branches all fail closed; comparisons do not subtract coordinates.
            void Guard(GraphNode entry,GraphNode[] checks,GraphNode success,GraphNode fail)
            {
                Link(entry,checks[0]);
                for(int i=0;i<checks.Length;i++)
                {Link(checks[i],i+1<checks.Length?checks[i+1]:success,"true");Link(checks[i],fail,"false");}
            }
            {
                double y=400;
                var x=Param("GraphRecipePointX");var py=Param("GraphRecipePointY");var left=Param("GraphRecipeRectLeft");
                var top=Param("GraphRecipeRectTop");var right=Param("GraphRecipeRectRight",10);var bottom=Param("GraphRecipeRectBottom",10);
                var result=Param("GraphRecipeResult");var entry=Node(GraphNodeTypes.FunctionEntry,40,y);
                Declare("GraphRecipePointInRect","GraphRecipePointInRectHelp",entry,[x,py,left,top,right,bottom],[result]);
                GraphNode[] checks=[Compare(GraphNodeTypes.BranchIntGe,x.Id,left.Id,1,y),Compare(GraphNodeTypes.BranchIntLe,x.Id,right.Id,2,y),
                    Compare(GraphNodeTypes.BranchIntGe,py.Id,top.Id,3,y),Compare(GraphNodeTypes.BranchIntLe,py.Id,bottom.Id,4,y)];
                var yes=Value(result.Id,1,5,y);var exit=Node(GraphNodeTypes.ReturnFunction,2020,y+250);
                Guard(entry,checks,yes,exit);Link(yes,exit);
            }
            {
                double y=1250;
                var al=Param("GraphRecipeRectLeftA");var at=Param("GraphRecipeRectTopA");var ar=Param("GraphRecipeRectRightA",10);var ab=Param("GraphRecipeRectBottomA",10);
                var bl=Param("GraphRecipeRectLeftB");var bt=Param("GraphRecipeRectTopB");var br=Param("GraphRecipeRectRightB",10);var bb=Param("GraphRecipeRectBottomB",10);
                var result=Param("GraphRecipeResult");var entry=Node(GraphNodeTypes.FunctionEntry,40,y);
                Declare("GraphRecipeRectOverlap","GraphRecipeRectOverlapHelp",entry,[al,at,ar,ab,bl,bt,br,bb],[result]);
                GraphNode[] checks=[Compare(GraphNodeTypes.BranchIntLt,al.Id,ar.Id,1,y),Compare(GraphNodeTypes.BranchIntLt,at.Id,ab.Id,2,y),
                    Compare(GraphNodeTypes.BranchIntLt,bl.Id,br.Id,3,y),Compare(GraphNodeTypes.BranchIntLt,bt.Id,bb.Id,4,y),
                    Compare(GraphNodeTypes.BranchIntLt,al.Id,br.Id,5,y),Compare(GraphNodeTypes.BranchIntLt,bl.Id,ar.Id,6,y),
                    Compare(GraphNodeTypes.BranchIntLt,at.Id,bb.Id,7,y),Compare(GraphNodeTypes.BranchIntLt,bt.Id,ab.Id,8,y)];
                var yes=Value(result.Id,1,9,y);var exit=Node(GraphNodeTypes.ReturnFunction,3340,y+250);
                Guard(entry,checks,yes,exit);Link(yes,exit);
            }
            {
                double y=2100;
                var coordinate=Param("GraphRecipeValue");var size=Param("GraphRecipeCellSize",64);
                var cell=Param("GraphRecipeIndex");var offset=Param("GraphRecipeCellOffset");var valid=Param("GraphRecipeValid");
                var entry=Node(GraphNodeTypes.FunctionEntry,40,y);
                Declare("GraphRecipeCellAt","GraphRecipeCellAtHelp",entry,[coordinate,size],[cell,offset,valid]);
                var divisor=CompareValue(GraphNodeTypes.BranchIntGt,size.Id,0,1,y);
                var copyCell=Set(cell.Id,coordinate.Id,2,y);var divide=Arithmetic(GraphNodeTypes.DivideInt,cell.Id,size.Id,3,y);
                var copyOffset=Set(offset.Id,coordinate.Id,4,y);var modulo=Arithmetic(GraphNodeTypes.ModuloInt,offset.Id,size.Id,5,y);
                var negative=CompareValue(GraphNodeTypes.BranchIntLt,offset.Id,0,6,y);
                var decrement=ArithmeticValue(GraphNodeTypes.SubtractInt,cell.Id,1,7,y+250);
                var shift=Arithmetic(GraphNodeTypes.AddInt,offset.Id,size.Id,8,y+250);
                var yes=Value(valid.Id,1,9,y);var exit=Node(GraphNodeTypes.ReturnFunction,3340,y+500);
                Link(entry,divisor);Link(divisor,copyCell,"true");Link(divisor,exit,"false");Chain(copyCell,divide,copyOffset,modulo,negative);
                Link(negative,decrement,"true");Chain(decrement,shift,yes);Link(negative,yes,"false");Link(yes,exit);
            }
            {
                double y=3000;
                var cell=Param("GraphRecipeIndex");var size=Param("GraphRecipeCellSize",64);
                var origin=Param("GraphRecipeResult");var valid=Param("GraphRecipeValid");var entry=Node(GraphNodeTypes.FunctionEntry,40,y);
                Declare("GraphRecipeCellOrigin","GraphRecipeCellOriginHelp",entry,[cell,size],[origin,valid]);
                var positive=CompareValue(GraphNodeTypes.BranchIntGt,size.Id,0,1,y);
                var upper=Value(origin.Id,int.MaxValue,2,y);var upperDiv=Arithmetic(GraphNodeTypes.DivideInt,origin.Id,size.Id,3,y);
                var withinUpper=Compare(GraphNodeTypes.BranchIntLe,cell.Id,origin.Id,4,y);
                var lower=Value(origin.Id,int.MinValue,5,y);var lowerDiv=Arithmetic(GraphNodeTypes.DivideInt,origin.Id,size.Id,6,y);
                var withinLower=Compare(GraphNodeTypes.BranchIntGe,cell.Id,origin.Id,7,y);
                var copy=Set(origin.Id,cell.Id,8,y);var multiply=Arithmetic(GraphNodeTypes.MultiplyInt,origin.Id,size.Id,9,y);
                var yes=Value(valid.Id,1,10,y);var zero=Value(origin.Id,0,9,y+250);var exit=Node(GraphNodeTypes.ReturnFunction,3670,y+500);
                Link(entry,positive);Link(positive,upper,"true");Link(positive,exit,"false");Chain(upper,upperDiv,withinUpper);
                Link(withinUpper,lower,"true");Link(withinUpper,zero,"false");Chain(lower,lowerDiv,withinLower);
                Link(withinLower,copy,"true");Link(withinLower,zero,"false");Chain(copy,multiply,yes,exit);Link(zero,exit);
            }
            {
                double y=3900;
                var row=Param("GraphRecipeRow");var column=Param("GraphRecipeColumn");var rows=Param("GraphRecipeRows",10);
                var columns=Param("GraphRecipeColumns",10);var dr=Param("GraphRecipeDeltaRow",1);var dc=Param("GraphRecipeDeltaColumn");
                var nextRow=Param("GraphRecipeNextRow");var nextColumn=Param("GraphRecipeNextColumn");var valid=Param("GraphRecipeValid");
                var entry=Node(GraphNodeTypes.FunctionEntry,40,y);Declare("GraphRecipeGridNeighbor","GraphRecipeGridNeighborHelp",entry,[row,column,rows,columns,dr,dc],[nextRow,nextColumn,valid]);
                GraphNode[] sourceChecks=[CompareValue(GraphNodeTypes.BranchIntGe,row.Id,0,1,y),Compare(GraphNodeTypes.BranchIntLt,row.Id,rows.Id,2,y),
                    CompareValue(GraphNodeTypes.BranchIntGe,column.Id,0,3,y),Compare(GraphNodeTypes.BranchIntLt,column.Id,columns.Id,4,y),
                    CompareValue(GraphNodeTypes.BranchIntGe,dr.Id,-1,5,y),CompareValue(GraphNodeTypes.BranchIntLe,dr.Id,1,6,y),
                    CompareValue(GraphNodeTypes.BranchIntGe,dc.Id,-1,7,y),CompareValue(GraphNodeTypes.BranchIntLe,dc.Id,1,8,y)];
                var copyRow=Set(nextRow.Id,row.Id,9,y);var addRow=Arithmetic(GraphNodeTypes.AddInt,nextRow.Id,dr.Id,10,y);
                var copyColumn=Set(nextColumn.Id,column.Id,11,y);var addColumn=Arithmetic(GraphNodeTypes.AddInt,nextColumn.Id,dc.Id,12,y);
                GraphNode[] destChecks=[CompareValue(GraphNodeTypes.BranchIntGe,nextRow.Id,0,13,y),Compare(GraphNodeTypes.BranchIntLt,nextRow.Id,rows.Id,14,y),
                    CompareValue(GraphNodeTypes.BranchIntGe,nextColumn.Id,0,15,y),Compare(GraphNodeTypes.BranchIntLt,nextColumn.Id,columns.Id,16,y)];
                var yes=Value(valid.Id,1,17,y);var zeroRow=Value(nextRow.Id,0,15,y+250);var zeroColumn=Value(nextColumn.Id,0,16,y+250);
                var exit=Node(GraphNodeTypes.ReturnFunction,5980,y+500);
                Guard(entry,sourceChecks,copyRow,exit);Chain(copyRow,addRow,copyColumn,addColumn);
                Guard(addColumn,destChecks,yes,zeroRow);Link(yes,exit);Chain(zeroRow,zeroColumn,exit);
            }
            {
                double y=4800;
                var al=Param("GraphRecipeRectLeftA");var at=Param("GraphRecipeRectTopA");var ar=Param("GraphRecipeRectRightA",10);var ab=Param("GraphRecipeRectBottomA",10);
                var bl=Param("GraphRecipeRectLeftB");var bt=Param("GraphRecipeRectTopB");var br=Param("GraphRecipeRectRightB",10);var bb=Param("GraphRecipeRectBottomB",10);
                var left=Param("GraphRecipeRectLeft");var top=Param("GraphRecipeRectTop");var right=Param("GraphRecipeRectRight");var bottom=Param("GraphRecipeRectBottom");
                var valid=Param("GraphRecipeValid");var entry=Node(GraphNodeTypes.FunctionEntry,40,y);
                Declare("GraphRecipeRectIntersection","GraphRecipeRectIntersectionHelp",entry,[al,at,ar,ab,bl,bt,br,bb],[left,top,right,bottom,valid]);
                GraphNode[] checks=[Compare(GraphNodeTypes.BranchIntLt,al.Id,ar.Id,1,y),Compare(GraphNodeTypes.BranchIntLt,at.Id,ab.Id,2,y),
                    Compare(GraphNodeTypes.BranchIntLt,bl.Id,br.Id,3,y),Compare(GraphNodeTypes.BranchIntLt,bt.Id,bb.Id,4,y),
                    Compare(GraphNodeTypes.BranchIntLt,al.Id,br.Id,5,y),Compare(GraphNodeTypes.BranchIntLt,bl.Id,ar.Id,6,y),
                    Compare(GraphNodeTypes.BranchIntLt,at.Id,bb.Id,7,y),Compare(GraphNodeTypes.BranchIntLt,bt.Id,ab.Id,8,y)];
                var exit=Node(GraphNodeTypes.ReturnFunction,40+22*330,y+500);
                var pickLeft=Compare(GraphNodeTypes.BranchIntGe,al.Id,bl.Id,9,y);
                Guard(entry,checks,pickLeft,exit);
                GraphNode Pick(GraphNode choice,GraphFunctionParameter first,GraphFunctionParameter second,GraphFunctionParameter dest,int column)
                {
                    var takeFirst=Set(dest.Id,first.Id,column,y);var takeSecond=Set(dest.Id,second.Id,column,y+250);
                    var join=ArithmeticValue(GraphNodeTypes.AddInt,dest.Id,0,column+1,y+250);
                    Link(choice,takeFirst,"true");Link(choice,takeSecond,"false");Link(takeFirst,join);Link(takeSecond,join);return join;
                }
                var last=Pick(pickLeft,al,bl,left,10);
                var pickTop=Compare(GraphNodeTypes.BranchIntGe,at.Id,bt.Id,12,y);Link(last,pickTop);
                last=Pick(pickTop,at,bt,top,13);
                var pickRight=Compare(GraphNodeTypes.BranchIntLe,ar.Id,br.Id,15,y);Link(last,pickRight);
                last=Pick(pickRight,ar,br,right,16);
                var pickBottom=Compare(GraphNodeTypes.BranchIntLe,ab.Id,bb.Id,18,y);Link(last,pickBottom);
                last=Pick(pickBottom,ab,bb,bottom,19);
                var yes=Value(valid.Id,1,21,y);Chain(last,yes,exit);
            }
        }

        if(group==Group.Timing)
        {
            // Validate nonnegative elapsed values and positive divisors before any arithmetic.
            void Guard(GraphNode entry,GraphNode[] checks,GraphNode success,GraphNode fail)
            {
                Link(entry,checks[0]);
                for(int i=0;i<checks.Length;i++)
                {Link(checks[i],i+1<checks.Length?checks[i+1]:success,"true");Link(checks[i],fail,"false");}
            }
            {
                double y=400;
                var elapsed=Param("GraphRecipeElapsedTicks");var rate=Param("GraphRecipeTicksPerSecond",60);
                var minutes=Param("GraphRecipeMinutes");var seconds=Param("GraphRecipeSeconds");var subticks=Param("GraphRecipeSubticks");var valid=Param("GraphRecipeValid");
                var entry=Node(GraphNodeTypes.FunctionEntry,40,y);Declare("GraphRecipeClockParts","GraphRecipeClockPartsHelp",entry,[elapsed,rate],[minutes,seconds,subticks,valid]);
                var first=Set(minutes.Id,elapsed.Id,3,y);
                var exit=Node(GraphNodeTypes.ReturnFunction,40+13*330,y+250);
                Guard(entry,[CompareValue(GraphNodeTypes.BranchIntGe,elapsed.Id,0,1,y),CompareValue(GraphNodeTypes.BranchIntGt,rate.Id,0,2,y)],first,exit);
                Chain(first,Arithmetic(GraphNodeTypes.DivideInt,minutes.Id,rate.Id,4,y),Set(seconds.Id,minutes.Id,5,y),
                    ArithmeticValue(GraphNodeTypes.DivideInt,minutes.Id,60,6,y),ArithmeticValue(GraphNodeTypes.ModuloInt,seconds.Id,60,7,y),
                    Set(subticks.Id,elapsed.Id,8,y),Arithmetic(GraphNodeTypes.ModuloInt,subticks.Id,rate.Id,9,y),
                    Value(valid.Id,1,10,y),exit);
            }
            {
                double y=1250;
                var seconds=Param("GraphRecipeDurationSeconds",1);var rate=Param("GraphRecipeTicksPerSecond",60);
                var ticks=Param("GraphRecipeDurationTicksValue");var valid=Param("GraphRecipeValid");
                var entry=Node(GraphNodeTypes.FunctionEntry,40,y);Declare("GraphRecipeDurationToTicks","GraphRecipeDurationToTicksHelp",entry,[seconds,rate],[ticks,valid]);
                // Test representability with a private input copy before multiplication.
                var max=Value(ticks.Id,int.MaxValue,3,y);
                var divide=Arithmetic(GraphNodeTypes.DivideInt,ticks.Id,rate.Id,4,y);
                var fits=Compare(GraphNodeTypes.BranchIntLe,seconds.Id,ticks.Id,5,y);
                var copy=Set(ticks.Id,seconds.Id,6,y);var zero=Value(ticks.Id,0,6,y+250);
                var exit=Node(GraphNodeTypes.ReturnFunction,40+10*330,y+250);
                Guard(entry,[CompareValue(GraphNodeTypes.BranchIntGe,seconds.Id,0,1,y),CompareValue(GraphNodeTypes.BranchIntGt,rate.Id,0,2,y)],max,exit);
                Chain(max,divide,fits);Link(fits,copy,"true");Link(fits,zero,"false");Link(zero,exit);
                Chain(copy,Arithmetic(GraphNodeTypes.MultiplyInt,ticks.Id,rate.Id,7,y),Value(valid.Id,1,8,y),exit);
            }
            {
                double y=2100;
                var elapsed=Param("GraphRecipeElapsedTicks");var period=Param("GraphRecipePeriodTicks",60);
                var count=Param("GraphRecipeCompletedPeriods");var phase=Param("GraphRecipePhaseTicks");var valid=Param("GraphRecipeValid");
                var entry=Node(GraphNodeTypes.FunctionEntry,40,y);Declare("GraphRecipePeriodCount","GraphRecipePeriodCountHelp",entry,[elapsed,period],[count,phase,valid]);
                var first=Set(count.Id,elapsed.Id,3,y);var exit=Node(GraphNodeTypes.ReturnFunction,40+9*330,y+250);
                Guard(entry,[CompareValue(GraphNodeTypes.BranchIntGe,elapsed.Id,0,1,y),CompareValue(GraphNodeTypes.BranchIntGt,period.Id,0,2,y)],first,exit);
                Chain(first,Arithmetic(GraphNodeTypes.DivideInt,count.Id,period.Id,4,y),Set(phase.Id,elapsed.Id,5,y),
                    Arithmetic(GraphNodeTypes.ModuloInt,phase.Id,period.Id,6,y),Value(valid.Id,1,7,y),exit);
            }
            {
                double y=2950;
                var elapsed=Param("GraphRecipeElapsedTicks");var frameTicks=Param("GraphRecipeTicksPerFrame",4);var count=Param("GraphRecipeCount",8);
                var frame=Param("GraphRecipeFrameIndex");var cycles=Param("GraphRecipeCompletedPeriods");var valid=Param("GraphRecipeValid");
                var entry=Node(GraphNodeTypes.FunctionEntry,40,y);Declare("GraphRecipeTimedFrame","GraphRecipeTimedFrameHelp",entry,[elapsed,frameTicks,count],[frame,cycles,valid]);
                // Divide first: frame duration times frame count need not fit in Int32.
                var first=Set(frame.Id,elapsed.Id,4,y);var exit=Node(GraphNodeTypes.ReturnFunction,40+11*330,y+250);
                Guard(entry,[CompareValue(GraphNodeTypes.BranchIntGe,elapsed.Id,0,1,y),CompareValue(GraphNodeTypes.BranchIntGt,frameTicks.Id,0,2,y),
                    CompareValue(GraphNodeTypes.BranchIntGt,count.Id,0,3,y)],first,exit);
                Chain(first,Arithmetic(GraphNodeTypes.DivideInt,frame.Id,frameTicks.Id,5,y),Set(cycles.Id,frame.Id,6,y),
                    Arithmetic(GraphNodeTypes.DivideInt,cycles.Id,count.Id,7,y),Arithmetic(GraphNodeTypes.ModuloInt,frame.Id,count.Id,8,y),
                    Value(valid.Id,1,9,y),exit);
            }
            {
                double y=3800;
                var elapsed=Param("GraphRecipeElapsedTicks");var period=Param("GraphRecipePeriodTicks",60);
                var from=Param("GraphRecipeWindowStart",10);var to=Param("GraphRecipeWindowEnd",30);
                var active=Param("GraphRecipeWindowActive");var phase=Param("GraphRecipePhaseTicks");var valid=Param("GraphRecipeValid");
                var entry=Node(GraphNodeTypes.FunctionEntry,40,y);Declare("GraphRecipeCycleWindow","GraphRecipeCycleWindowHelp",entry,[elapsed,period,from,to],[active,phase,valid]);
                GraphNode[] checks=[CompareValue(GraphNodeTypes.BranchIntGe,elapsed.Id,0,1,y),CompareValue(GraphNodeTypes.BranchIntGt,period.Id,0,2,y),
                    CompareValue(GraphNodeTypes.BranchIntGe,from.Id,0,3,y),Compare(GraphNodeTypes.BranchIntLt,from.Id,period.Id,4,y),
                    CompareValue(GraphNodeTypes.BranchIntGe,to.Id,0,5,y),Compare(GraphNodeTypes.BranchIntLe,to.Id,period.Id,6,y)];
                var first=Set(phase.Id,elapsed.Id,7,y);var exit=Node(GraphNodeTypes.ReturnFunction,40+16*330,y+500);
                Guard(entry,checks,first,exit);
                var wrap=Compare(GraphNodeTypes.BranchIntGt,from.Id,to.Id,10,y);
                Chain(first,Arithmetic(GraphNodeTypes.ModuloInt,phase.Id,period.Id,8,y),Value(valid.Id,1,9,y),wrap);
                var ordinaryMin=Compare(GraphNodeTypes.BranchIntGe,phase.Id,from.Id,11,y);
                var ordinaryMax=Compare(GraphNodeTypes.BranchIntLt,phase.Id,to.Id,12,y);
                var wrappedMin=Compare(GraphNodeTypes.BranchIntGe,phase.Id,from.Id,11,y+500);
                var wrappedMax=Compare(GraphNodeTypes.BranchIntLt,phase.Id,to.Id,12,y+500);
                var yes=Value(active.Id,1,14,y+250);
                Link(wrap,wrappedMin,"true");Link(wrap,ordinaryMin,"false");
                Link(ordinaryMin,ordinaryMax,"true");Link(ordinaryMin,exit,"false");Link(ordinaryMax,yes,"true");Link(ordinaryMax,exit,"false");
                Link(wrappedMin,yes,"true");Link(wrappedMin,wrappedMax,"false");Link(wrappedMax,yes,"true");Link(wrappedMax,exit,"false");Link(yes,exit);
            }
            {
                double y=4850;
                var elapsed=Param("GraphRecipeElapsedTicks");var total=Param("GraphRecipeDurationTicksValue",600);var rate=Param("GraphRecipeTicksPerSecond",60);
                var remaining=Param("GraphRecipeRemainingTicks");var seconds=Param("GraphRecipeSeconds");var expired=Param("GraphRecipeExpired");var valid=Param("GraphRecipeValid");
                var entry=Node(GraphNodeTypes.FunctionEntry,40,y);Declare("GraphRecipeCountdownParts","GraphRecipeCountdownPartsHelp",entry,[elapsed,total,rate],[remaining,seconds,expired,valid]);
                var yes=Value(valid.Id,1,4,y);var exit=Node(GraphNodeTypes.ReturnFunction,40+15*330,y+250);
                Guard(entry,[CompareValue(GraphNodeTypes.BranchIntGe,elapsed.Id,0,1,y),CompareValue(GraphNodeTypes.BranchIntGe,total.Id,0,2,y),
                    CompareValue(GraphNodeTypes.BranchIntGt,rate.Id,0,3,y)],yes,exit);
                var done=Compare(GraphNodeTypes.BranchIntGe,elapsed.Id,total.Id,5,y);Link(yes,done);
                var endFlag=Value(expired.Id,1,6,y+500);Link(done,endFlag,"true");Link(endFlag,exit);
                var first=Set(remaining.Id,total.Id,6,y);Link(done,first,"false");
                // After subtracting nonnegative elapsed from a larger total, rounding uses remainder rather than adding rate.
                var remainder=Set(elapsed.Id,remaining.Id,10,y);
                var hasRemainder=CompareValue(GraphNodeTypes.BranchIntGt,elapsed.Id,0,12,y);
                Chain(first,Arithmetic(GraphNodeTypes.SubtractInt,remaining.Id,elapsed.Id,7,y),Set(seconds.Id,remaining.Id,8,y),
                    Arithmetic(GraphNodeTypes.DivideInt,seconds.Id,rate.Id,9,y),remainder,
                    Arithmetic(GraphNodeTypes.ModuloInt,elapsed.Id,rate.Id,11,y),hasRemainder);
                var round=ArithmeticValue(GraphNodeTypes.AddInt,seconds.Id,1,13,y);
                Link(hasRemainder,round,"true");Link(hasRemainder,exit,"false");Link(round,exit);
            }
        }

        if(group==Group.Numbers)
        {
            // Validate every bound before operating; rejected inputs leave zero outputs.
            void Guard(GraphNode entry,GraphNode[] checks,GraphNode success,GraphNode fail)
            {
                Link(entry,checks[0]);
                for(int i=0;i<checks.Length;i++)
                {Link(checks[i],i+1<checks.Length?checks[i+1]:success,"true");Link(checks[i],fail,"false");}
            }
            {
                double y=400;
                var amount=Param("GraphRecipeAmount");var divisor=Param("GraphRecipeDivisor",4);
                var result=Param("GraphRecipeResult");var valid=Param("GraphRecipeValid");
                var entry=Node(GraphNodeTypes.FunctionEntry,40,y);Declare("GraphRecipeCeilingDivide","GraphRecipeCeilingDivideHelp",entry,[amount,divisor],[result,valid]);
                var first=Set(result.Id,amount.Id,3,y);var exit=Node(GraphNodeTypes.ReturnFunction,40+11*330,y+250);
                Guard(entry,[CompareValue(GraphNodeTypes.BranchIntGe,amount.Id,0,1,y),CompareValue(GraphNodeTypes.BranchIntGt,divisor.Id,0,2,y)],first,exit);
                var remainder=Arithmetic(GraphNodeTypes.ModuloInt,amount.Id,divisor.Id,5,y);
                var nonzero=CompareValue(GraphNodeTypes.BranchIntGt,amount.Id,0,6,y);
                Chain(first,Arithmetic(GraphNodeTypes.DivideInt,result.Id,divisor.Id,4,y),remainder,nonzero);
                var round=ArithmeticValue(GraphNodeTypes.AddInt,result.Id,1,7,y);
                var yes=Value(valid.Id,1,8,y+250);
                Link(nonzero,round,"true");Link(nonzero,yes,"false");Chain(round,yes,exit);
            }
            {
                double y=1250;
                var a=Param("GraphRecipeFirst");var b=Param("GraphRecipeSecond");var result=Param("GraphRecipeResult");
                var entry=Node(GraphNodeTypes.FunctionEntry,40,y);Declare("GraphRecipeSaturatingSubtract","GraphRecipeSaturatingSubtractHelp",entry,[a,b],[result]);
                // MIN+b is representable when b>0; MAX+b is representable when b<0.
                var positive=CompareValue(GraphNodeTypes.BranchIntGt,b.Id,0,1,y);
                var negative=CompareValue(GraphNodeTypes.BranchIntLt,b.Id,0,2,y+500);
                var min=Value(result.Id,int.MinValue,2,y);var max=Value(result.Id,int.MaxValue,3,y+500);
                var minAdd=Arithmetic(GraphNodeTypes.AddInt,result.Id,b.Id,3,y);
                var maxAdd=Arithmetic(GraphNodeTypes.AddInt,result.Id,b.Id,4,y+500);
                var below=Compare(GraphNodeTypes.BranchIntLt,a.Id,result.Id,4,y);
                var above=Compare(GraphNodeTypes.BranchIntGt,a.Id,result.Id,5,y+500);
                var low=Value(result.Id,int.MinValue,5,y);var high=Value(result.Id,int.MaxValue,6,y+500);
                var subtract=Set(result.Id,a.Id,7,y+250);var exit=Node(GraphNodeTypes.ReturnFunction,40+9*330,y+250);
                Link(entry,positive);Link(positive,min,"true");Link(positive,negative,"false");Chain(min,minAdd,below);
                Link(below,low,"true");Link(below,subtract,"false");Link(low,exit);
                Link(negative,max,"true");Link(negative,subtract,"false");Chain(max,maxAdd,above);
                Link(above,high,"true");Link(above,subtract,"false");Link(high,exit);
                Chain(subtract,Arithmetic(GraphNodeTypes.SubtractInt,result.Id,b.Id,8,y+250),exit);
            }
            {
                double y=2100;
                var amount=Param("GraphRecipeAmount");var percent=Param("GraphRecipePercent",50);
                var result=Param("GraphRecipeResult");var valid=Param("GraphRecipeValid");
                var entry=Node(GraphNodeTypes.FunctionEntry,40,y);Declare("GraphRecipePercentOf","GraphRecipePercentOfHelp",entry,[amount,percent],[result,valid]);
                // q*percent + remainder*percent/100 is exact and never exceeds amount.
                var first=Set(result.Id,amount.Id,4,y);var exit=Node(GraphNodeTypes.ReturnFunction,40+14*330,y+250);
                Guard(entry,[CompareValue(GraphNodeTypes.BranchIntGe,amount.Id,0,1,y),CompareValue(GraphNodeTypes.BranchIntGe,percent.Id,0,2,y),
                    CompareValue(GraphNodeTypes.BranchIntLe,percent.Id,100,3,y)],first,exit);
                Chain(first,ArithmeticValue(GraphNodeTypes.DivideInt,result.Id,100,5,y),
                    Arithmetic(GraphNodeTypes.MultiplyInt,result.Id,percent.Id,6,y),
                    ArithmeticValue(GraphNodeTypes.ModuloInt,amount.Id,100,7,y),
                    Arithmetic(GraphNodeTypes.MultiplyInt,amount.Id,percent.Id,8,y),
                    ArithmeticValue(GraphNodeTypes.DivideInt,amount.Id,100,9,y),
                    Arithmetic(GraphNodeTypes.AddInt,result.Id,amount.Id,10,y),Value(valid.Id,1,11,y),exit);
            }
            {
                double y=2950;
                var amount=Param("GraphRecipeAmount");var unit=Param("GraphRecipeMultiple",10);
                var lower=Param("GraphRecipeLowerMultiple");var upper=Param("GraphRecipeUpperMultiple");var valid=Param("GraphRecipeValid");
                var entry=Node(GraphNodeTypes.FunctionEntry,40,y);Declare("GraphRecipeNeighborMultiples","GraphRecipeNeighborMultiplesHelp",entry,[amount,unit],[lower,upper,valid]);
                var first=Set(lower.Id,amount.Id,3,y);var exit=Node(GraphNodeTypes.ReturnFunction,40+15*330,y+250);
                Guard(entry,[CompareValue(GraphNodeTypes.BranchIntGe,amount.Id,0,1,y),CompareValue(GraphNodeTypes.BranchIntGt,unit.Id,0,2,y)],first,exit);
                var exact=CompareValue(GraphNodeTypes.BranchIntEq,amount.Id,0,6,y);
                Chain(first,Arithmetic(GraphNodeTypes.ModuloInt,amount.Id,unit.Id,4,y),
                    Arithmetic(GraphNodeTypes.SubtractInt,lower.Id,amount.Id,5,y),exact);
                var copy=Set(upper.Id,lower.Id,11,y);var yes=Value(valid.Id,1,13,y);
                Link(exact,copy,"true");
                var limit=Value(upper.Id,int.MaxValue,7,y+500);
                var fits=Compare(GraphNodeTypes.BranchIntLe,lower.Id,upper.Id,9,y+500);
                Link(exact,limit,"false");Chain(limit,Arithmetic(GraphNodeTypes.SubtractInt,upper.Id,unit.Id,8,y+500),fits);
                var no=Value(upper.Id,0,10,y+500);Link(fits,no,"false");Link(no,exit);
                var prior=Set(upper.Id,lower.Id,10,y+250);Link(fits,prior,"true");
                Chain(prior,Arithmetic(GraphNodeTypes.AddInt,upper.Id,unit.Id,12,y+250),yes);Chain(copy,yes,exit);
            }
            {
                double y=3800;
                var total=Param("GraphRecipeTotal");var count=Param("GraphRecipeRecipientCount",3);var index=Param("GraphRecipeIndex");
                var share=Param("GraphRecipeShare");var valid=Param("GraphRecipeValid");
                var entry=Node(GraphNodeTypes.FunctionEntry,40,y);Declare("GraphRecipeFairShare","GraphRecipeFairShareHelp",entry,[total,count,index],[share,valid]);
                var first=Set(share.Id,total.Id,5,y);var exit=Node(GraphNodeTypes.ReturnFunction,40+13*330,y+250);
                Guard(entry,[CompareValue(GraphNodeTypes.BranchIntGe,total.Id,0,1,y),CompareValue(GraphNodeTypes.BranchIntGt,count.Id,0,2,y),
                    CompareValue(GraphNodeTypes.BranchIntGe,index.Id,0,3,y),Compare(GraphNodeTypes.BranchIntLt,index.Id,count.Id,4,y)],first,exit);
                var extra=Compare(GraphNodeTypes.BranchIntLt,index.Id,total.Id,8,y);
                Chain(first,Arithmetic(GraphNodeTypes.DivideInt,share.Id,count.Id,6,y),Arithmetic(GraphNodeTypes.ModuloInt,total.Id,count.Id,7,y),extra);
                var add=ArithmeticValue(GraphNodeTypes.AddInt,share.Id,1,9,y);var yes=Value(valid.Id,1,10,y+250);
                Link(extra,add,"true");Link(extra,yes,"false");Chain(add,yes,exit);
            }
            {
                double y=4650;
                var a=Param("GraphRecipeFirst");var b=Param("GraphRecipeSecond");var result=Param("GraphRecipeResult");var valid=Param("GraphRecipeValid");
                var entry=Node(GraphNodeTypes.FunctionEntry,40,y);Declare("GraphRecipeCheckedProduct","GraphRecipeCheckedProductHelp",entry,[a,b],[result,valid]);
                var az=CompareValue(GraphNodeTypes.BranchIntEq,a.Id,0,1,y);var bz=CompareValue(GraphNodeTypes.BranchIntEq,b.Id,0,2,y);
                var ap=CompareValue(GraphNodeTypes.BranchIntGt,a.Id,0,3,y);var bpPositive=CompareValue(GraphNodeTypes.BranchIntGt,b.Id,0,4,y);
                var bpNegative=CompareValue(GraphNodeTypes.BranchIntGt,b.Id,0,4,y+750);
                var zero=Value(result.Id,0,11,y+1000);var yes=Value(valid.Id,1,13,y+250);var exit=Node(GraphNodeTypes.ReturnFunction,40+15*330,y+500);
                var multiply=Set(result.Id,a.Id,11,y+250);
                var no=Value(result.Id,0,12,y+1000);Link(no,exit);
                // Only divide MAX by nonzero b or MIN by a strictly positive divisor; MIN/-1 is never attempted.
                void Bound(GraphNode from,string port,int limit,Guid divisor,Guid value,string comparison,int row)
                {
                    var set=Value(result.Id,limit,5,y+row);var divide=Arithmetic(GraphNodeTypes.DivideInt,result.Id,divisor,6,y+row);
                    var fits=Compare(comparison,value,result.Id,7,y+row);
                    Link(from,set,port);Chain(set,divide,fits);Link(fits,multiply,"true");Link(fits,no,"false");
                }
                Link(entry,az);Link(az,zero,"true");Link(az,bz,"false");Link(bz,zero,"true");Link(bz,ap,"false");
                Link(ap,bpPositive,"true");Link(ap,bpNegative,"false");
                Bound(bpPositive,"true",int.MaxValue,b.Id,a.Id,GraphNodeTypes.BranchIntLe,0);
                Bound(bpPositive,"false",int.MinValue,a.Id,b.Id,GraphNodeTypes.BranchIntGe,250);
                Bound(bpNegative,"true",int.MinValue,b.Id,a.Id,GraphNodeTypes.BranchIntGe,750);
                Bound(bpNegative,"false",int.MaxValue,b.Id,a.Id,GraphNodeTypes.BranchIntGe,1000);
                Chain(multiply,Arithmetic(GraphNodeTypes.MultiplyInt,result.Id,b.Id,12,y+250),yes,exit);Link(zero,yes);
            }
        }

        // Catalog functions are not called until the user imports and wires one into a scene.
        var start=Node(GraphNodeTypes.Start,40,40);var end=Node(GraphNodeTypes.End,370,40);Link(start,end);
        var graph=new GraphDocument{Format="forge-graph",SchemaVersion=1,GraphId=Guid.NewGuid(),Name=T(group switch{Group.Resources=>"GraphFunctionLibraryGameplay",Group.States=>"GraphFunctionLibraryStates",Group.Motion=>"GraphFunctionLibraryMotion",Group.Progression=>"GraphFunctionLibraryProgression",Group.Interface=>"GraphFunctionLibraryInterface",Group.Character=>"GraphFunctionLibraryCharacter",Group.Commerce=>"GraphFunctionLibraryCommerce",Group.Decisions=>"GraphFunctionLibraryDecisions",Group.Spatial=>"GraphFunctionLibrarySpatial",Group.Timing=>"GraphFunctionLibraryTiming",Group.Numbers=>"GraphFunctionLibraryNumbers",_=>"GraphFunctionLibraryBuiltIn"}),
            Variables=[],Functions=functions.Select(f=>f.Write()).ToArray(),Events=[new GraphEvent{Id=Guid.NewGuid(),
                EntryNodeId=start.Id,EventTypeId=GraphNodeTypes.Start,Name="Start",PayloadParameters=[]}],
            Nodes=nodes.ToArray(),Connections=edges.ToArray(),ExposedParameters=[]};
        graph=GraphNodeNotes.Write(graph,notes);
        GraphCompiler.Compile(graph);
        return graph;
    }
}
