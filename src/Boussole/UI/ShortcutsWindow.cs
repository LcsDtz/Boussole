using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using Boussole.Core;
using Boussole.Native;

namespace Boussole.UI;

/// <summary>
/// La liste des raccourcis : on clique sur une combinaison, puis on tape la nouvelle. Les raccourcis globaux
/// doivent être relâchés pendant ce temps, sinon la combinaison tapée déclencherait son action.
/// </summary>
internal sealed class ShortcutsWindow : Window
{
    private readonly AppConfig _config;
    private readonly Dictionary<ShortcutAction, Button> _buttons = [];
    private readonly TextBlock _message = new()
    {
        TextWrapping = TextWrapping.Wrap,
        Margin = new Thickness(0, 10, 0, 0),
        MinHeight = 36,
    };
    private ShortcutAction? _waiting;

    public ShortcutsWindow(AppConfig config)
    {
        _config = config;
        ThemeManager.Dress(this);
        _message.SetResourceReference(TextBlock.ForegroundProperty, "Warning");
        Title = "Raccourcis";
        Width = 560;
        SizeToContent = SizeToContent.Height;
        ResizeMode = ResizeMode.NoResize;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;

        var rows = new Grid();
        rows.ColumnDefinitions.Add(new ColumnDefinition());
        rows.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(230) });
        rows.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        foreach (var action in Enum.GetValues<ShortcutAction>())
        {
            var row = rows.RowDefinitions.Count;
            rows.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            var label = new TextBlock { Text = ShortcutText.Action(action), VerticalAlignment = VerticalAlignment.Center };
            var button = new Button { Padding = new Thickness(8, 3, 8, 3), Margin = new Thickness(0, 2, 6, 2) };
            button.Click += (_, _) => Wait(action);
            var clear = new Button { Content = "✕", ToolTip = "Pas de raccourci", Width = 26, Margin = new Thickness(0, 2, 0, 2) };
            clear.Click += (_, _) => Set(action, default);
            System.Windows.Automation.AutomationProperties.SetName(button, $"Raccourci : {ShortcutText.Action(action)}");

            Grid.SetRow(label, row);
            Grid.SetRow(button, row);
            Grid.SetRow(clear, row);
            Grid.SetColumn(button, 1);
            Grid.SetColumn(clear, 2);
            rows.Children.Add(label);
            rows.Children.Add(button);
            rows.Children.Add(clear);
            _buttons[action] = button;
        }

        var reset = new Button { Content = "Remettre ceux d'origine", Padding = new Thickness(10, 4, 10, 4) };
        reset.Click += (_, _) => Reset();
        var close = new Button { Content = "Fermer", Padding = new Thickness(18, 4, 18, 4), HorizontalAlignment = HorizontalAlignment.Right };
        close.Click += (_, _) => Close();
        var footer = new Grid { Margin = new Thickness(0, 8, 0, 0) };
        reset.HorizontalAlignment = HorizontalAlignment.Left;
        footer.Children.Add(reset);
        footer.Children.Add(close);

        var content = new StackPanel { Margin = new Thickness(16) };
        content.Children.Add(new TextBlock
        {
            Text = "Clique sur une combinaison, puis tape la nouvelle (Échap pour annuler).",
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 0, 0, 10),
        });
        // Sur un petit écran, la liste défile plutôt que de dépasser.
        content.Children.Add(new ScrollViewer
        {
            Content = rows,
            MaxHeight = Math.Max(200, SystemParameters.WorkArea.Height - 230),
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
        });
        content.Children.Add(_message);
        content.Children.Add(footer);
        Content = content;

        PreviewKeyDown += OnKey;
        Refresh();
    }

    internal string Message => _message.Text;

    /// <summary>Attend la combinaison à donner à cette action.</summary>
    internal void Wait(ShortcutAction action)
    {
        _waiting = action;
        _message.Text = "";
        Refresh();
    }

    /// <summary>Une touche tapée pendant l'attente.</summary>
    internal void Take(Key key, ModifierKeys modifiers)
    {
        if (_waiting is not { } action) return;
        // Ctrl, Alt, Maj ou Win seuls : on attend la suite.
        if (key is Key.LeftCtrl or Key.RightCtrl or Key.LeftAlt or Key.RightAlt or
            Key.LeftShift or Key.RightShift or Key.LWin or Key.RWin) return;
        if (key == Key.Escape && modifiers == ModifierKeys.None)
        {
            _waiting = null;
            Refresh();
            return;
        }

        // Les valeurs de ModifierKeys sont celles de Windows, comme les nôtres.
        var shortcut = new Shortcut((KeyModifiers)(int)modifiers, KeyInterop.VirtualKeyFromKey(key));
        var alone = (shortcut.Modifiers & (KeyModifiers.Ctrl | KeyModifiers.Alt | KeyModifiers.Win)) == 0;
        if (alone && key is not (>= Key.F1 and <= Key.F24))
        {
            _message.Text = "Ajoute Ctrl, Alt ou Win : seules les touches F1 à F24 peuvent servir seules.";
            return;
        }
        if (!HotkeyManager.IsFree(new WindowInteropHelper(this).Handle, shortcut))
        {
            _message.Text = $"{ShortcutText.Of(shortcut)} est déjà pris par Windows ou un autre programme.";
            return;
        }
        Set(action, shortcut);
    }

    private void Set(ShortcutAction action, Shortcut shortcut)
    {
        _waiting = null;
        _message.Text = "";
        if (!shortcut.IsNone)
        {
            // Une combinaison ne sert qu'à une action : la précédente la perd.
            foreach (var other in Enum.GetValues<ShortcutAction>())
            {
                if (other == action || _config.ShortcutFor(other) != shortcut) continue;
                _config.Shortcuts[other] = default;
                _message.Text = $"« {ShortcutText.Action(other)} » n'a plus de raccourci.";
            }
        }
        _config.Shortcuts[action] = shortcut;
        Refresh();
    }

    private void Reset()
    {
        _waiting = null;
        _message.Text = "";
        _config.Shortcuts.Clear();
        _config.Modifiers = HotkeyModifiers.CtrlAlt;
        Refresh();
    }

    private void Refresh()
    {
        foreach (var (action, button) in _buttons)
            button.Content = _waiting == action ? "Tape la combinaison…" : ShortcutText.Of(_config.ShortcutFor(action));
    }

    private void OnKey(object sender, KeyEventArgs e)
    {
        if (_waiting is null) return;
        e.Handled = true;
        var key = e.Key switch
        {
            Key.System => e.SystemKey,
            Key.DeadCharProcessed => e.DeadCharProcessedKey,
            var other => other,
        };
        var modifiers = Keyboard.Modifiers;
        if (Keyboard.IsKeyDown(Key.LWin) || Keyboard.IsKeyDown(Key.RWin)) modifiers |= ModifierKeys.Windows;
        Take(key, modifiers);
    }
}
