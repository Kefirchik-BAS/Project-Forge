using System;
using System.ComponentModel;
using System.Runtime.InteropServices;
using Avalonia.Controls;
using Avalonia.Platform;

namespace ProjectForge.Editor;

/// <summary>
/// Hosts a Win32 child HWND inside the runtime preview and binds its lifetime to the native renderer.
/// </summary>
internal sealed class NativeRenderSurfaceHost : NativeControlHost
{
    private const uint WsChild = 0x40000000;
    private const uint WsVisible = 0x10000000;
    private const uint WsClipSiblings = 0x04000000;
    private const uint WsClipChildren = 0x02000000;

    private readonly Func<IntPtr, bool> _createRenderer;
    private readonly Action _destroyRenderer;
    private bool _rendererCreated;

    /// <summary>
    /// Creates a native host that delegates graphics-device ownership to the runtime service.
    /// </summary>
    public NativeRenderSurfaceHost(Func<IntPtr, bool> createRenderer, Action destroyRenderer)
    {
        _createRenderer = createRenderer;
        _destroyRenderer = destroyRenderer;
    }

    /// <summary>
    /// Creates a clipped Win32 child window for bgfx to use as its swap-chain surface.
    /// </summary>
    protected override IPlatformHandle CreateNativeControlCore(IPlatformHandle parent)
    {
        if (!OperatingSystem.IsWindows())
        {
            return base.CreateNativeControlCore(parent);
        }

        if (!string.Equals(parent.HandleDescriptor, "HWND", StringComparison.Ordinal))
        {
            throw new InvalidOperationException("The native renderer host requires a Win32 HWND parent.");
        }

        var window = CreateWindowExW(
            0,
            "STATIC",
            string.Empty,
            WsChild | WsVisible | WsClipSiblings | WsClipChildren,
            0, 0, 1, 1,
            parent.Handle,
            IntPtr.Zero,
            GetModuleHandleW(null),
            IntPtr.Zero);
        if (window == IntPtr.Zero)
        {
            throw new Win32Exception(Marshal.GetLastWin32Error(), "Could not create the native renderer child window.");
        }

        try
        {
            _rendererCreated = _createRenderer(window);
            return new PlatformHandle(window, "HWND");
        }
        catch
        {
            _ = DestroyWindow(window);
            throw;
        }
    }

    /// <summary>
    /// Releases the graphics device before destroying its native child window.
    /// </summary>
    protected override void DestroyNativeControlCore(IPlatformHandle control)
    {
        try
        {
            if (_rendererCreated)
            {
                _destroyRenderer();
                _rendererCreated = false;
            }
        }
        finally
        {
            if (OperatingSystem.IsWindows())
            {
                _ = DestroyWindow(control.Handle);
            }
            else
            {
                base.DestroyNativeControlCore(control);
            }
        }
    }

    [DllImport("user32.dll", EntryPoint = "CreateWindowExW", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern IntPtr CreateWindowExW(
        uint extendedStyle,
        string className,
        string windowName,
        uint style,
        int x,
        int y,
        int width,
        int height,
        IntPtr parentWindow,
        IntPtr menu,
        IntPtr instance,
        IntPtr parameter);

    [DllImport("user32.dll", EntryPoint = "DestroyWindow", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool DestroyWindow(IntPtr window);

    [DllImport("kernel32.dll", EntryPoint = "GetModuleHandleW", CharSet = CharSet.Unicode)]
    private static extern IntPtr GetModuleHandleW(string? moduleName);
}
