namespace ProjectForge.Editor;

/// <summary>Transient editor-owned 3D object snapshot. A project change clears it; no operating-system clipboard, files, or scene links.</summary>
internal sealed class Scene3DClipboard
{
    private Guid _projectId,_sceneId;
    private ScenePrimitive3D? _item;

    /// <summary>Copy one valid authored primitive by value, retaining its original local resource reference.</summary>
    internal bool Store(Guid projectId,Guid sceneId,ScenePrimitive3D item)
    {
        if(projectId==Guid.Empty||sceneId==Guid.Empty||!item.IsValid||item.RenderHidden)return false;
        _projectId=projectId;_sceneId=sceneId;_item=item;return true;
    }

    /// <summary>Only the original project may read the buffered authored snapshot.</summary>
    internal bool TryRead(Guid projectId,out Guid sceneId,out ScenePrimitive3D item)
    {
        sceneId=default;item=default;
        if(projectId==Guid.Empty||projectId!=_projectId||_item is not { } value)return false;
        sceneId=_sceneId;item=value;return true;
    }

    /// <summary>Forget resource references on project close or switch.</summary>
    internal void Clear(){_projectId=_sceneId=Guid.Empty;_item=null;}
}
