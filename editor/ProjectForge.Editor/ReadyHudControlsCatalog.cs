using ProjectForge.GameUI;

namespace ProjectForge.Editor;

/// <summary>Ready editable HUD button groups. Labels and colors never imply that game actions are already connected.</summary>
internal static class ReadyHudControlsCatalog
{
    internal enum Role { Normal, Primary, Danger }
    internal enum Arrangement { Column, Row, Grid2 }
    internal enum ShelfFilter { All, Single, Groups, Primary, Danger, Ordinary }
    internal sealed record Layout(Arrangement Flow=Arrangement.Column,double Width=240,double Height=46,double Gap=10,double Inset=22,double FontSize=20);
    internal sealed record Spec(string LabelKey,Role Kind=Role.Normal);
    internal sealed record Template(string NameKey,Spec[] Buttons);
    internal sealed record Theme(string NameKey,string Normal,string Primary,string PrimaryText,string Danger);
    internal sealed record Plan(HudDocument Candidate,Guid[] Added,bool Overlap);
    internal sealed record TemplateRow(Template Template,string Caption,bool Favorite,bool Fits)
    {public override string ToString()=>Caption;}
    internal sealed record CompositionRow(string Caption,Role Role,HudButton? Button);

    internal static string RoleLabel(Role role)=>T("HudReadyRole"+role);
    internal static string FilterLabel(ShelfFilter filter)=>T("HudReadyShelf"+filter);
    internal static bool IsKnownTemplate(string? key)=>key is not null&&Templates().Any(t=>t.NameKey==key);

    /// <summary>Filter by the actual set of captions and roles; capacity is a separate count-only filter, not a geometry guarantee.</summary>
    internal static bool Matches(Template template,string? search,ShelfFilter filter,int remaining,bool fitsOnly)
    {
        if(fitsOnly&&template.Buttons.Length>remaining)return false;
        bool kind=filter switch
        {
            ShelfFilter.All=>true,ShelfFilter.Single=>template.Buttons.Length==1,ShelfFilter.Groups=>template.Buttons.Length>1,
            ShelfFilter.Primary=>template.Buttons.Any(b=>b.Kind==Role.Primary),
            ShelfFilter.Danger=>template.Buttons.Any(b=>b.Kind==Role.Danger),
            ShelfFilter.Ordinary=>template.Buttons.All(b=>b.Kind==Role.Normal),_=>false
        };
        if(!kind)return false;
        string[] words=(search??"").Split((char[]?)null,StringSplitOptions.RemoveEmptyEntries|StringSplitOptions.TrimEntries);
        if(words.Length==0)return true;
        var terms=new[]{template.NameKey,T(template.NameKey)}.Concat(template.Buttons.SelectMany(b=>
            new[]{b.LabelKey,T(b.LabelKey),b.Kind.ToString(),RoleLabel(b.Kind)})).ToArray();
        return words.All(word=>terms.Any(term=>term.Contains(word,StringComparison.OrdinalIgnoreCase)));
    }

    private static string T(string key)=>EditorLocalization.Get(key);
    internal static Template[] Templates()=>[
        new("HudReadyMainMenu",[new("HudReadyPlay",Role.Primary),new("HudReadyContinue"),new("HudReadySettings"),new("HudReadyExit",Role.Danger)]),
        new("HudReadyPauseMenu",[new("HudReadyResume",Role.Primary),new("HudReadyRestart"),new("HudReadySettings"),new("HudReadyExit",Role.Danger)]),
        new("HudReadyConfirmMenu",[new("HudReadyConfirm",Role.Primary),new("HudReadyCancel")]),
        new("HudReadyNavigationMenu",[new("HudReadyBack"),new("HudReadyNext",Role.Primary)]),
        new("HudReadyInventoryMenu",[new("HudReadyUse",Role.Primary),new("HudReadyDrop",Role.Danger),new("HudReadyClose")]),
        new("HudReadyDialogueMenu",[new("HudReadyContinue",Role.Primary),new("HudReadyClose")]),
        new("HudReadyPlay",[new("HudReadyPlay",Role.Primary)]),
        new("HudReadyContinue",[new("HudReadyContinue",Role.Primary)]),
        new("HudReadySettings",[new("HudReadySettings")]),
        new("HudReadyConfirm",[new("HudReadyConfirm",Role.Primary)]),
        new("HudReadyCancel",[new("HudReadyCancel")]),
        new("HudReadyRestart",[new("HudReadyRestart")]),
        new("HudReadyExit",[new("HudReadyExit",Role.Danger)]),
        new("HudReadyBack",[new("HudReadyBack")]),
        new("HudReadyNext",[new("HudReadyNext",Role.Primary)]),
        new("HudReadyClose",[new("HudReadyClose")]),
        new("HudReadySettingsMenu",[new("HudReadyGraphics"),new("HudReadyAudio"),new("HudReadyInput"),new("HudReadyBack",Role.Primary)]),
        new("HudReadySaveMenu",[new("HudReadySave",Role.Primary),new("HudReadyLoad"),new("HudReadyClose")]),
        new("HudReadyShopMenu",[new("HudReadyBuy",Role.Primary),new("HudReadySell"),new("HudReadyClose")]),
        new("HudReadyCraftMenu",[new("HudReadyCraft",Role.Primary),new("HudReadyRecipes"),new("HudReadyClose")]),
        new("HudReadyCharacterMenu",[new("HudReadyEquip",Role.Primary),new("HudReadyUnequip"),new("HudReadyAttributes"),new("HudReadyClose")]),
        new("HudReadyQuestMenu",[new("HudReadyAccept",Role.Primary),new("HudReadyTrack"),new("HudReadyClose")]),
        new("HudReadyMapMenu",[new("HudReadyMapZoomIn"),new("HudReadyMapZoomOut"),new("HudReadyClose")]),
        new("HudReadyDefeatMenu",[new("HudReadyRetry",Role.Primary),new("HudReadyLoad"),new("HudReadyExit",Role.Danger)]),
        new("HudReadyVictoryMenu",[new("HudReadyNext",Role.Primary),new("HudReadyRestart"),new("HudReadyExit",Role.Danger)]),
        new("HudReadyGameToolsMenu",[new("HudReadyInventory"),new("HudReadyMap"),new("HudReadyQuests"),new("HudReadyPause")])
    ];
    internal static Theme[] Themes()=>[
        new("HudArtSlate","#354A66","#557CA2","#FFFFFF","#913B45"),
        new("HudArtAmber","#393B48","#F2B84E","#18202C","#8C3542"),
        new("HudArtForest","#314D45","#3B8067","#FFFFFF","#8F3944"),
        new("HudArtViolet","#47395F","#7656AE","#FFFFFF","#943C50"),
        new("HudArtGraphite","#343A43","#C6D0DB","#20242A","#813C48"),
        new("HudArtOcean","#244853","#71D5CF","#102C32","#8C4050"),
        new("HudArtRose","#56364A","#EBA4C1","#35232E","#983C56"),
        new("HudArtIvory","#5B544E","#EDE1C7","#332D27","#864C42")
    ];

    /// <summary>Generate fresh identities and exact layout; check button conflicts at representative aspects before applying.</summary>
    internal static Plan Create(HudDocument source,Template template,Theme theme,HudAnchor anchor,Layout? layout=null)
    {
        HudLayout.Validate(source);
        if(template.Buttons.Length is <1 or >4||source.Buttons.Length+template.Buttons.Length>HudLayout.MaxButtons||!Enum.IsDefined(anchor))
            throw new InvalidDataException(T("HudButtonLimit"));
        layout??=new();
        static bool Range(double v,double min,double max)=>double.IsFinite(v)&&v>=min&&v<=max;
        if(!Enum.IsDefined(layout.Flow)||!Range(layout.Width,80,480)||!Range(layout.Height,28,120)||
            !Range(layout.Gap,4,64)||!Range(layout.Inset,0,96)||!Range(layout.FontSize,10,32))
            throw new InvalidDataException(T("HudReadyLayoutInvalid"));
        int columns=layout.Flow switch{Arrangement.Row=>template.Buttons.Length,Arrangement.Grid2=>Math.Min(2,template.Buttons.Length),_=>1};
        int rows=(template.Buttons.Length+columns-1)/columns;
        bool center=anchor==HudAnchor.Center;
        bool right=anchor is HudAnchor.TopRight or HudAnchor.BottomRight;
        bool bottom=anchor is HudAnchor.BottomLeft or HudAnchor.BottomRight;
        double stepX=layout.Width+layout.Gap,stepY=layout.Height+layout.Gap;
        double groupWidth=columns*layout.Width+(columns-1)*layout.Gap;
        double groupHeight=rows*layout.Height+(rows-1)*layout.Gap;
        double inset=center?0:layout.Inset;
        if(groupWidth+inset>HudLayout.ReferenceWidth||groupHeight+inset>HudLayout.ReferenceHeight)
            throw new InvalidDataException(T("HudReadyLayoutOutside"));
        var added=template.Buttons.Select((spec,i)=>new HudButton
        {
            Id=Guid.NewGuid(),Text=T(spec.LabelKey),Anchor=anchor,
            // Reading order stays left-to-right and top-to-bottom for every anchor.
            OffsetX=center?(i%columns-(columns-1)/2d)*stepX:inset+(right?columns-1-i%columns:i%columns)*stepX,
            OffsetY=center?(i/columns-(rows-1)/2d)*stepY:inset+(bottom?rows-1-i/columns:i/columns)*stepY,
            Width=layout.Width,Height=layout.Height,FontSize=layout.FontSize,Color=spec.Kind==Role.Primary?theme.PrimaryText:"#FFFFFF",
            Background=spec.Kind switch{Role.Primary=>theme.Primary,Role.Danger=>theme.Danger,_=>theme.Normal}
        }).ToArray();
        var candidate=source with{Buttons=source.Buttons.Concat(added).ToArray()};
        HudLayout.Validate(candidate);
        var ids=added.Select(b=>b.Id).ToHashSet();
        bool overlap=new[]{(960d,540d),(640d,420d),(640d,480d),(1260d,540d),(540d,960d)}.Any(size=>
        {
            if(HudLayout.InspectSize(candidate,size.Item1,size.Item2).Any(issue=>ids.Contains(issue.ElementId)))return true;
            var boxes=HudLayout.Arrange(candidate,size.Item1,size.Item2).Where(p=>p.Element is HudButton).ToArray();
            for(int i=0;i<boxes.Length;i++)for(int j=i+1;j<boxes.Length;j++)
            {
                if(!ids.Contains(boxes[i].Element.Id)&&!ids.Contains(boxes[j].Element.Id))continue;
                if(Overlaps(boxes[i],boxes[j]))return true;
            }
            return false;
        });
        return new(candidate,added.Select(b=>b.Id).ToArray(),overlap);
    }

    /// <summary>Use conservative rotation-aware bounds; passive backgrounds are deliberately excluded.</summary>
    private static bool Overlaps(HudPlacement a,HudPlacement b)
    {
        static (double X,double Y,double W,double H) Bounds(HudPlacement p)
        {
            double angle=p.Element.Rotation*Math.PI/180;
            double width=Math.Abs(Math.Cos(angle))*p.Width+Math.Abs(Math.Sin(angle))*p.Height;
            double height=Math.Abs(Math.Sin(angle))*p.Width+Math.Abs(Math.Cos(angle))*p.Height;
            return (p.X+(p.Width-width)/2,p.Y+(p.Height-height)/2,width,height);
        }
        var x=Bounds(a);var y=Bounds(b);
        return x.X<y.X+y.W&&x.X+x.W>y.X&&x.Y<y.Y+y.H&&x.Y+x.H>y.Y;
    }
}
