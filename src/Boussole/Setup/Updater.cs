using System.IO;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text.Json;

namespace Boussole.Setup;

/// <summary>Une version publiée sur GitHub. « Sha256 » : l'empreinte que GitHub a calculée à la publication.</summary>
public sealed record Release(Version Version, string Page, string Download, long Size, string Sha256);

/// <summary>
/// Met Boussole à jour depuis les versions publiées sur GitHub. La demande ne contient rien sur l'utilisateur ni sur
/// son ordinateur.
/// </summary>
public sealed class Updater(HttpMessageHandler? handler = null) : IDisposable
{
    public const string Page = "https://github.com/LcsDtz/Boussole/releases/latest";
    private const string Latest = "https://api.github.com/repos/LcsDtz/Boussole/releases/latest";
    // Le seul endroit d'où l'on accepte un programme.
    private const string Source = "https://github.com/LcsDtz/Boussole/releases/download/";
    private const string Asset = "Boussole.exe";
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(30);

    private readonly HttpClient _http = Client(handler);

    public static Version Current => Short(typeof(Updater).Assembly.GetName().Version ?? new Version(1, 0, 0));

    private static HttpClient Client(HttpMessageHandler? handler)
    {
        // Le délai ne couvre que la réponse : un gros téléchargement peut durer.
        var http = new HttpClient(handler ?? new HttpClientHandler()) { Timeout = Patience };
        http.DefaultRequestHeaders.UserAgent.ParseAdd("Boussole"); // GitHub refuse les demandes anonymes
        return http;
    }

    private static Version Short(Version version) => new(version.Major, version.Minor, Math.Max(version.Build, 0));

    /// <summary>La dernière version publiée, si elle est plus récente que « current ».</summary>
    /// <exception cref="HttpRequestException">GitHub n'a pas répondu, ou pas comme prévu.</exception>
    public async Task<Release?> FindNewerAsync(Version current, CancellationToken cancel = default)
    {
        using var response = await _http.GetAsync(Latest, cancel).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();
        var text = await response.Content.ReadAsStringAsync(cancel).ConfigureAwait(false);
        return Parse(text) is { } release && release.Version > Short(current) ? release : null;
    }

    /// <summary>Rien si la version n'a pas de programme téléchargeable et vérifiable.</summary>
    internal static Release? Parse(string json)
    {
        try
        {
            using var document = JsonDocument.Parse(json);
            var root = document.RootElement;
            var tag = root.GetProperty("tag_name").GetString() ?? "";
            if (!Version.TryParse(tag.TrimStart('v', 'V'), out var version)) return null;
            foreach (var asset in root.GetProperty("assets").EnumerateArray())
            {
                if (asset.GetProperty("name").GetString() != Asset) continue;
                var download = asset.GetProperty("browser_download_url").GetString() ?? "";
                var digest = asset.TryGetProperty("digest", out var value) ? value.GetString() ?? "" : "";
                if (!download.StartsWith(Source, StringComparison.Ordinal) || !digest.StartsWith("sha256:", StringComparison.Ordinal)) return null;
                return new Release(Short(version), Page, download, asset.GetProperty("size").GetInt64(), digest["sha256:".Length..]);
            }
            return null;
        }
        catch (Exception e) when (e is JsonException or KeyNotFoundException or InvalidOperationException or FormatException)
        {
            throw new HttpRequestException("La réponse de GitHub est illisible.", e);
        }
    }

    /// <summary>Télécharge et vérifie. En cas d'échec, il ne reste rien sur le disque.</summary>
    /// <exception cref="InvalidDataException">Le fichier reçu n'est pas celui qui a été publié.</exception>
    public async Task DownloadAsync(Release release, string destination, IProgress<double>? progress = null, CancellationToken cancel = default)
    {
        try
        {
            using var response = await _http.GetAsync(release.Download, HttpCompletionOption.ResponseHeadersRead, cancel).ConfigureAwait(false);
            response.EnsureSuccessStatusCode();
            using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            long total = 0;
            await using (var input = await response.Content.ReadAsStreamAsync(cancel).ConfigureAwait(false))
            await using (var output = new FileStream(destination, FileMode.Create, FileAccess.Write, FileShare.None))
            {
                using var stall = CancellationTokenSource.CreateLinkedTokenSource(cancel);
                var buffer = new byte[128 * 1024];
                while (true)
                {
                    stall.CancelAfter(Patience);
                    int read;
                    try
                    {
                        read = await input.ReadAsync(buffer, stall.Token).ConfigureAwait(false);
                    }
                    catch (OperationCanceledException) when (!cancel.IsCancellationRequested)
                    {
                        throw new HttpRequestException("Le téléchargement s'est interrompu.");
                    }
                    if (read == 0) break;
                    total += read;
                    if (total > release.Size) break;
                    hash.AppendData(buffer, 0, read);
                    await output.WriteAsync(buffer.AsMemory(0, read), cancel).ConfigureAwait(false);
                    progress?.Report((double)total / release.Size);
                }
            }
            if (total != release.Size || !Convert.ToHexString(hash.GetHashAndReset()).Equals(release.Sha256, StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("Le fichier reçu n'est pas celui qui a été publié.");
        }
        catch
        {
            TryDelete(destination);
            throw;
        }
    }

    public static string FreshFor(string program) => program + ".nouveau";
    private static string OldFor(string program) => program + ".ancien";

    /// <summary>Vrai si l'on peut écrire à côté du programme.</summary>
    public static bool CanReplace(string program)
    {
        var probe = program + ".essai";
        try
        {
            using (File.Create(probe, 1, FileOptions.DeleteOnClose)) return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    /// <summary>Met la nouvelle version à la place du programme : Windows laisse renommer un programme qui tourne.</summary>
    public static void Replace(string program)
    {
        File.Move(program, OldFor(program), overwrite: true);
        try
        {
            File.Move(FreshFor(program), program);
        }
        catch
        {
            File.Move(OldFor(program), program);
            throw;
        }
    }

    /// <summary>La nouvelle version n'a pas démarré : l'ancienne reprend sa place.</summary>
    public static void Undo(string program)
    {
        File.Move(program, FreshFor(program), overwrite: true);
        File.Move(OldFor(program), program);
        TryDelete(FreshFor(program));
    }

    /// <summary>Efface l'ancienne version, une fois la nouvelle lancée.</summary>
    public static async Task CleanUpAsync(string program)
    {
        TryDelete(FreshFor(program));
        // L'ancienne met un instant à se terminer.
        for (var i = 0; i < 20 && !TryDelete(OldFor(program)); i++) await Task.Delay(500).ConfigureAwait(false);
    }

    private static bool TryDelete(string file)
    {
        try
        {
            File.Delete(file);
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    public void Dispose() => _http.Dispose();
}