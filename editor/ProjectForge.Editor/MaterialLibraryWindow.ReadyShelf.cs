using Avalonia.Controls;
using Avalonia.Layout;

namespace ProjectForge.Editor;

internal sealed partial class MaterialLibraryWindow
{
    private readonly Button _readyMaterial=new(){Name="MaterialLibraryReadyShelf",HorizontalAlignment=HorizontalAlignment.Stretch};
    private bool _readyMaterialBusy;

    /// <summary>Keep the old editor draft, exact selected ID, filter and count stable while reviewing a recipe.</summary>
    private sealed record ReadyDraft(int Index,Guid? Id,string? Search,string AcceptedQuery,string? Name,string? Tint,
        double Opacity,int Blend,bool? Physics,decimal? Density,decimal? Friction,decimal? Bounce,
        string? DensityText,string? FrictionText,string? BounceText,
        string? Sound,decimal? Volume,string? VolumeText);

    private ReadyDraft CaptureReadyDraft()=>new(_index,_index>=0?_materials[_index].Id:null,
        _search.Text,_acceptedQuery,_name.Text,_tint.Text,_opacity.Value,_blend.SelectedIndex,_physical.IsChecked,
        _density.Value,_friction.Value,_bounce.Value,_density.Text,_friction.Text,_bounce.Text,
        (_sound.SelectedItem as SoundRow)?.Path,_soundVolume.Value,_soundVolume.Text);

    /// <summary>Opening a shelf never commits or clears even invalid unsaved fields; only adding commits the previous local draft.</summary>
    private async Task ShowReadyMaterialShelfAsync()
    {
        if(_closed||_readyMaterialBusy||_loading||_referenceScan||_readySoundImportBusy||_materials.Count>=SceneMaterials.Limit)return;
        var before=CaptureReadyDraft();var materials=_materials.ToArray();
        _readyMaterialBusy=true;_readyMaterial.IsEnabled=false;
        try
        {
            var selected=await new ReadyMaterialShelfWindow(_materials.Count).ShowDialog<ReadyMaterialCatalog.Entry?>(this);
            if(selected is null||_closed)return;
            if(_loading||_referenceScan||_readySoundImportBusy||_materials.Count>=SceneMaterials.Limit||
                CaptureReadyDraft()!=before||!materials.SequenceEqual(_materials))
            {_status.Text=T("ReadyMaterialShelfStale");return;}
            // Existing validation is the sole commit of a previous row; invalid old fields remain visible.
            if(!Commit())return;
            RevealNew(selected.Copy(_materials));
            _status.Text=T("ReadyMaterialShelfAdded");
        }
        finally
        {
            _readyMaterialBusy=false;
            _readyMaterial.IsEnabled=!_closed&&_materials.Count<SceneMaterials.Limit;
        }
    }
}
