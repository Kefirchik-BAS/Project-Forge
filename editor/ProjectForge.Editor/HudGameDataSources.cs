using ProjectForge.GameUI;
using ProjectForge.VisualLogic;

namespace ProjectForge.Editor;

/// <summary>Exact authored HUD binding options, never name-matched graph identities or invented live values.</summary>
internal static class HudGameDataSources
{
    internal sealed record Row(HudBinding Binding,string Title,string Label,string Detail,int Sample,int Low,int High,
        ProjectSharedKeyReference[] References)
    {
        public override string ToString()=>Title;
    }
    internal enum Mode { Counter,Meter,Rebind }
    internal sealed record Request(Row Source,Mode Mode,string Caption,int Low,int High,HudAnchor Anchor);
    private static string T(string key)=>EditorLocalization.Get(key);
    private static string Safe(string value)=>PortalRepairWindow.Destination.Safe(value);

    /// <summary>Graph Int32 declarations are strictly scene-local; shared public literals retain actual cross-scene writers.</summary>
    internal static Row[] Rows(GraphDocument? graph,ForgeSceneEntity[] entities,ProjectSharedKeyReport report)
    {
        var owned=HudEditorWindow.ParameterRows(graph,entities).ToDictionary(r=>r.Id);
        var rows=new List<Row>();
        foreach(var variable in graph?.Variables??[])
        {
            if(variable.DataType!="Int32")continue;
            int sample=variable.DefaultValue is {ValueKind:System.Text.Json.JsonValueKind.Number} number&&number.TryGetInt32(out int actual)?actual:0;
            owned.TryGetValue(variable.Id,out var parameter);
            string label=parameter?.Label??variable.Name;
            string title=parameter?.Caption??Safe(variable.Name)+" ["+variable.Id.ToString("N")[..8]+"]";
            var refs=(graph?.Nodes??[]).Where(node=>node is not null).SelectMany(node=>SceneGraphDraft.VariableReferences(node)
                .Where(reference=>reference.Id==variable.Id).Select(reference=>GraphEditorWindow.NodeLabel(node.NodeTypeId)+" · "+
                    T(reference.Role)+" · "+node.Id.ToString("D"))).Take(25).ToArray();
            string detail=T("HudDataLocalScope")+"\n"+variable.Id.ToString("D")+"\n"+
                EditorLocalization.Format("HudDataDefault",sample)+"\n"+string.Join("\n",refs.Take(24));
            if(refs.Length>24)detail+="\n"+T("SharedKeyDetailsClipped");
            rows.Add(new(new HudBinding{Source=HudValueSource.GraphInt,VariableId=variable.Id},title,Safe(label),detail,sample,
                parameter?.Low??Math.Min(0,sample),parameter?.High??Math.Max(100,sample),[]));
        }
        foreach(var row in report.Rows)
        {
            int writers=row.References.Sum(r=>r.Usage.GraphWrites+r.Usage.BehaviourWrites);
            int sample=row.InitialValue??0;
            string detail=T("HudDataSharedScope")+"\n"+EditorLocalization.Format("HudDataWriterCount",writers)+"\n"+
                (row.InitialValue is int initial?EditorLocalization.Format("SessionDefaultValue",initial)+"\n":"")+(writers==0?T(row.InitialValue.HasValue?"SessionDefaultNoWriter":"HudDataNoWriter")+"\n":"")+string.Join("\n\n",row.References.Take(12).Select(reference=>
                    Safe(reference.SceneName)+" ("+Safe(reference.SceneFile)+") · "+reference.SceneId.ToString("D")+"\n"+
                    EditorLocalization.Format("SessionKeyCatalogRow",row.Key,reference.Usage.GraphReads,reference.Usage.GraphWrites,
                        reference.Usage.HudReads,reference.Usage.BehaviourReads,reference.Usage.BehaviourWrites)+"\n"+
                    string.Join("\n",(reference.Sites??[]).Where(site=>site.Writes).Take(8).Select(site=>
                        (site.Kind=="SharedKeySiteGraph"?GraphEditorWindow.NodeLabel(site.Label.Split(" · ",2)[0]):Safe(site.Label))+
                        " · "+site.Id.ToString("D")))));
            if(row.References.Length>12||row.References.Any(r=>r.SitesTruncated||(r.Sites??[]).Count(site=>site.Writes)>8))detail+="\n"+T("SharedKeyDetailsClipped");
            rows.Add(new(new HudBinding{Source=HudValueSource.SessionInt,SessionKey=row.Key},row.Caption,row.Key,detail,sample,Math.Min(0,sample),Math.Max(100,sample),row.References));
        }
        return rows.ToArray();
    }
    internal static bool Matches(Row row,string? query,int filter)=> (filter==0||filter==1&&row.Binding.Source==HudValueSource.GraphInt||
        filter==2&&row.Binding.Source==HudValueSource.SessionInt)&&
        (query??"").Trim().Split((char[]?)null,StringSplitOptions.RemoveEmptyEntries).All(term=>
            (row.Title+" "+row.Detail).Contains(term,StringComparison.OrdinalIgnoreCase));

    internal static HudText[] Elements(HudDocument document)=>document.Texts.Concat(document.Images).Concat(document.Meters).Concat(document.Buttons).ToArray();

    /// <summary>Retain the selected identity when rebinding; new elements require actual nonoverlapping positions at supported aspects.</summary>
    internal static HudDocument? Create(HudDocument source,Request request,Guid newId,Guid? targetId,bool canRebind)
    {
        if(!Enum.IsDefined(request.Mode)||request.Caption.Length>280||request.Caption.Any(char.IsControl)||
            request.Source.Binding.Source is not (HudValueSource.GraphInt or HudValueSource.SessionInt))return null;
        if(request.Mode==Mode.Rebind)
        {
            if(!canRebind||targetId is not Guid id)return null;
            var target=Elements(source).SingleOrDefault(e=>e.Id==id);
            if(target is null or HudButton or HudImage)return null;
            if(target is HudMeter&&request.Low>=request.High)return null;
            HudText replacement=target is HudMeter meter?meter with{Binding=request.Source.Binding,Minimum=request.Low,Maximum=request.High}:
                target with{Binding=request.Source.Binding};
            if(target==replacement)return null;
            var candidate=source with{Texts=source.Texts.Select(t=>t.Id==id?replacement:t).ToArray(),
                Meters=source.Meters.Select(m=>m.Id==id?(HudMeter)replacement:m).ToArray()};
            HudLayout.Validate(candidate);return candidate;
        }
        bool meterMode=request.Mode==Mode.Meter;
        if(newId==Guid.Empty||Elements(source).Any(x=>x.Id==newId)||
            (meterMode?source.Meters.Length>=HudLayout.MaxMeters||request.Low>=request.High:source.Texts.Length>=HudLayout.MaxTexts)||
            request.Anchor is not (HudAnchor.TopLeft or HudAnchor.TopRight or HudAnchor.BottomLeft or HudAnchor.BottomRight))return null;
        double height=meterMode?38:30;
        for(double top=12;top+height<=HudLayout.ReferenceHeight-12;top+=height+6)
        {
            var item=new HudText{Id=newId,Text=request.Caption,Binding=request.Source.Binding,Anchor=request.Anchor,OffsetX=12,OffsetY=top,
                Width=240,Height=height,FontSize=16,Color="#FFFFFF"};
            HudDocument candidate=meterMode?source with{Meters=[..source.Meters,new HudMeter{Id=item.Id,Text=item.Text,Binding=item.Binding,
                Anchor=item.Anchor,OffsetX=item.OffsetX,OffsetY=item.OffsetY,Width=item.Width,Height=item.Height,FontSize=item.FontSize,Color=item.Color,
                Fill="#397E6D",Background="#263142",Minimum=request.Low,Maximum=request.High}]}:source with{Texts=[..source.Texts,item]};
            if(Fits(candidate,newId))return candidate;
        }
        return null;
    }
    private static bool Fits(HudDocument candidate,Guid id)
    {
        foreach(var (w,h) in new (double,double)[]{(960,540),(640,420),(420,640),(1280,480)})
        {
            var placements=HudLayout.Arrange(candidate,w,h);var added=placements.Single(p=>p.Element.Id==id);
            foreach(var p in placements.Where(p=>p.Element.Id!=id))
            {
                double angle=p.Element.Rotation*Math.PI/180,c=Math.Abs(Math.Cos(angle)),s=Math.Abs(Math.Sin(angle));
                double halfW=(p.Width*c+p.Height*s)/2,halfH=(p.Width*s+p.Height*c)/2;
                double x=p.X+p.Width/2,y=p.Y+p.Height/2;
                if(Math.Min(added.X+added.Width,x+halfW)-Math.Max(added.X,x-halfW)>.001&&
                   Math.Min(added.Y+added.Height,y+halfH)-Math.Max(added.Y,y-halfH)>.001)return false;
            }
        }
        return true;
    }
}
