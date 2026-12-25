using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Controls.Primitives;
using Avalonia.Media;
using Avalonia.Threading;
using SE2Core;

namespace ModularShipWeapons.Game;

[FeatureDeclarations]
internal static class Hooks
{
    public static Feature Main = null!;
    public static void Declare() => Main = Feature.Define("ModularShipWeapons", _ => { });
}

internal sealed class WorldNotice
{
    // Only the engine thread tracks sessions. UI objects stay on the dispatcher.
    public bool Initialized { get; private set; }
    private volatile bool _closed, _used;
    private OverlayLayer? _layer;
    private TextBlock? _text;
    private DispatcherTimer? _timer;
    private int _retries;

    public void OnSessionChanged()
    {
        if (_closed) return;
        if (!Initialized)
        {
            Log.Write("v0.1.0 initialized successfully.");
            Initialized = true;
        }
        if (!_used && Sessions.Client == null) return;
        _used = true;
        if (Sessions.Client == null) Dispatcher.UIThread.Post(Hide);
        else Dispatcher.UIThread.Post(() => { _retries = 10; Show(); });
    }

    private void Show()
    {
        if (_closed) return;
        Hooks.Main.Run(() =>
        {
            Hide();
            var window = (Application.Current?.ApplicationLifetime as IClassicDesktopStyleApplicationLifetime)?.MainWindow;
            if (window == null || OverlayLayer.GetOverlayLayer(window) is not { } layer)
            {
                if (_retries-- > 0)
                {
                    _timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
                    _timer.Tick += Retry;
                    _timer.Start();
                }
                else Log.Write("World notification unavailable: no overlay.");
                return;
            }
            _layer = layer;
            _text = new TextBlock
            {
                Text = "Modular Ship Weapons v0.1.0 Loaded",
                FontSize = 20, Foreground = Brushes.White, Background = Brushes.Black,
                Padding = new Thickness(12), IsHitTestVisible = false
            };
            Canvas.SetLeft(_text, 32);
            Canvas.SetTop(_text, 80);
            _timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(6) };
            _timer.Tick += Expire;
            _timer.Start();
            layer.Children.Add(_text);
            Log.Write("World notification added.");
        });
    }

    private void Retry(object? sender, EventArgs args)
    {
        Hide();
        Show();
    }

    private void Expire(object? sender, EventArgs args) => Hide();

    private void Hide()
    {
        if (_timer != null)
        {
            _timer.Stop();
            _timer.Tick -= Retry;
            _timer.Tick -= Expire;
            _timer = null;
        }
        if (_text != null) _layer?.Children.Remove(_text);
        _layer = null;
        _text = null;
    }

    public void Close()
    {
        _closed = true;
        if (!_used) return;
        if (Dispatcher.UIThread.CheckAccess()) Hide();
        else Dispatcher.UIThread.Post(Hide);
    }
}


