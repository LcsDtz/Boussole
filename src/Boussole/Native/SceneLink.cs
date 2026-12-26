using System.Collections.Concurrent;
using System.IO;
using System.IO.Pipes;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using Boussole.Core;

namespace Boussole.Native;

/// <summary>
/// Le lien avec le Stream Deck : un canal de cet ordinateur, réservé au compte Windows de l'utilisateur. Boussole y dit
/// ses scènes et celle en place, le module y demande une scène. Une ligne de JSON par message.
/// </summary>
public sealed class SceneLink : IDisposable
{
    private const int LongestRequest = 1024;
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(2);
    private static readonly JsonSerializerOptions Json = new() { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    private sealed class Client(NamedPipeServerStream stream)
    {
        public NamedPipeServerStream Stream => stream;
        public SemaphoreSlim Turn { get; } = new(1);
    }

    private readonly string _name;
    private readonly Action<int> _load;
    private readonly CancellationTokenSource _stop = new();
    private readonly ConcurrentDictionary<Client, bool> _clients = new();
    private volatile string _state = "";

    /// <summary>« load » reçoit le numéro de la scène demandée, depuis un autre fil que l'interface.</summary>
    public SceneLink(string name, Action<int> load)
    {
        _name = name;
        _load = load;
        _ = Task.Run(AcceptAsync);
    }

    /// <summary>Un nom par compte : deux utilisateurs peuvent être connectés au même ordinateur.</summary>
    public static string UsualName => $"Boussole.Scenes.{Environment.UserName}";

    /// <summary>Ce que le module doit savoir, et rien d'autre : ni titres de fenêtres, ni pages, ni profils.</summary>
    internal static string Describe(AppConfig config) => JsonSerializer.Serialize(new
    {
        scenes = config.Scenes.Select(scene => scene is null ? null : new
        {
            name = scene.Name,
            zones = scene.Windows.Select(window => window.Zone.ToString()).Distinct(),
        }),
        active = config.ActiveScene,
    }, Json);

    public void Publish(AppConfig config)
    {
        var state = Describe(config);
        if (state == _state) return;
        _state = state;
        foreach (var client in _clients.Keys) _ = SendAsync(client);
    }

    private async Task AcceptAsync()
    {
        while (!_stop.IsCancellationRequested)
        {
            NamedPipeServerStream? stream = null;
            try
            {
                stream = Open();
                await stream.WaitForConnectionAsync(_stop.Token).ConfigureAwait(false);
                _ = ServeAsync(new Client(stream));
            }
            catch (OperationCanceledException)
            {
                stream?.Dispose();
                return;
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                stream?.Dispose();
                await Task.Delay(1000).ConfigureAwait(false);
            }
        }
    }

    private NamedPipeServerStream Open()
    {
        // Le compte lui-même, et pas « les administrateurs » : le module doit pouvoir parler à une Boussole élevée.
        var security = new PipeSecurity();
        using var user = WindowsIdentity.GetCurrent();
        security.AddAccessRule(new PipeAccessRule(user.User!, PipeAccessRights.FullControl, AccessControlType.Allow));
        return NamedPipeServerStreamAcl.Create(_name, PipeDirection.InOut, 8, PipeTransmissionMode.Byte,
            PipeOptions.Asynchronous, 4096, 4096, security);
    }

    private async Task ServeAsync(Client client)
    {
        _clients[client] = true;
        try
        {
            await SendAsync(client).ConfigureAwait(false);
            var buffer = new byte[LongestRequest];
            var used = 0;
            while (true)
            {
                var read = await client.Stream.ReadAsync(buffer.AsMemory(used), _stop.Token).ConfigureAwait(false);
                if (read == 0) return;
                used += read;
                int end;
                while ((end = Array.IndexOf(buffer, (byte)'\n', 0, used)) >= 0)
                {
                    if (Requested(Encoding.UTF8.GetString(buffer, 0, end)) is { } scene) _load(scene);
                    Array.Copy(buffer, end + 1, buffer, 0, used -= end + 1);
                }
                if (used == buffer.Length) return; // ce n'est pas notre module
            }
        }
        catch (Exception e) when (e is IOException or OperationCanceledException or ObjectDisposedException)
        {
            // Le Stream Deck s'est arrêté, ou Boussole se ferme.
        }
        finally
        {
            Drop(client);
        }
    }

    internal static int? Requested(string line)
    {
        try
        {
            using var document = JsonDocument.Parse(line);
            return document.RootElement.ValueKind == JsonValueKind.Object &&
                   document.RootElement.TryGetProperty("load", out var value) && value.ValueKind == JsonValueKind.Number &&
                   value.TryGetInt32(out var index) && index is >= 0 and < AppConfig.SceneCount
                ? index
                : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private async Task SendAsync(Client client)
    {
        try
        {
            await client.Turn.WaitAsync(_stop.Token).ConfigureAwait(false);
            try
            {
                var state = _state;
                if (state.Length == 0) return;
                using var limit = CancellationTokenSource.CreateLinkedTokenSource(_stop.Token);
                limit.CancelAfter(Patience);
                await client.Stream.WriteAsync(Encoding.UTF8.GetBytes(state + "\n"), limit.Token).ConfigureAwait(false);
            }
            finally
            {
                client.Turn.Release();
            }
        }
        catch (Exception e) when (e is IOException or OperationCanceledException or ObjectDisposedException or InvalidOperationException)
        {
            Drop(client);
        }
    }

    private void Drop(Client client)
    {
        _clients.TryRemove(client, out _);
        client.Stream.Dispose();
    }

    public void Dispose()
    {
        _stop.Cancel();
        foreach (var client in _clients.Keys) Drop(client);
    }
}