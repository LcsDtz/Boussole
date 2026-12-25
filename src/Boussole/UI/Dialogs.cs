using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Boussole.UI;

/// <summary>Une application à montrer dans une liste.</summary>
internal sealed record AppLine(ImageSource? Icon, string Name, string Detail);

/// <summary>Une question à l'utilisateur. Sans « No », c'est une simple information.</summary>
internal sealed record Question(
    string Title, string Message, string Yes, string? No = "Annuler", IReadOnlyList<AppLine>? Apps = null);

internal static class Dialogs
{
    public static bool Ask(Window owner, Question question) => Show(new DialogWindow(question), owner);

    /// <summary>Un nom à saisir ; rien si l'utilisateur renonce.</summary>
    public static string? Name(Window owner, string title, string initial)
    {
        var dialog = new NameWindow(title, initial);
        return Show(dialog, owner) ? dialog.Value : null;
    }

    public static bool Show(Window dialog, Window owner)
    {
        // La carte réduite cacherait sa question : elle s'affiche alors seule, devant tout.
        if (owner.IsVisible && owner.WindowState != WindowState.Minimized) dialog.Owner = owner;
        else
        {
            dialog.WindowStartupLocation = WindowStartupLocation.CenterScreen;
            dialog.Topmost = true;
            dialog.ShowInTaskbar = true;
            dialog.Loaded += (_, _) => dialog.Activate();
        }
        return dialog.ShowDialog() == true;
    }

    /// <summary>Le titre d'une boîte de dialogue, avec sa fleur.</summary>
    public static UIElement Heading(string text)
    {
        var flower = new Canvas { Width = 34, Height = 34, Margin = new Thickness(0, 0, 10, 0) };
        Flowers.Add(flower, Flowers.Sakura(34), 17, 18);
        var title = new TextBlock
        {
            Text = text,
            FontSize = 19,
            FontWeight = FontWeights.SemiBold,
            TextWrapping = TextWrapping.Wrap,
            VerticalAlignment = VerticalAlignment.Center,
        };
        var line = new DockPanel { Margin = new Thickness(0, 0, 0, 10) };
        DockPanel.SetDock(flower, Dock.Left);
        line.Children.Add(flower);
        line.Children.Add(title);
        return line;
    }

    public static Button Primary(string text)
    {
        var button = new Button { Content = text, IsDefault = true, MinWidth = 96, Padding = new Thickness(14, 6, 14, 6) };
        button.SetResourceReference(FrameworkElement.StyleProperty, "PrimaryButton");
        return button;
    }
}

internal sealed class DialogWindow : Window
{
    public DialogWindow(Question question)
    {
        ThemeManager.Dress(this);
        Title = "Boussole";
        Width = 470;
        SizeToContent = SizeToContent.Height;
        ResizeMode = ResizeMode.NoResize;
        ShowInTaskbar = false;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;

        var content = new StackPanel { Margin = new Thickness(20) };
        content.Children.Add(Dialogs.Heading(question.Title));
        content.Children.Add(new TextBlock { Text = question.Message, TextWrapping = TextWrapping.Wrap });

        if (question.Apps is { Count: > 0 } apps)
        {
            var list = new StackPanel();
            foreach (var app in apps) list.Children.Add(Line(app));
            var frame = new Border { CornerRadius = new CornerRadius(10), BorderThickness = new Thickness(1), Padding = new Thickness(10, 4, 10, 4) };
            frame.SetResourceReference(Border.BackgroundProperty, "Surface");
            frame.SetResourceReference(Border.BorderBrushProperty, "Border");
            frame.Child = new ScrollViewer { Content = list, MaxHeight = 260, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
            frame.Margin = new Thickness(0, 12, 0, 0);
            content.Children.Add(frame);
        }

        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 18, 0, 0) };
        var yes = Dialogs.Primary(question.Yes);
        yes.Click += (_, _) => DialogResult = true;
        buttons.Children.Add(yes);
        if (question.No is { } no)
        {
            var cancel = new Button { Content = no, IsCancel = true, MinWidth = 96, Padding = new Thickness(14, 6, 14, 6), Margin = new Thickness(10, 0, 0, 0) };
            buttons.Children.Add(cancel);
        }
        else yes.IsCancel = true;
        content.Children.Add(buttons);
        Content = content;
    }

    private static UIElement Line(AppLine app)
    {
        var line = new DockPanel { Margin = new Thickness(0, 6, 0, 6) };
        var icon = new Image { Source = app.Icon, Width = 24, Height = 24, Margin = new Thickness(0, 0, 10, 0), VerticalAlignment = VerticalAlignment.Center };
        DockPanel.SetDock(icon, Dock.Left);
        line.Children.Add(icon);

        var texts = new StackPanel();
        texts.Children.Add(new TextBlock { Text = app.Name, FontWeight = FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis });
        if (app.Detail.Length > 0)
        {
            var detail = new TextBlock { Text = app.Detail, FontSize = 12, TextTrimming = TextTrimming.CharacterEllipsis };
            detail.SetResourceReference(TextBlock.ForegroundProperty, "Muted");
            texts.Children.Add(detail);
        }
        line.Children.Add(texts);
        return line;
    }
}

internal sealed class NameWindow : Window
{
    private readonly TextBox _box = new() { MaxLength = 28 };

    public string Value => _box.Text.Trim();

    public NameWindow(string title, string initial)
    {
        ThemeManager.Dress(this);
        Title = "Boussole";
        Width = 390;
        SizeToContent = SizeToContent.Height;
        ResizeMode = ResizeMode.NoResize;
        ShowInTaskbar = false;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;

        _box.Text = initial;
        System.Windows.Automation.AutomationProperties.SetName(_box, "Nom");
        var ok = Dialogs.Primary("Enregistrer");
        ok.Click += (_, _) =>
        {
            if (Value.Length > 0) DialogResult = true;
        };
        var cancel = new Button { Content = "Annuler", IsCancel = true, MinWidth = 96, Padding = new Thickness(14, 6, 14, 6), Margin = new Thickness(10, 0, 0, 0) };

        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 16, 0, 0) };
        buttons.Children.Add(ok);
        buttons.Children.Add(cancel);

        var content = new StackPanel { Margin = new Thickness(20) };
        content.Children.Add(Dialogs.Heading(title));
        content.Children.Add(_box);
        content.Children.Add(buttons);
        Content = content;
        Loaded += (_, _) =>
        {
            _box.Focus();
            _box.SelectAll();
        };
    }
}
