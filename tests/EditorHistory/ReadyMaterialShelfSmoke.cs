using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.VisualTree;

namespace ProjectForge.Editor;

public partial class MainWindow
{
    /// <summary>Exercise the actual ready-material entry, cancellation, invalid/pending draft preservation and capacity in one existing window check.</summary>
    private async Task VerifyReadyMaterialShelfAsync()
    {
        if(SceneMaterials.Templates.Length!=8||ReadyMaterialCatalog.All.Count!=24||
            ReadyMaterialCatalog.All.Select(e=>e.Id).Distinct().Count()!=24)
            throw new Exception("Legacy list or ready material identities");
        foreach(var p in ReadyMaterialCatalog.All)SceneMaterials.Validate([p.Copy([])]);
        var existing=new ForgeMaterial{Id=Guid.NewGuid(),Name="Existing material",Tint="#334455",Opacity=66,
            Physics=new(1.2,.35,.2),Sound=new("Assets/Audio/existing.wav",55)};
        ForgeMaterial[] materials=[existing];
        static T? TryFind<T>(Window w,string name) where T:Control=>w.GetVisualDescendants().OfType<T>().SingleOrDefault(x=>x.Name==name);
        static T Find<T>(Window w,string name) where T:Control=>TryFind<T>(w,name)??throw new Exception("Missing material control: "+name);
        static void Click(Window w,string name)=>Find<Button>(w,name).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        static async Task Until(Func<bool> done,string error)
        {for(int i=0;i<250&&!done();i++)await Task.Delay(20);if(!done())throw new Exception(error);}
        static bool Ready(MaterialLibraryWindow w)=>TryFind<Button>(w,"MaterialLibraryReadyShelf") is {IsEnabled:true};
        static bool Exact(ReadyMaterialShelfWindow w,string id)=>TryFind<ListBox>(w,"ReadyMaterialList") is {} rows&&
            rows.ItemCount==1&&rows.SelectedItem is ReadyMaterialCatalog.Entry p&&p.Id==id&&TryFind<Button>(w,"ReadyMaterialUse") is {IsEnabled:true};
        static bool Empty(ReadyMaterialShelfWindow w)=>TryFind<ListBox>(w,"ReadyMaterialList") is {} rows&&
            rows.ItemCount==0&&rows.SelectedItem is null&&TryFind<Button>(w,"ReadyMaterialUse") is {IsEnabled:false};
        static bool Closed(ReadyMaterialShelfWindow w)=>!w.IsVisible;
        static async Task<ReadyMaterialShelfWindow> Open(MaterialLibraryWindow library)
        {
            await Until(()=>Ready(library)&&!library.OwnedWindows.OfType<ReadyMaterialShelfWindow>().Any(w=>w.IsVisible),
                "Ready-material owner not ready to open");
            Click(library,"MaterialLibraryReadyShelf");
            await Until(()=>library.OwnedWindows.OfType<ReadyMaterialShelfWindow>().Any(w=>w.IsVisible),
                "Actual ready material library entry did not open");
            var window=library.OwnedWindows.OfType<ReadyMaterialShelfWindow>().Single(w=>w.IsVisible);
            await Until(()=>TryFind<ListBox>(window,"ReadyMaterialList") is {} rows&&rows.ItemCount==24&&
                rows.SelectedItem is ReadyMaterialCatalog.Entry {Id:"default"}&&
                TryFind<Button>(window,"ReadyMaterialUse") is {IsEnabled:true},"Ready-material default selection unavailable");
            return window;
        }
        var library=new MaterialLibraryWindow(materials,true,existing.Id);
        var accepted=library.ShowDialog<MaterialLibraryWindow.Result?>(this);
        ReadyMaterialShelfWindow? shelf=null;
        try
        {
            await Until(()=>library.IsVisible&&Ready(library)&&TryFind<ListBox>(library,"MaterialLibraryList") is {} initial&&
                initial.ItemCount==1&&initial.SelectedIndex==0,"Material library initial draft did not appear");
            var name=Find<TextBox>(library,"MaterialLibraryName");var tint=Find<TextBox>(library,"MaterialLibraryTint");
            var list=Find<ListBox>(library,"MaterialLibraryList");var volume=Find<NumericUpDown>(library,"MaterialLibrarySoundVolume");
            name.Text="Pending draft";tint.Text="#zzzzzz";volume.Value=37;
            shelf=await Open(library);
            Click(shelf,"ReadyMaterialCancel");
            await Until(()=>Closed(shelf)&&Ready(library),"Ready material cancellation did not return to owner");
            if(name.Text!="Pending draft"||tint.Text!="#zzzzzz"||volume.Value!=37||list.ItemCount!=1||
                list.SelectedIndex!=0||accepted.IsCompleted)
                throw new Exception("Ready material cancel lost unsaved fields");

            shelf=await Open(library);
            Find<TextBox>(shelf,"ReadyMaterialSearch").Text="rubber";
            await Until(()=>Exact(shelf,"rubber"),"Invalid-draft test did not select the rubber recipe");
            Click(shelf,"ReadyMaterialUse");
            await Until(()=>Closed(shelf)&&Ready(library),"Invalid old draft modal did not return to owner");
            if(name.Text!="Pending draft"||tint.Text!="#zzzzzz"||volume.Value!=37||list.ItemCount!=1||
                list.SelectedIndex!=0||accepted.IsCompleted)
                throw new Exception("Invalid previous material hidden or replaced");

            tint.Text="#123456";
            shelf=await Open(library);var search=Find<TextBox>(shelf,"ReadyMaterialSearch");
            var rows=Find<ListBox>(shelf,"ReadyMaterialList");
            search.Text="unavailable preset 012345";
            await Until(()=>Empty(shelf),"Empty material search retained a stale selection");
            search.Text="rubber";
            await Until(()=>Exact(shelf,"rubber"),"Ready materials stable search");
            var category=Find<ComboBox>(shelf,"ReadyMaterialCategory");
            category.SelectedIndex=1;
            await Until(()=>Empty(shelf),"Incorrect material category retained rubber");
            category.SelectedIndex=2;
            await Until(()=>Exact(shelf,"rubber"),"Soft material category did not restore rubber");
            var physics=Find<ComboBox>(shelf,"ReadyMaterialPhysicsFilter");
            physics.SelectedIndex=2;
            await Until(()=>Empty(shelf),"Physics availability filter");
            physics.SelectedIndex=1;
            await Until(()=>Exact(shelf,"rubber"),"Physical material filter did not restore rubber");
            var rubber=(ReadyMaterialCatalog.Entry)rows.SelectedItem!;

            bool wasFavorite=ReadyMediaBookmarks.Material.Contains(rubber.Id);
            if(!wasFavorite)Click(shelf,"ReadyMaterialBookmark");
            await Until(()=>ReadyMediaBookmarks.Material.Contains(rubber.Id)&&Exact(shelf,"rubber"),
                "Ready material bookmark did not retain selection");
            var favorites=Find<CheckBox>(shelf,"ReadyMaterialFavorites");
            favorites.IsChecked=true;
            await Until(()=>favorites.IsChecked==true&&Exact(shelf,"rubber"),"Ready material bookmark filter");
            favorites.IsChecked=false;
            await Until(()=>favorites.IsChecked==false&&Exact(shelf,"rubber"),"Ready material bookmark filter reset");
            if(!wasFavorite)Click(shelf,"ReadyMaterialBookmark");
            await Until(()=>ReadyMediaBookmarks.Material.Contains(rubber.Id)==wasFavorite&&Exact(shelf,"rubber"),
                "Ready material bookmark cleanup changed selection");
            await Until(()=>Find<Grid>(shelf,"ReadyMaterialDark").Children.OfType<Image>().Count()==1&&
                Find<Grid>(shelf,"ReadyMaterialLight").Children.OfType<Image>().Count()==1,
                "Ready material actual sample missing");
            await Task.Delay(80);CaptureTestWindow(shelf,"studio-ready-material-shelf");

            Click(shelf,"ReadyMaterialUse");
            await Until(()=>Closed(shelf)&&Ready(library)&&list.ItemCount==2&&list.SelectedIndex==1&&
                tint.Text==rubber.Tint&&Find<NumericUpDown>(library,"MaterialLibraryBounce").Value==.8m,
                "Ready material did not append and select the chosen copy");
            if(Find<ComboBox>(library,"MaterialLibraryTemplate").ItemCount!=8||materials[0]!=existing||accepted.IsCompleted||
                name.Text!=rubber.ToString())
                throw new Exception("Ready material auto-saved, replaced, or lost preset");
            Click(library,"MaterialLibrarySave");
            await Until(()=>!library.IsVisible&&accepted.IsCompleted,"Explicit material save did not close the library");
            var result=await accepted??throw new Exception("Material draft save failed");
            var copy=result.Materials.Single(m=>m.Id!=existing.Id);
            var prior=result.Materials.Single(m=>m.Id==existing.Id);
            if(result.Assign is not null||result.ApplyPhysics is not null||result.Detach||copy.Sound is not null||
                copy.Physics!=rubber.Physics||copy.Tint!=rubber.Tint||copy.Opacity!=rubber.Opacity||
                prior.Name!="Pending draft"||prior.Tint!="#123456"||prior.Sound!=new ForgeMaterialSound("Assets/Audio/existing.wav",37)||
                prior.Physics!=existing.Physics||materials[0]!=existing)
                throw new Exception("Ready material changed source/sound or assigned automatically");
        }
        finally{if(shelf is {IsVisible:true})shelf.Close(null);if(library.IsVisible)library.Close(null);}
        var full=Enumerable.Range(0,SceneMaterials.Limit).Select(i=>new ForgeMaterial{Id=Guid.NewGuid(),Name="Material "+i}).ToArray();
        var capped=new MaterialLibraryWindow(full,false,null);var canceled=capped.ShowDialog<MaterialLibraryWindow.Result?>(this);
        try
        {
            await Until(()=>capped.IsVisible&&TryFind<ListBox>(capped,"MaterialLibraryList") is {} initial&&
                initial.ItemCount==SceneMaterials.Limit&&initial.SelectedIndex==0&&
                TryFind<Button>(capped,"MaterialLibraryReadyShelf") is {IsEnabled:false},"Ready material shelf enabled at capacity");
            Click(capped,"MaterialLibraryReadyShelf");await Task.Delay(50);
            if(capped.OwnedWindows.OfType<ReadyMaterialShelfWindow>().Any(w=>w.IsVisible)||
                Find<ListBox>(capped,"MaterialLibraryList").ItemCount!=SceneMaterials.Limit||canceled.IsCompleted)
                throw new Exception("Ready material capacity bypass");
            Click(capped,"MaterialLibraryCancel");
            await Until(()=>!capped.IsVisible&&canceled.IsCompleted,"Capped material cancellation did not close");
            if(await canceled is not null)throw new Exception("Material cancellation persisted a result");
        }
        finally{if(capped.IsVisible)capped.Close(null);}
    }
}
