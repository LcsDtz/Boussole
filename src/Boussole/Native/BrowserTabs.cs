using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Automation;
using Boussole.Core;
using static Boussole.Native.NativeMethods;

namespace Boussole.Native;

/// <summary>
/// Le petit haut-parleur des onglets de Chrome, Edge et Brave, actionné comme le ferait un outil d'accessibilité.
/// Edge le permet d'office ; Chrome demande une option (« enable-tab-audio-muting »).
/// </summary>
internal sealed class BrowserTabs(Action<nint> focus) : ITabSounds
{
    public const string ChromeOption = "chrome://flags/#enable-tab-audio-muting";

    private static readonly string[] MutedMarks = [" - Son coupé", " - Audio désactivé", " - Audio muted"];
    private static readonly string[] PlayingMarks = [" - Lecture audio", " - Audio playing"];
    private static readonly HashSet<string> Supported = new(StringComparer.OrdinalIgnoreCase) { "chrome", "msedge", "brave" };

    // Chercher la barre d'onglets parcourt la fenêtre : une fois suffit.
    private readonly Dictionary<nint, AutomationElement> _strips = [];
    private nint _touched;
    private long _touchedUntil;

    public static bool Supports(string processName) => Supported.Contains(processName);

    /// <summary>
    /// Vrai si cette fenêtre vient de passer devant à cause de nous : le navigateur s'active quand on touche à un de
    /// ses onglets, et ce n'est pas une demande de l'utilisateur.
    /// </summary>
    public bool Caused(nint window) => window == Volatile.Read(ref _touched) && Environment.TickCount64 < Volatile.Read(ref _touchedUntil);

    public IReadOnlyList<SoundTab>? Read(nint window)
    {
        if (!IsWindow(window))
        {
            _strips.Remove(window);
            return null;
        }
        return Buttons(window).Select(found => new SoundTab(found.Id, found.Muted, found.Button.Current.IsEnabled)).ToList();
    }

    public bool Toggle(nint window, string tab)
    {
        const uint Previous = 3; // GW_HWNDPREV
        if (Buttons(window).FirstOrDefault(found => found.Id == tab) is not { Button: { } button } before) return false;
        var foreground = GetForegroundWindow();
        var minimized = IsIconic(window);
        var above = GetWindow(window, Previous);
        Volatile.Write(ref _touchedUntil, Environment.TickCount64 + 2000);
        Volatile.Write(ref _touched, window);
        try
        {
            ((InvokePattern)button.GetCurrentPattern(InvokePattern.Pattern)).Invoke();
        }
        catch (Exception e) when (Gone(e))
        {
            return false;
        }

        var done = false;
        var watch = Stopwatch.StartNew();
        while (!done && watch.ElapsedMilliseconds < 800)
        {
            Thread.Sleep(40);
            // Le bouton disparaît si l'onglet s'est tu entre-temps : considéré comme fait.
            done = Buttons(window).FirstOrDefault(found => found.Id == tab) is not { Button: not null } now || now.Muted != before.Muted;
        }

        // Tout remettre comme avant : le navigateur est passé devant, et s'est peut-être rouvert.
        if (minimized && !IsIconic(window)) ShowWindow(window, SW_SHOWMINNOACTIVE);
        if (foreground != 0 && foreground != window && GetForegroundWindow() == window)
        {
            if (!minimized && above != 0) SetWindowPos(window, above, 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE);
            focus(foreground);
        }
        Volatile.Write(ref _touchedUntil, Environment.TickCount64 + 500);
        return done;
    }

    private readonly record struct Found(string Id, bool Muted, AutomationElement Button);

    private List<Found> Buttons(nint window)
    {
        var result = new List<Found>();
        try
        {
            if (StripOf(window) is not { } strip) return result;
            var buttons = strip.FindAll(TreeScope.Descendants,
                new PropertyCondition(AutomationElement.ClassNameProperty, "AlertIndicatorButton"));
            foreach (AutomationElement button in buttons)
            {
                var tab = TreeWalker.ControlViewWalker.GetParent(button);
                while (tab is not null && tab.Current.ControlType != ControlType.TabItem) tab = TreeWalker.ControlViewWalker.GetParent(tab);
                if (tab is null || StateOf(tab.Current.Name) is not { } muted) continue;
                result.Add(new Found(string.Join(".", tab.GetRuntimeId()), muted, button));
            }
        }
        catch (Exception e) when (Gone(e))
        {
            _strips.Remove(window);
        }
        return result;
    }

    private AutomationElement? StripOf(nint window)
    {
        if (_strips.TryGetValue(window, out var known)) return known;
        var tab = AutomationElement.FromHandle(window).FindFirst(TreeScope.Descendants,
            new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.TabItem));
        AutomationElement? strip = null;
        for (var node = tab; node is not null; node = TreeWalker.ControlViewWalker.GetParent(node))
        {
            var kind = node.Current.ControlType;
            // Des onglets dessinés dans une page web : la vraie barre n'est pas lisible (fenêtre réduite, plein écran).
            if (kind == ControlType.Document) return null;
            if (kind == ControlType.Tab) strip ??= node;
            if (node.Current.NativeWindowHandle == (int)window) break;
        }
        if (strip is not null) _strips[window] = strip;
        return strip;
    }

    /// <summary>Coupé, en lecture, ou rien : le même bouton signale aussi un micro ouvert ou un écran partagé.</summary>
    internal static bool? StateOf(string tabName)
    {
        // Selon la langue, le séparateur est « - » ou « – », avec des espaces insécables.
        tabName = string.Concat(tabName.Normalize(NormalizationForm.FormC)
            .Where(c => char.GetUnicodeCategory(c) != UnicodeCategory.Format)
            .Select(c => char.IsWhiteSpace(c) ? ' ' : char.GetUnicodeCategory(c) == UnicodeCategory.DashPunctuation ? '-' : c));
        // La dernière mention : le titre de la page peut contenir les mêmes mots.
        var muted = MutedMarks.Max(mark => tabName.LastIndexOf(mark, StringComparison.OrdinalIgnoreCase));
        var playing = PlayingMarks.Max(mark => tabName.LastIndexOf(mark, StringComparison.OrdinalIgnoreCase));
        return muted < 0 && playing < 0 ? null : muted > playing;
    }

    private static bool Gone(Exception e) =>
        e is ElementNotAvailableException or ElementNotEnabledException or InvalidOperationException or COMException or TimeoutException;
}