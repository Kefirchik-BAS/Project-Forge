using System.Text;

namespace ProjectForge.Editor;

internal sealed partial class ProjectCodeWindow
{
    /// <summary>Compile an explicit candidate into a bounded temporary artifact, then ask for separate
    /// informed approval in the trial window. Normal Check remains compile-only and discards bytes.</summary>
    private async Task PrepareTrialAsync()
    {
        if (_sourceCheckCancellation is not null) return;
        using var cancel = new CancellationTokenSource();
        _sourceCheckCancellation = cancel;
        if (_checkButton is not null) _checkButton.IsEnabled = false;
        if (_trialButton is not null) _trialButton.IsEnabled = false;
        if (_cancelCheckButton is not null) _cancelCheckButton.IsEnabled = true;
        _status.Text = EditorLocalization.Get("TrialPreparing");
        try
        {
            var snapshot = CaptureSourcesForCheck();
            var prepared = await CSharpSourceCheck.CheckAsync(snapshot, cancel.Token, prepareTrial: true);
            if (!IsVisible || cancel.IsCancellationRequested) return;
            if (prepared.Status != CSharpCheckStatus.Success || prepared.TrialAssembly is not { } assembly ||
                prepared.Behaviours is not { Complete: true } catalogue || catalogue.Names.Length == 0)
            {
                // Keep the footer bounded; the normal Check action exposes the complete diagnostics.
                string diagnostic = prepared.Diagnostics.Length > 512 ? prepared.Diagnostics[..512] + "…" : prepared.Diagnostics;
                _status.Text = EditorLocalization.Get("TrialPrepareFailed") +
                    (diagnostic.Length == 0 ? "" : "\n" + diagnostic);
                return;
            }
            bool StillCurrent()
            {
                try { return CaptureSourcesForCheck().SequenceEqual(snapshot); }
                catch (Exception error) when (error is IOException or InvalidDataException or UnauthorizedAccessException or DecoderFallbackException) { return false; }
            }
            if (!StillCurrent()) { _status.Text = EditorLocalization.Get("TrialStale"); return; }
            var scene = await CSharpTrialScene.LoadAsync(_projectPath);
            if (!IsVisible || cancel.IsCancellationRequested) return;
            if (scene.Targets.Length == 0)
            {
                _status.Text = EditorLocalization.Get("TrialNoTargets"); return;
            }
            _status.Text = EditorLocalization.Get("TrialReady");
            // Compilation, validation and opening the dialogue do not execute any code.
            await new CSharpTrialWindow(scene, catalogue, assembly, StillCurrent).ShowDialog(this);
        }
        catch (Exception error) when (error is IOException or InvalidDataException or UnauthorizedAccessException or DecoderFallbackException or InvalidOperationException or ArgumentException)
        { _status.Text = EditorLocalization.Get("TrialPrepareFailed") + "\n" + error.Message; }
        finally
        {
            _sourceCheckCancellation = null;
            if (_checkButton is not null) _checkButton.IsEnabled = true;
            if (_trialButton is not null) _trialButton.IsEnabled = true;
            if (_cancelCheckButton is not null) _cancelCheckButton.IsEnabled = false;
            NotifySourceCheckChanged();
        }
    }
}
