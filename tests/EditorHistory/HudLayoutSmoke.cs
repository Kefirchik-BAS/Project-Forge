using ProjectForge.GameUI;

/// <summary>Portable independent GameUI layout smoke, including different screen aspects and malformed input.</summary>
internal static class HudLayoutSmoke
{
    internal static void Run()
    {
        var item = new HudText { Id = Guid.NewGuid(), Text = "Привет", Anchor = HudAnchor.TopRight,
            OffsetX = 12, OffsetY = 20, Width = 160, Height = 40, FontSize = 20, Color = "#FFCC80" };
        var center = item with { Id = Guid.NewGuid(), Anchor = HudAnchor.Center, OffsetX = -20, OffsetY = 15 };
        var bottom = item with { Id = Guid.NewGuid(), Anchor = HudAnchor.BottomLeft, OffsetX = 960, OffsetY = 540 };
        var document = new HudDocument { Version = 1, Texts = [item, center, bottom] };
        var grouped=document with { Texts=[item with {Screen="Inventory",ShowKey="UI.Open",ShowValue=2}] };
        HudLayout.Validate(grouped);
        if(System.Text.Json.JsonSerializer.Deserialize<HudDocument>(System.Text.Json.JsonSerializer.Serialize(grouped))!.Texts[0]!=grouped.Texts[0])
            throw new Exception("HUD screen did not survive serialization.");
        var focused=grouped with { Texts=[grouped.Texts[0] with {FocusPolicy=HudFocusPolicy.ModalPanelMember},
            center with {FocusPolicy=HudFocusPolicy.HideWhileModal}] };
        HudLayout.Validate(focused);
        var focusRoundTrip=System.Text.Json.JsonSerializer.Deserialize<HudDocument>(System.Text.Json.JsonSerializer.Serialize(focused));
        if(focusRoundTrip is null||!focusRoundTrip.Texts.SequenceEqual(focused.Texts)||
            System.Text.Json.JsonSerializer.Serialize(document).Contains("focus_policy"))
            throw new Exception("HUD modal policy did not preserve optional legacy serialization.");
        foreach(var invalid in new[]{item with{FocusPolicy=HudFocusPolicy.ModalPanelMember},item with{FocusPolicy=(HudFocusPolicy)99}})
        {
            bool rejected=false;
            try{HudLayout.Validate(document with{Texts=[invalid]});}catch(InvalidDataException){rejected=true;}
            if(!rejected)throw new Exception("HUD accepted invalid modal focus policy.");
        }
        var reference = HudLayout.Arrange(document, 960, 540);
        if (reference.Length != 3 || reference[0].X != 788 || reference[0].Y != 20 ||
            reference[1].X != 380 || reference[1].Y != 265 || reference[2].X != 800 || reference[2].Y != 0)
            throw new Exception("HUD anchors or edge clamp");
        var rotated = document with { Texts = [item with { Rotation = 42.5 }] };
        HudLayout.Validate(rotated);
        var rotationRoundTrip = System.Text.Json.JsonSerializer.Deserialize<HudDocument>(System.Text.Json.JsonSerializer.Serialize(rotated));
        if (rotationRoundTrip?.Texts.Single().Rotation != 42.5) throw new Exception("HUD rotation serialization");
        foreach (double angle in new[] { -181d, 181d, double.NaN, double.PositiveInfinity })
        {
            bool rejected = false;
            try { HudLayout.Validate(document with { Texts = [item with { Rotation = angle }] }); }
            catch (InvalidDataException) { rejected = true; }
            if (!rejected) throw new Exception("HUD invalid rotation accepted");
        }
        var large = HudLayout.Arrange(document, 1920, 1080);
        if (large[0].X != 1576 || large[0].Width != 320 || large[0].FontSize != 40)
            throw new Exception("HUD resolution scale");
        var portrait = HudLayout.Arrange(document, 540, 960);
        if (portrait.Any(p => p.X < 0 || p.Y < 0 || p.X + p.Width > 540 || p.Y + p.Height > 960) ||
            portrait[0].FontSize != 11.25 || HudLayout.Arrange(document, double.NaN, 500).Length != 0)
            throw new Exception("HUD portrait layout");
        // Size review is based on the actual runtime geometry, not a second approximate layout.
        var safe = item with { Id = Guid.NewGuid(), Anchor = HudAnchor.TopLeft, OffsetX = 30, OffsetY = 30, Rotation = 0 };
        var rotatedEdge = safe with { Id = Guid.NewGuid(), OffsetX = 0, OffsetY = 0, Rotation = 90 };
        var clamped = safe with { Id = Guid.NewGuid(), OffsetX = 900, Rotation = 0 };
        var audit = HudDocument.Empty with { Texts = [safe, rotatedEdge, clamped] };
        byte[] beforeAudit = System.Text.Json.JsonSerializer.SerializeToUtf8Bytes(audit);
        var expected = new[] { new HudSizeIssue(rotatedEdge.Id, false, true), new HudSizeIssue(clamped.Id, true, false) };
        if (!HudLayout.InspectSize(audit, 960, 540).SequenceEqual(expected) ||
            !HudLayout.InspectSize(audit, 1920, 1080).SequenceEqual(expected) ||
            !HudLayout.InspectSize(audit, 1260, 540).SequenceEqual(expected.Take(1)) ||
            HudLayout.InspectSize(audit, double.NaN, 540).Length != 0 ||
            !System.Text.Json.JsonSerializer.SerializeToUtf8Bytes(audit).SequenceEqual(beforeAudit))
            throw new Exception("HUD size review must report exact clamping and rotation at the real viewport without edits");
        var button = new HudButton { Id = Guid.NewGuid(), Text = "Играть", Anchor = HudAnchor.Center,
            OffsetX = 0, OffsetY = 0, Width = 160, Height = 40, FontSize = 20, Color = "#FFFFFF", Background = "#345678" };
        var interactive = document with { Buttons = [button] };
        var buttonPlacement = HudLayout.Arrange(interactive, 960, 540).Last();
        if (buttonPlacement.Element != button || buttonPlacement.X != 400 || buttonPlacement.Y != 250)
            throw new Exception("HUD button layout and order");
        var roundTrip = System.Text.Json.JsonSerializer.Deserialize<HudDocument>(System.Text.Json.JsonSerializer.Serialize(interactive));
        if (roundTrip is null || !roundTrip.Buttons.SequenceEqual(interactive.Buttons))
            throw new Exception("HUD button serialization");
        string legacyJson=System.Text.Json.JsonSerializer.Serialize(interactive);
        if(legacyJson.Contains("hidden_at_start")||legacyJson.Contains("disabled_at_start")||
            roundTrip.Texts.Any(t=>t.HiddenAtStart)||roundTrip.Buttons.Any(b=>b.DisabledAtStart))
            throw new Exception("Default HUD initial state changed legacy serialization");
        var initial=interactive with {Texts=[item with {HiddenAtStart=true}],Buttons=[button with{HiddenAtStart=true,DisabledAtStart=true}]};
        HudLayout.Validate(initial);
        var initialRoundTrip=System.Text.Json.JsonSerializer.Deserialize<HudDocument>(System.Text.Json.JsonSerializer.Serialize(initial));
        if(initialRoundTrip is null||!initialRoundTrip.Texts.Single().HiddenAtStart||!initialRoundTrip.Buttons.Single().HiddenAtStart||
            !initialRoundTrip.Buttons.Single().DisabledAtStart||HudLayout.Arrange(initial,960,540).Length!=2)
            throw new Exception("HUD initial state failed round trip or changed authoring geometry");
        var binding = new HudBinding { Source = HudValueSource.GraphInt, VariableId = Guid.NewGuid() };
        var bound = item with { Text = "Очки: ", Binding = binding };
        HudLayout.Validate(document with { Texts = [bound] });
        if (HudLayout.DisplayText(bound, -21) != "Очки: -21" || HudLayout.DisplayText(bound, null) != "Очки: —" ||
            HudLayout.DisplayText(item, 42) != item.Text)
            throw new Exception("HUD integer binding formatting");
        var boundRoundTrip = System.Text.Json.JsonSerializer.Deserialize<HudDocument>(
            System.Text.Json.JsonSerializer.Serialize(document with { Texts = [bound] }));
        if (boundRoundTrip?.Texts.Single().Binding != binding) throw new Exception("HUD binding serialization");
        var sessionBinding = new HudBinding { Source = HudValueSource.SessionInt, SessionKey = "ОбщийСчёт.1" };
        var sessionDoc = document with { Texts = [bound with { Binding = sessionBinding }] };
        HudLayout.Validate(sessionDoc);
        var sessionRoundTrip = System.Text.Json.JsonSerializer.Deserialize<HudDocument>(System.Text.Json.JsonSerializer.Serialize(sessionDoc));
        if (sessionRoundTrip?.Texts.Single().Binding != sessionBinding) throw new Exception("HUD session binding serialization");
        var stateText=bound with{Text="Quest: ",Binding=sessionBinding,StateLabels=[new(0,"Active"),new(1,"Done")],
            UnknownStateLabel="Unknown",StateGateKey="Quest.Accepted",StateGateLabel="Not accepted",
            QuestReference=new(Guid.NewGuid(),Guid.NewGuid(),sessionBinding.SessionKey!)};
        var stateDoc=document with{Texts=[stateText]};HudLayout.Validate(stateDoc);
        var stateRoundTrip=System.Text.Json.JsonSerializer.Deserialize<HudDocument>(System.Text.Json.JsonSerializer.Serialize(stateDoc))!.Texts.Single();
        if(stateRoundTrip.QuestReference!=stateText.QuestReference||!stateRoundTrip.StateLabels!.SequenceEqual(stateText.StateLabels!)||
            HudLayout.DisplayText(stateRoundTrip,0,0)!="Quest: Not accepted"||HudLayout.DisplayText(stateRoundTrip,0,1)!="Quest: Active"||
            HudLayout.DisplayText(stateRoundTrip,1,1)!="Quest: Done"||HudLayout.DisplayText(stateRoundTrip,9,1)!="Quest: Unknown"||
            HudLayout.DisplayText(stateRoundTrip,1,2)!="Quest: Unknown"||legacyJson.Contains("state_labels")||legacyJson.Contains("quest_reference"))
            throw new Exception("Mapped quest state did not preserve its reference or display exact values.");
        foreach(var invalid in new[]{stateText with{StateLabels=[new(0,"One"),new(0,"Two")]},stateText with{StateGateLabel=null},
            stateText with{QuestReference=stateText.QuestReference! with{StateKey="Different"}},stateText with{Binding=null}})
        {
            bool rejected=false;try{HudLayout.Validate(document with{Texts=[invalid]});}catch(InvalidDataException){rejected=true;}
            if(!rejected)throw new Exception("HUD accepted ambiguous or invalid state mapping.");
        }
        foreach (var source in new[] { HudValueSource.PlayerSpeedPercent, HudValueSource.PlayerMoving })
        {
            var motionDoc = document with { Texts = [bound with { Binding = new HudBinding { Source = source } }] };
            HudLayout.Validate(motionDoc);
            var motionRoundTrip = System.Text.Json.JsonSerializer.Deserialize<HudDocument>(System.Text.Json.JsonSerializer.Serialize(motionDoc));
            if (motionRoundTrip?.Texts.Single().Binding?.Source != source) throw new Exception("Player HUD binding round-trip");
        }
        var meter = new HudMeter { Id = Guid.NewGuid(), Text = "Прогресс: ", Anchor = HudAnchor.BottomLeft,
            OffsetX = 0, OffsetY = 0, Width = 200, Height = 40, FontSize = 20, Color = "#FFFFFF",
            Fill = "#00AA55", Background = "#222222", Binding = binding, Minimum = -10, Maximum = 30 };
        var metered = interactive with { Meters = [meter] };
        HudLayout.Validate(metered);
        if (HudLayout.MeterFraction(meter, 10) != 0.5 || HudLayout.MeterFraction(meter, -100) != 0 ||
            HudLayout.MeterFraction(meter, 100) != 1 || HudLayout.MeterFraction(meter, null) != 0 ||
            HudLayout.MeterFraction(meter with { Minimum = int.MinValue, Maximum = int.MaxValue }, int.MaxValue) != 1 ||
            HudLayout.Arrange(metered, 960, 540)[^2].Element != meter)
            throw new Exception("HUD meter range and layer");
        var meterRoundTrip = System.Text.Json.JsonSerializer.Deserialize<HudDocument>(System.Text.Json.JsonSerializer.Serialize(metered));
        if (meterRoundTrip?.Meters.Single() != meter) throw new Exception("HUD meter serialization");
        var picture = new HudImage { Id = Guid.NewGuid(), Text = "Логотип", Anchor = HudAnchor.TopLeft,
            OffsetX = 0, OffsetY = 0, Width = 96, Height = 96, FontSize = 14, Color = "#FFFFFF",
            AssetPath = "Assets/Sprites/logo.png", Stretch = false };
        var pictured = metered with { Images = [picture] };
        HudLayout.Validate(pictured);
        if (HudLayout.Arrange(pictured, 960, 540)[3].Element != picture || !HudLayout.IsAssetPath("Assets/Sprites/Текстура.JPG"))
            throw new Exception("HUD image placement or valid path");
        foreach (var unsafePath in new[] { "../logo.png", "Assets/Sprites/../logo.png", "Assets/Sprites/C:logo.png",
            "Assets/Sprites/dir\\logo.png", "Assets/Sprites/logo.exe", "Assets/Sprites/logo.png " })
            if (HudLayout.IsAssetPath(unsafePath)) throw new Exception("HUD unsafe image path accepted");
        var pictureRoundTrip = System.Text.Json.JsonSerializer.Deserialize<HudDocument>(System.Text.Json.JsonSerializer.Serialize(pictured));
        if (pictureRoundTrip?.Images.Single() != picture) throw new Exception("HUD image serialization");
        var cuts=new HudNineSlice(4,6,8,10);
        var framed=picture with { Width=100,Height=80,NineSlice=cuts };
        var framedDocument=pictured with { Images=[framed] };
        HudLayout.Validate(framedDocument);
        if(System.Text.Json.JsonSerializer.Deserialize<HudDocument>(System.Text.Json.JsonSerializer.Serialize(framedDocument))?.Images.Single()!=framed)
            throw new Exception("HUD nine-slice serialization");
        var patches=HudNineSliceLayout.Arrange(cuts,32,32,100,80,1);
        if(patches.Length!=9||patches[0]!=new HudSlicePatch(0,0,4,6,0,0,4,6)||
            patches[4]!=new HudSlicePatch(4,6,20,16,4,6,88,64)||
            patches[8]!=new HudSlicePatch(24,22,8,10,92,70,8,10)||
            Math.Abs(patches.Sum(p=>p.Width*p.Height)-8000)>1e-8)
            throw new Exception("HUD nine-slice geometry");
        var scaled=HudNineSliceLayout.Arrange(cuts,32,32,200,160,2);
        if(scaled[0].Width!=8||scaled[8].X!=184||scaled[4].Height!=128)
            throw new Exception("HUD nine-slice uniform viewport scale");
        var compact=HudNineSliceLayout.Arrange(cuts,32,32,6,8,1);
        if(compact.Length!=4||compact[0].Width!=2||compact[0].Height!=3||
            Math.Abs(compact.Sum(p=>p.Width*p.Height)-48)>1e-8)
            throw new Exception("HUD nine-slice compressed destination margins");
        var oneSide=HudNineSliceLayout.Arrange(new(4,0,0,0),32,32,100,80,1);
        if(oneSide.Length!=2||oneSide[0].Height!=80||oneSide[1].Width!=96||
            HudNineSliceLayout.Arrange(cuts,12,32,100,80,1).Length!=0||
            HudNineSliceLayout.Arrange(cuts,32,32,double.NaN,80,1).Length!=0)
            throw new Exception("HUD nine-slice zero side or invalid source");
        // A bounded full scene including hidden panels; all four maxima are independent.
        var full=HudDocument.Empty with
        {
            Texts=Enumerable.Range(0,HudLayout.MaxTexts).Select(_=>item with{Id=Guid.NewGuid(),HiddenAtStart=true}).ToArray(),
            Buttons=Enumerable.Range(0,HudLayout.MaxButtons).Select(_=>button with{Id=Guid.NewGuid(),HiddenAtStart=true}).ToArray(),
            Images=Enumerable.Range(0,HudLayout.MaxImages).Select(_=>picture with{Id=Guid.NewGuid(),HiddenAtStart=true}).ToArray(),
            Meters=Enumerable.Range(0,HudLayout.MaxMeters).Select(_=>meter with{Id=Guid.NewGuid(),HiddenAtStart=true}).ToArray()
        };
        HudLayout.Validate(full);
        if(HudLayout.Arrange(full,960,540).Length!=144)throw new Exception("Full HUD capacity not arranged.");
        foreach (var invalid in new[]
        {
            document with { Version = 2 },
            full with { Texts=[..full.Texts,item with{Id=Guid.NewGuid()}] },
            full with { Buttons=[..full.Buttons,button with{Id=Guid.NewGuid()}] },
            full with { Images=[..full.Images,picture with{Id=Guid.NewGuid()}] },
            full with { Meters=[..full.Meters,meter with{Id=Guid.NewGuid()}] },
            framedDocument with { Images=[framed with { Stretch=true }] },
            framedDocument with { Images=[framed with { NineSlice=new(0,0,0,0) }] },
            framedDocument with { Images=[framed with { NineSlice=new(-1,4,4,4) }] },
            framedDocument with { Images=[framed with { NineSlice=new(4,4,1025,4) }] },
            sessionDoc with { Texts = [bound with { Binding = sessionBinding with { SessionKey = null } }] },
            sessionDoc with { Texts = [bound with { Binding = sessionBinding with { SessionKey = "x/y" } }] },
            sessionDoc with { Texts = [bound with { Binding = sessionBinding with { VariableId = Guid.NewGuid() } }] },
            sessionDoc with { Texts = [bound with { Binding = sessionBinding with { Source = HudValueSource.Health } }] },
            pictured with { Images = [picture with { AssetPath = "Assets/Sprites/../logo.png" }] },
            pictured with { Images = [picture with { Binding = binding }] },
            pictured with { Images = [picture with { Id = button.Id }] },
            metered with { Meters = [meter with { Maximum = meter.Minimum }] },
            metered with { Meters = [meter with { Binding = null }] },
            metered with { Meters = [meter with { Background = "#bad" }] },
            metered with { Meters = [meter with { Id = button.Id }] },
            document with { Texts = [bound with { Binding = binding with { VariableId = null } }] },
            document with { Texts = [bound with { Binding = binding with { Source = HudValueSource.Health } }] },
            document with { Texts = [bound with { Binding = new HudBinding { Source = (HudValueSource)99 } }] },
            document with { Texts = [bound with { Text = new string('x', 281) }] },
            interactive with { Buttons = [button with { Binding = binding }] },
            interactive with { Buttons = [button with { Id = item.Id }] },
            interactive with { Buttons = [button with { Background = "#bad" }] },
            interactive with { Buttons = [button, button] },
            document with { Texts = [item, item] },
            document with { Texts = [item with { FontSize = double.PositiveInfinity }] },
            document with { Texts = [item with { Color = "#bad" }] },
            document with { Texts = [item with { Text = new string('x', 301) }] },
            document with { Texts = [item with { Anchor = (HudAnchor)99 }] }
        })
        {
            try { HudLayout.Validate(invalid); throw new Exception("Invalid HUD accepted"); }
            catch (InvalidDataException) { }
        }
    }
}
