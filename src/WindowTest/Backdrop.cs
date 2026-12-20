using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using SmartSidebar;

namespace WindowTest;

/// <summary>A plain window over the whole monitor, so test clicks and typing can't reach anything real.</summary>
sealed class Backdrop : Window
{
    public readonly TextBox Text = new() { Width = 600, Height = 80, FontSize = 20, TextWrapping = TextWrapping.Wrap, HorizontalAlignment = HorizontalAlignment.Left };
    public readonly List<Point> Clicks = [];
    public nint Handle { get; private set; }
    /// <summary>What a drag that starts on this window carries.</summary>
    public string[] DragFiles = [];
    public readonly List<string> Received = [];
    public DragDropEffects Result;
    readonly Screen screen;

    public Backdrop(Screen screen)
    {
        this.screen = screen;
        Title = "Smart Sidebar test";
        WindowStyle = WindowStyle.None; ResizeMode = ResizeMode.NoResize; Topmost = true; ShowInTaskbar = false;
        WindowStartupLocation = WindowStartupLocation.Manual;
        Background = Brushes.White;
        Text.CaretBrush = Brushes.Transparent; // a blinking caret would count as frames
        Content = Text;
        SourceInitialized += (_, _) =>
        {
            Handle = new WindowInteropHelper(this).Handle;
            Native.PlaceOnTop(Handle, screen.Area with { Bottom = screen.Bottom - 1 }); // one pixel short, or the sidebar hides for it like for a game
        };
        PreviewMouseLeftButtonDown += (_, e) => Clicks.Add(PointToScreen(e.GetPosition(this)));
        AllowDrop = true;
        MouseMove += (_, e) =>
        {
            if (e.LeftButton != MouseButtonState.Pressed || DragFiles.Length == 0) return;
            var data = new DataObject();
            data.SetFileDropList([.. DragFiles]);
            Result = DragDrop.DoDragDrop(this, data, DragDropEffects.Copy | DragDropEffects.Move | DragDropEffects.Link);
        };
        Drop += (_, e) => Received.AddRange((string[])e.Data.GetData(DataFormats.FileDrop));
    }
}
