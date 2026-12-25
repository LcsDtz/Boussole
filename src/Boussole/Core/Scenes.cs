namespace Boussole.Core;

/// <summary>Une disposition enregistrée : quelles fenêtres, où, et les réglages du plan qui vont avec.</summary>
public sealed class Scene
{
    public string Name { get; set; } = "";
    public List<WindowEntry> Windows { get; set; } = [];
    public bool LockCenter { get; set; }
    public List<Zone> DisabledSides { get; set; } = [];
}
