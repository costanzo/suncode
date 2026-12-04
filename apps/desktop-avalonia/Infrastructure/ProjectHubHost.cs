using Avalonia;
using Avalonia.Controls;

namespace SunCode.Desktop.Infrastructure;

/// <summary>
/// Creates the project Hub on demand. Once a project window is open the hub is
/// closed instead of hidden: a hidden window keeps its render surfaces and whole
/// control tree alive. A recreated hub returns to its previous position and size.
/// UI-thread only.
/// </summary>
internal sealed class ProjectHubHost(Func<Window> create)
{
    private Window? _window;
    private PixelPoint? _position;
    private Size _size;

    internal Window? Current => _window;

    internal Window Ensure()
    {
        if (_window is not null) return _window;
        var window = create();
        if (_position is { } postion)
        {
            window.WindowStartupLocation = WindowStartupLocation.Manual;
            window.Position = postion;
            window.Width = _size.Width;
            window.Height = _size.Height;
        }
        window.Closing += (_, _) =>
        {
            if (window.WindowState != WindowState.Normal) return;
            _position = window.Position;
            _size = new Size(window.Width, window.Height);
        };
        window.Closing += (_, _) =>
        {
            if (ReferenceEquals(_window, window)) _window = null;
        };
        _window = window;
        return window;
    }

    internal void Show()
    {
        var window = Ensure();
        window.Show();
        if (window.WindowState == WindowState.Minimized) window.WindowState = WindowState.Normal;
        window.Activate();
    }
    
    internal void Hide() => _window?.Hide();
    
    /// <summary>
    /// Closes the hub. Call only while another window is open, or the desktop
    /// lifetime treats it as the last window and shuts the application down.
    /// </summary>
    internal void Release() => _window?.Close();
}
