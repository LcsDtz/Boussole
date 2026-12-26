using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.IO.Pipes;
using System.Net;
using System.Net.Sockets;
using System.Net.WebSockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Boussole.Core;
using Boussole.Native;
using Boussole.Setup;

namespace Boussole.Tests;

/// <summary>
/// Le module Stream Deck : le canal de Boussole, le paquet, puis le vrai module lancé par Node devant un faux logiciel
/// Stream Deck. Aucun appareil n'est nécessaire.
/// </summary>
internal static class StreamDeckTests
{
    private const string Id = "io.github.lcsdtz.boussole";

    private static AppConfig TwoScenes()
    {
        var config = new AppConfig { ActiveScene = 1 };
        config.Scenes[0] = new Scene { Name = "Stream", Windows = [new WindowEntry { Title = "Secret", Zone = Zone.Center }, new WindowEntry { Zone = Zone.Left }] };
        config.Scenes[1] = new Scene { Name = "Boulot du matin très long", Windows = [new WindowEntry { Zone = Zone.Up }] };
        return config;
    }

    public static void Run()
    {
        Console.WriteLine("Stream Deck");

        Check.Run("le module n'apprend que le nom des scènes et leurs écrans", () =>
        {
            var text = SceneLink.Describe(TwoScenes());
            Check.True(!text.Contains("Secret"), text);
            using var state = JsonDocument.Parse(text);
            Check.Equal("Stream", state.RootElement.GetProperty("scenes")[0].GetProperty("name").GetString(), "nom");
            Check.Equal(JsonValueKind.Null, state.RootElement.GetProperty("scenes")[4].ValueKind, "vide");
            Check.Equal(1, state.RootElement.GetProperty("active").GetInt32(), "en place");
        });

        Check.Run("une demande farfelue est ignorée", () =>
        {
            Check.Equal(2, SceneLink.Requested("{\"load\":2}"), "scène 3");
            foreach (var bad in new[] { "", "2", "[2]", "{\"load\":5}", "{\"load\":-1}", "{\"load\":\"2\"}", "{\"load\":1.5}", "{\"autre\":2}", "{" })
                Check.Equal(null, SceneLink.Requested(bad), bad);
        });

        Check.Run("le canal donne l'état, le suit, et transmet les demandes", () =>
        {
            var name = $"Boussole.Essai.{Guid.NewGuid():N}";
            var asked = new System.Collections.Concurrent.BlockingCollection<int>();
            var config = TwoScenes();
            using var link = new SceneLink(name, asked.Add);
            link.Publish(config);
            using var pipe = new NamedPipeClientStream(".", name, PipeDirection.InOut, PipeOptions.Asynchronous);
            pipe.Connect(3000);
            using var reader = new StreamReader(pipe);
            Check.True(Line(reader).Contains("\"active\":1"), "premier état");
            config.ActiveScene = 0;
            link.Publish(config);
            Check.True(Line(reader).Contains("\"active\":0"), "état suivi");
            pipe.Write("{\"lo"u8);
            pipe.Flush();
            Thread.Sleep(50);
            pipe.Write("ad\":3}\n{\"load\":0}\n"u8);
            Check.True(asked.TryTake(out var first, 2000) && first == 3 && asked.TryTake(out var second, 2000) && second == 0, "demandes");
        });

        Check.Run("le paquet contient tout ce que le module annonce", () =>
        {
            var folder = Directory.CreateTempSubdirectory("boussole-module-").FullName;
            try
            {
                using var zip = ZipFile.OpenRead(StreamDeck.Extract(folder));
                var files = zip.Entries.Select(e => e.FullName).Where(name => !name.EndsWith('/')).ToHashSet();
                Check.True(files.All(name => name.StartsWith(Id + ".sdPlugin/")), string.Join(", ", files));
                using var stream = zip.GetEntry($"{Id}.sdPlugin/manifest.json")!.Open();
                using var manifest = JsonDocument.Parse(stream);
                var root = manifest.RootElement;
                var action = root.GetProperty("Actions")[0];
                Check.Equal(Id, root.GetProperty("UUID").GetString(), "identifiant");
                Check.True(action.GetProperty("UUID").GetString()!.StartsWith(Id + "."), "identifiant de l'action");
                void Has(string? name, params string[] endings) =>
                    Check.True(endings.All(ending => files.Contains($"{Id}.sdPlugin/{name}{ending}")), $"{name} manque");
                Has(root.GetProperty("CodePath").GetString(), "");
                Has(action.GetProperty("PropertyInspectorPath").GetString(), "");
                Has(root.GetProperty("Icon").GetString(), ".png", "@2x.png");
                Has(root.GetProperty("CategoryIcon").GetString(), ".svg");
                Has(action.GetProperty("Icon").GetString(), ".svg");
                Has(action.GetProperty("States")[0].GetProperty("Image").GetString(), ".svg");
            }
            finally
            {
                Directory.Delete(folder, recursive: true);
            }
        });

        var node = (Environment.GetEnvironmentVariable("PATH") ?? "").Split(';').Where(folder => folder.Length > 0)
            .Select(folder => Path.Combine(folder, "node.exe")).FirstOrDefault(File.Exists);
        if (node is null)
        {
            Console.WriteLine("  (Node.js n'est pas installé : essai du module sauté)");
            return;
        }
        Check.Run("le vrai module : noms, scène allumée, appui, Boussole absente puis de retour", () => Module(node));
    }

    private static string Line(StreamReader reader)
    {
        var read = reader.ReadLineAsync();
        Check.True(read.Wait(3000), "rien reçu");
        return read.Result ?? "";
    }

    private static void Module(string node)
    {
        var folder = Directory.CreateTempSubdirectory("boussole-module-").FullName;
        var pipe = $"Boussole.Essai.{Guid.NewGuid():N}";
        var asked = new System.Collections.Concurrent.BlockingCollection<int>();
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        Process? process = null;
        SceneLink? link = null;
        Deck? deck = null;
        try
        {
            ZipFile.ExtractToDirectory(StreamDeck.Extract(folder), folder);
            var start = new ProcessStartInfo(node) { UseShellExecute = false, CreateNoWindow = true };
            start.Environment["BOUSSOLE_PIPE"] = @"\\.\pipe\" + pipe;
            // Node 24, celui du Stream Deck, l'a d'office ; l'option est nécessaire aux versions 20 et 21.
            start.ArgumentList.Add("--experimental-websocket");
            foreach (var argument in new[]
                     {
                         Path.Combine(folder, Id + ".sdPlugin", "plugin.js"), "-port", $"{((IPEndPoint)listener.LocalEndpoint).Port}",
                         "-pluginUUID", "MODULE", "-registerEvent", "registerPlugin", "-info", "{}",
                     }) start.ArgumentList.Add(argument);
            process = Process.Start(start)!;

            deck = new Deck(listener);
            Check.Equal("MODULE", deck.Next("registerPlugin").GetProperty("uuid").GetString(), "inscription");

            // Boussole n'est pas lancée.
            deck.Send(new { @event = "willAppear", context = "A", payload = new { settings = new { } } });
            Check.Equal(0, deck.Next("setSettings", "A").GetProperty("payload").GetProperty("scene").GetInt32(), "première touche");
            Check.Equal("Lance\nBoussole", deck.Title("A"), "sans Boussole");
            Check.True(!deck.Lit("A"), "allumée sans Boussole");
            deck.Send(new { @event = "keyDown", context = "A", payload = new { settings = new { scene = 0 } } });
            deck.Next("showAlert", "A");

            // La voici.
            var config = TwoScenes();
            link = new SceneLink(pipe, asked.Add);
            link.Publish(config);
            Check.Equal("Stream", deck.Title("A"), "nom");
            Check.True(!deck.Lit("A"), "allumée à tort");
            deck.Send(new { @event = "willAppear", context = "B", payload = new { settings = new { } } });
            Check.Equal(1, deck.Next("setSettings", "B").GetProperty("payload").GetProperty("scene").GetInt32(), "la touche suivante prend la scène suivante");
            Check.True(deck.Lit("B"), "scène en place éteinte");
            Check.Equal("Boulot du\nmatin trè…", deck.Title("B"), "nom long");

            deck.Send(new { @event = "keyDown", context = "A", payload = new { settings = new { scene = 0 } } });
            Check.True(asked.TryTake(out var scene, 3000) && scene == 0, "appui");
            config.ActiveScene = 0;
            link.Publish(config);
            Check.True(deck.Lit("A") && !deck.Lit("B"), "la lumière suit la scène");
            Check.Equal("Stream", deck.Title("A"), "nom gardé");
            deck.Title("B");

            // Une scène vide, et les réglages.
            deck.Send(new { @event = "didReceiveSettings", context = "B", payload = new { settings = new { scene = 4 } } });
            Check.Equal("Scène 5\nvide", deck.Title("B"), "vide");
            deck.Send(new { @event = "keyDown", context = "B", payload = new { settings = new { scene = 4 } } });
            deck.Next("showAlert", "B");
            Check.Equal(0, asked.Count, "scène vide demandée");
            deck.Send(new { @event = "sendToPlugin", context = "B", payload = new { names = true } });
            var names = deck.Next("sendToPropertyInspector", "B").GetProperty("payload");
            Check.True(names.GetProperty("running").GetBoolean() && names.GetProperty("names")[0].GetString() == "Stream", $"{names}");

            // Boussole se ferme, puis revient (mise à jour, par exemple).
            link.Dispose();
            Check.Equal("Lance\nBoussole", deck.Title("A"), "Boussole fermée");
            link = new SceneLink(pipe, asked.Add);
            link.Publish(config);
            Check.Equal("Stream", deck.Title("A"), "Boussole de retour");

            // Le logiciel Stream Deck s'arrête : le module doit s'arrêter seul.
            deck.Dispose();
            Check.True(process.WaitForExit(4000), "le module tourne encore");
        }
        finally
        {
            deck?.Dispose();
            link?.Dispose();
            if (process is { HasExited: false })
            {
                process.Kill();
                process.WaitForExit(2000);
            }
            process?.Dispose();
            Directory.Delete(folder, recursive: true);
        }
    }

    /// <summary>Un faux logiciel Stream Deck : juste ce qu'il faut de WebSocket pour un module.</summary>
    private sealed class Deck : IDisposable
    {
        private readonly TcpClient _client;
        private readonly WebSocket _socket;
        private readonly List<JsonElement> _received = [];
        private Task<JsonElement>? _pending;

        public Deck(TcpListener listener)
        {
            var accept = listener.AcceptTcpClientAsync();
            Check.True(accept.Wait(8000), "le module ne s'est pas connecté");
            _client = accept.Result;
            var stream = _client.GetStream();
            var request = "";
            var one = new byte[1];
            while (!request.EndsWith("\r\n\r\n") && stream.Read(one) == 1) request += (char)one[0];
            var key = request.Split("\r\n").First(line => line.StartsWith("Sec-WebSocket-Key:", StringComparison.OrdinalIgnoreCase)).Split(':')[1].Trim();
            var accepted = Convert.ToBase64String(SHA1.HashData(Encoding.ASCII.GetBytes(key + "258EAFA5-E914-47DA-95CA-C5AB0DC85B11")));
            stream.Write(Encoding.ASCII.GetBytes(
                "HTTP/1.1 101 Switching Protocols\r\nUpgrade: websocket\r\nConnection: Upgrade\r\nSec-WebSocket-Accept: " + accepted + "\r\n\r\n"));
            _socket = WebSocket.CreateFromStream(stream, new WebSocketCreationOptions { IsServer = true });
        }

        public void Send(object message) =>
            _socket.SendAsync(JsonSerializer.SerializeToUtf8Bytes(message), WebSocketMessageType.Text, true, default).Wait(3000);

        /// <summary>Le prochain message de ce type pour cette touche ; les autres sont gardés.</summary>
        public JsonElement Next(string name, string? context = null)
        {
            bool Wanted(JsonElement m) => m.GetProperty("event").GetString() == name &&
                (context is null || m.GetProperty("context").GetString() == context);
            var watch = Stopwatch.StartNew();
            while (true)
            {
                var index = _received.FindIndex(Wanted);
                if (index >= 0)
                {
                    var found = _received[index];
                    _received.RemoveAt(index);
                    return found;
                }
                Check.True(watch.ElapsedMilliseconds < 8000 && Receive(), $"{name} {context} n'est pas venu");
            }
        }

        private bool Receive()
        {
            _pending ??= ReadAsync();
            if (!_pending.Wait(5000)) return false;
            _received.Add(_pending.Result);
            _pending = null;
            return true;
        }

        private async Task<JsonElement> ReadAsync()
        {
            using var message = new MemoryStream();
            var buffer = new byte[8192];
            while (true)
            {
                var part = await _socket.ReceiveAsync(buffer.AsMemory(), default);
                message.Write(buffer, 0, part.Count);
                if (part.EndOfMessage) return JsonDocument.Parse(message.ToArray()).RootElement.Clone();
            }
        }

        public string? Title(string context) => Next("setTitle", context).GetProperty("payload").GetProperty("title").GetString();

        /// <summary>La touche montre-t-elle la scène en place ?</summary>
        public bool Lit(string context)
        {
            var image = Next("setImage", context).GetProperty("payload").GetProperty("image").GetString()!;
            const string Prefix = "data:image/svg+xml;base64,";
            Check.True(image.StartsWith(Prefix), "image");
            var svg = Encoding.UTF8.GetString(Convert.FromBase64String(image[Prefix.Length..]));
            System.Xml.Linq.XDocument.Parse(svg);
            return svg.Contains("linearGradient");
        }

        public void Dispose()
        {
            _socket.Dispose();
            _client.Dispose();
        }
    }
}
