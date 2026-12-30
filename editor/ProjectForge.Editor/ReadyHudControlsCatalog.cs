using ProjectForge.GameUI;

namespace ProjectForge.Editor;

/// <summary>Ready editable HUD button groups. Labels and colors never imply that game actions are already connected.</summary>
internal static class ReadyHudControlsCatalog
{
    internal enum Role { Normal, Primary, Danger }
    internal sealed record Spec(string LabelKey,Role Kind=Role.Normal);
    internal sealed record Template(string NameKey,Spec[] Buttons);
    internal sealed record Theme(string NameKey,string Normal,string Primary,string PrimaryText,string Danger);
    internal sealed record Plan(HudDocument Candidate,Guid[] Added,bool Overlap);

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
        new("HudReadyClose",[new("HudReadyClose")])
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
    internal static Plan Create(HudDocument source,Template template,Theme theme,HudAnchor anchor)
    {
        HudLayout.Validate(source);
        if(template.Buttons.Length is <1 or >4||source.Buttons.Length+template.Buttons.Length>HudLayout.MaxButtons||!Enum.IsDefined(anchor))
            throw new InvalidDataException(T("HudButtonLimit"));
        const double width=240,height=46,step=56,inset=22;
        bool center=anchor==HudAnchor.Center;
        bool bottom=anchor is HudAnchor.BottomLeft or HudAnchor.BottomRight;
        var added=template.Buttons.Select((spec,i)=>new HudButton
        {
            Id=Guid.NewGuid(),Text=T(spec.LabelKey),Anchor=anchor,
            OffsetX=center?0:inset,OffsetY=center?(i-(template.Buttons.Length-1)/2d)*step:
                inset+(bottom?template.Buttons.Length-1-i:i)*step,
            Width=width,Height=height,FontSize=20,Color=spec.Kind==Role.Primary?theme.PrimaryText:"#FFFFFF",
            Background=spec.Kind switch{Role.Primary=>theme.Primary,Role.Danger=>theme.Danger,_=>theme.Normal}
        }).ToArray();
        var candidate=source with{Buttons=source.Buttons.Concat(added).ToArray()};
        HudLayout.Validate(candidate);
        var ids=added.Select(b=>b.Id).ToHashSet();
        bool overlap=new[]{(960d,540d),(640d,420d),(540d,960d)}.Any(size=>
        {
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
