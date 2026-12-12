using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace PokEV.Desktop;

/// <summary>
/// Interaction logic for App.xaml
/// </summary>
public partial class App : Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        // Clicking any text box selects its whole content, ready for Ctrl+C or to be typed over.
        EventManager.RegisterClassHandler(typeof(TextBox), UIElement.PreviewMouseLeftButtonDownEvent,
            new MouseButtonEventHandler((s, args) =>
            {
                if (s is TextBox { IsKeyboardFocusWithin: false } tb)
                {
                    tb.Focus();
                    args.Handled = true; // otherwise the click places the caret and clears the selection
                }
            }));
        EventManager.RegisterClassHandler(typeof(TextBox), UIElement.GotKeyboardFocusEvent,
            new KeyboardFocusChangedEventHandler((s, _) => ((TextBox)s).SelectAll()));
        base.OnStartup(e);
    }
}

