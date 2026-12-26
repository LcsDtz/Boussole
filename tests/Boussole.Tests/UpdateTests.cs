using System.IO;
using System.Net;
using System.Net.Http;
using System.Security.Cryptography;
using Boussole.Setup;

namespace Boussole.Tests;

/// <summary>La mise à jour, avec un faux GitHub et un faux programme.</summary>
internal static class UpdateTests
{
    private sealed class FakeGitHub(string json, byte[] file) : HttpMessageHandler
    {
        public List<string> Asked { get; } = [];
        public string? UserAgent { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancel)
        {
            Asked.Add(request.RequestUri!.ToString());
            UserAgent = request.Headers.UserAgent.ToString();
            HttpContent content = Asked[^1].StartsWith("https://api.github.com/") ? new StringContent(json) : new ByteArrayContent(file);
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = content });
        }
    }

    private const string Link = "https://github.com/LcsDtz/Boussole/releases/download/v1.2.0/Boussole.exe";

    private static string Json(string tag, byte[] file, string link = Link, string name = "Boussole.exe") => $$"""
        {"tag_name":"{{tag}}","assets":[{"name":"notes.txt","size":1,"browser_download_url":"x"},
        {"name":"{{name}}","size":{{file.Length}},"digest":"sha256:{{Convert.ToHexStringLower(SHA256.HashData(file))}}","browser_download_url":"{{link}}"}]}
        """;

    public static void Run()
    {
        Console.WriteLine("Mise à jour");
        var file = Enumerable.Range(0, 300_000).Select(i => (byte)(i * 7)).ToArray();

        Check.Run("seule une version plus récente est proposée", () =>
        {
            Release? Newer(string tag, string current) =>
                new Updater(new FakeGitHub(Json(tag, file), file)).FindNewerAsync(Version.Parse(current)).GetAwaiter().GetResult();
            Check.Equal(new Version(1, 2, 0), Newer("v1.2.0", "1.1.0.0")?.Version, "plus récente");
            Check.Equal(new Version(1, 10, 0), Newer("v1.10.0", "1.9.3")?.Version, "1.10 après 1.9");
            Check.Equal(null, Newer("v1.2.0", "1.2.0.0"), "la même");
            Check.Equal(null, Newer("v1.0.0", "1.1.0"), "plus ancienne");
            Check.Equal(null, Newer("essai", "1.1.0"), "nom inattendu");
        });

        Check.Run("un programme venu d'ailleurs, ou sans empreinte, est refusé", () =>
        {
            Check.Equal(null, Updater.Parse(Json("v2.0.0", file, "https://exemple.fr/Boussole.exe")), "autre site");
            Check.Equal(null, Updater.Parse(Json("v2.0.0", file, "https://github.com/autre/Boussole/releases/download/v2/Boussole.exe")), "autre dépôt");
            Check.Equal(null, Updater.Parse(Json("v2.0.0", file).Replace("sha256:", "md5:")), "empreinte");
            Check.Equal(null, Updater.Parse(Json("v2.0.0", file, name: "autre.exe")), "autre fichier");
            Throws<HttpRequestException>(() => Updater.Parse("<html>"), "réponse illisible");
        });

        var folder = Directory.CreateTempSubdirectory("boussole-maj-").FullName;
        try
        {
            var program = Path.Combine(folder, "Boussole.exe");
            var fresh = Updater.FreshFor(program);

            Check.Run("le téléchargement est vérifié ; un fichier abîmé ne reste pas", () =>
            {
                var github = new FakeGitHub(Json("v1.2.0", file), file);
                var updater = new Updater(github);
                var release = updater.FindNewerAsync(new Version(1, 1, 0)).GetAwaiter().GetResult()!;
                updater.DownloadAsync(release, fresh).GetAwaiter().GetResult();
                Check.True(File.ReadAllBytes(fresh).SequenceEqual(file), "contenu");
                Check.Equal("Boussole", github.UserAgent, "ce que GitHub apprend de nous");
                Check.Equal(2, github.Asked.Count, "demandes");
                File.Delete(fresh);

                foreach (var bad in new[] { file[..^1], [.. file, 1], [.. file[..^1], (byte)(file[^1] + 1)] })
                {
                    Throws<InvalidDataException>(() => new Updater(new FakeGitHub("", bad)).DownloadAsync(release, fresh).GetAwaiter().GetResult(), "abîmé");
                    Check.True(!File.Exists(fresh), "fichier abîmé resté");
                }
                using var cancelled = new CancellationTokenSource();
                cancelled.Cancel();
                Throws<OperationCanceledException>(() => updater.DownloadAsync(release, fresh, cancel: cancelled.Token).GetAwaiter().GetResult(), "annulé");
                Check.True(!File.Exists(fresh), "fichier annulé resté");
            });

            Check.Run("le programme est remplacé, ou remis en place si ça échoue", () =>
            {
                File.WriteAllText(program, "ancien");
                Throws<FileNotFoundException>(() => Updater.Replace(program), "rien à installer");
                Check.Equal("ancien", File.ReadAllText(program), "retour arrière");

                File.WriteAllText(fresh, "nouveau");
                Check.True(Updater.CanReplace(program), "dossier");
                Updater.Replace(program);
                Check.Equal("nouveau", File.ReadAllText(program), "remplacé");
                Updater.Undo(program);
                Check.Equal("ancien", File.ReadAllText(program), "annulé");
                Check.Equal(1, Directory.GetFiles(folder).Length, "restes");

                File.WriteAllText(fresh, "nouveau");
                Updater.Replace(program);
                Updater.CleanUpAsync(program).GetAwaiter().GetResult();
                Check.Equal("nouveau", File.ReadAllText(program), "nouvelle version");
                Check.Equal(1, Directory.GetFiles(folder).Length, "restes après démarrage");
            });
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    private static void Throws<T>(Action action, string what) where T : Exception
    {
        try
        {
            action();
        }
        catch (T)
        {
            return;
        }
        throw new InvalidOperationException($"{what} : aucune erreur {typeof(T).Name}");
    }
}