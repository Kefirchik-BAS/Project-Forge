using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.VisualTree;

namespace ProjectForge.Editor;

public partial class MainWindow
{
    /// <summary>Exercise the actual contour shelf without committing a project change; verify precise preview and one local Undo.</summary>
    private async Task VerifyReadyMaskPresetsAsync(Window mask,string initial)
    {
        static T? TryFind<T>(Window w,string name) where T:Control=>w.GetVisualDescendants().OfType<T>().SingleOrDefault(x=>x.Name==name);
        static T Find<T>(Window w,string name) where T:Control=>TryFind<T>(w,name)??throw new Exception("Missing mask control: "+name);
        static void Click(Window w,string name)=>Find<Button>(w,name).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        static async Task Until(Func<bool> done,string error)
        {for(int i=0;i<250&&!done();i++)await Task.Delay(20);if(!done())throw new Exception(error);}
        static string Current(Window w)=>new string(w.GetVisualDescendants().OfType<MaskSurface>().Single().ReadCells);
        static string Preview(Window w)=>new string(Find<MaskSurface>(w,"ReadyMaskAfter").ReadCells);
        static bool Exact(Window w,string id)=>TryFind<ListBox>(w,"ReadyMaskList") is {} rows&&
            rows.ItemCount==1&&rows.SelectedItem is ReadyMaskPresets.Entry p&&p.Id==id;
        async Task<ReadyMaskShelfWindow> Open()
        {
            await Until(()=>TryFind<Button>(mask,"OpenReadyMaskShelf") is {IsEnabled:true},"Ready mask shelf command unavailable");
            Click(mask,"OpenReadyMaskShelf");
            await Until(()=>mask.OwnedWindows.OfType<ReadyMaskShelfWindow>().Any(w=>w.IsVisible),"Ready mask shelf did not open");
            var window=mask.OwnedWindows.OfType<ReadyMaskShelfWindow>().Single(w=>w.IsVisible);
            await Until(()=>TryFind<ListBox>(window,"ReadyMaskList") is {} list&&list.ItemCount==12&&
                list.SelectedItem is ReadyMaskPresets.Entry {Id:"rectangle"},"Ready mask initial list unavailable");
            return window;
        }
        if(ReadyMaskPresets.All.Count!=12||ReadyMaskPresets.All.Select(p=>p.Id).Distinct().Count()!=12||Current(mask)!=initial)
            throw new Exception("Ready mask catalog or original draft");
        foreach(int n in new[]{16,32,64,128})
        {
            foreach(var p in ReadyMaskPresets.All)
            {
                var shape=ReadyMaskPresets.Generate(p.Kind,n);
                if(shape.Length!=n*n||shape.Any(c=>c is not ('0' or '1'))||!shape.Contains('1'))
                    throw new Exception("Invalid ready mask resolution");
            }
            var ring=ReadyMaskPresets.Generate(ReadyMaskPresets.Shape.Ring,n);
            var doorway=ReadyMaskPresets.Generate(ReadyMaskPresets.Shape.Doorway,n);
            if(ring[n/2*n+n/2]!='0'||doorway[(n-1)*n+n/2]!='0'||doorway[0]!='1'||
                ReadyMaskPresets.Generate(ReadyMaskPresets.Shape.PlatformStrip,n).Count(c=>c=='1')!=n*n/4)
                throw new Exception("Ready mask holes and platform strip");
        }
        var scene=_currentScene;int grid=(int)Math.Sqrt(initial.Length);var source=initial.ToCharArray();
        var shelf=await Open();
        try
        {
            Find<TextBox>(shelf,"ReadyMaskSearch").Text="unavailable preset 012345";
            await Until(()=>Find<ListBox>(shelf,"ReadyMaskList").ItemCount==0&&!Find<Button>(shelf,"ReadyMaskUse").IsEnabled,
                "Empty contour search kept an active choice");
            Find<TextBox>(shelf,"ReadyMaskSearch").Text="ring";
            await Until(()=>Exact(shelf,"ring")&&Preview(shelf)==new string(ReadyMaskPresets.Generate(ReadyMaskPresets.Shape.Ring,grid)),
                "Ready ring did not show exact cells");
            var merge=Find<ComboBox>(shelf,"ReadyMaskMerge");
            merge.SelectedIndex=1;string union=new(ReadyMaskPresets.Compose(source,ReadyMaskPresets.Shape.Ring,ReadyMaskPresets.Merge.Union));
            await Until(()=>Preview(shelf)==union,"Ready contour union preview mismatch");
            merge.SelectedIndex=2;string subtraction=new(ReadyMaskPresets.Compose(source,ReadyMaskPresets.Shape.Ring,ReadyMaskPresets.Merge.Subtract));
            await Until(()=>Preview(shelf)==subtraction,"Ready contour subtraction preview mismatch");
            Find<TextBox>(shelf,"ReadyMaskSearch").Text="rectangle";
            await Until(()=>Exact(shelf,"rectangle")&&Preview(shelf)==new string('0',source.Length)&&Find<Button>(shelf,"ReadyMaskUse").IsEnabled,
                "Subtracting all cells should show an empty but editable draft");
            if(new string(Find<MaskSurface>(shelf,"ReadyMaskBefore").ReadCells)!=initial||Current(mask)!=initial)
                throw new Exception("Contour preview mutated the source draft");
            Click(shelf,"ReadyMaskCancel");
            await Until(()=>!shelf.IsVisible&&Find<Button>(mask,"OpenReadyMaskShelf").IsEnabled,"Ready contour cancel did not return");
            if(Current(mask)!=initial||!ReferenceEquals(scene,_currentScene))throw new Exception("Ready contour cancel changed draft");
        }
        finally{if(shelf.IsVisible)shelf.Close(null);}
        shelf=await Open();
        try
        {
            Find<TextBox>(shelf,"ReadyMaskSearch").Text="doorway";
            string desired=new(ReadyMaskPresets.Generate(ReadyMaskPresets.Shape.Doorway,grid));
            await Until(()=>Exact(shelf,"doorway")&&Preview(shelf)==desired&&Find<Button>(shelf,"ReadyMaskUse").IsEnabled,
                "Ready doorway preview mismatch");
            await Task.Delay(80);CaptureTestWindow(shelf,"studio-ready-mask-shelf");
            Click(shelf,"ReadyMaskUse");
            await Until(()=>!shelf.IsVisible&&Find<Button>(mask,"OpenReadyMaskShelf").IsEnabled&&Current(mask)==desired,
                "Chosen contour was not copied into the parent draft");
            if(!ReferenceEquals(scene,_currentScene))throw new Exception("Ready contour committed the project");
            Click(mask,"UndoStroke");
            if(Current(mask)!=initial)throw new Exception("Ready contour did not undo in one stroke");
            Click(mask,"RedoStroke");
            if(Current(mask)!=desired)throw new Exception("Ready contour redo mismatch");
            Click(mask,"UndoStroke");
            if(Current(mask)!=initial||!ReferenceEquals(scene,_currentScene))throw new Exception("Ready contour final undo changed project");
        }
        finally{if(shelf.IsVisible)shelf.Close(null);}
    }

}
