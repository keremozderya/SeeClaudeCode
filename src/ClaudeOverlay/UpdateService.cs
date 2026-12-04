using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Windows.Threading;
using ClaudeOverlay.Core;

namespace ClaudeOverlay;

/// <summary>
/// Checks GitHub for a newer release (30 s after start, then every 6 hours), downloads the exe next to
/// the installed one, checks its SHA-256 against the digest GitHub publishes, and swaps it in once nothing
/// is waiting for the user (no question, no unseen "Done"), restarting into the new version.
/// </summary>
public sealed class UpdateService : IDisposable
{
    private const long MaxDownloadBytes = 300L * 1024 * 1024;
    private static readonly TimeSpan FirstCheck = TimeSpan.FromSeconds(30), Every = TimeSpan.FromHours(6);

    private static readonly HttpClient Http = CreateClient();

    private readonly Func<Preferences> _prefs;
    private readonly Func<bool> _isIdle;
    private readonly Action _restart;
    private readonly DispatcherTimer _check = new() { Interval = FirstCheck };
    private readonly DispatcherTimer _applyWhenIdle = new() { Interval = TimeSpan.FromSeconds(10) };
    private string? _downloaded;
    private bool _busy;

    /// <param name="isIdle">True when restarting would lose nothing the user still needs to see.</param>
    /// <param name="restart">Shuts this instance down after the new exe has been started.</param>
    public UpdateService(Func<Preferences> prefs, Func<bool> isIdle, Action restart)
    {
        (_prefs, _isIdle, _restart) = (prefs, isIdle, restart);
        _check.Tick += async (_, _) =>
        {
            _check.Interval = Every;
            await CheckAsync();
        };
        _applyWhenIdle.Tick += (_, _) => ApplyIfIdle();
        _check.Start();
    }

    private static string DownloadPath => Path.Combine(Installation.InstallDir, "SeeClaudeCode.new.exe");

    private async Task CheckAsync()
    {
        if (_busy || _downloaded is not null || !_prefs().AutoUpdate) return;
        _busy = true;
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, UpdateChecker.LatestReleaseApi);
            request.Headers.Accept.ParseAdd("application/vnd.github+json");
            using var answer = await Http.SendAsync(request);
            answer.EnsureSuccessStatusCode();
            var json = await answer.Content.ReadAsStringAsync();
            if (UpdateChecker.Parse(json) is not { } release) return;
            if (!UpdateChecker.IsNewer(release.Version, Installation.Version)) return;
            if (release.Size is <= 0 or > MaxDownloadBytes) return;

            await DownloadAsync(release);
            _downloaded = DownloadPath;
            _applyWhenIdle.Start();
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or IOException or UnauthorizedAccessException)
        {
            // Offline or GitHub unreachable: try again at the next check.
        }
        finally
        {
            _busy = false;
        }
    }

    private static async Task DownloadAsync(ReleaseInfo release)
    {
        var tmp = DownloadPath + ".part";
        try
        {
            using (var response = await Http.GetAsync(release.AssetUrl, HttpCompletionOption.ResponseHeadersRead))
            {
                response.EnsureSuccessStatusCode();
                await using var source = await response.Content.ReadAsStreamAsync();
                await using var file = File.Create(tmp);
                var buffer = new byte[81920];
                long total = 0;
                int read;
                while ((read = await source.ReadAsync(buffer)) > 0)
                {
                    total += read;
                    if (total > MaxDownloadBytes) throw new IOException("Download larger than expected.");
                    await file.WriteAsync(buffer.AsMemory(0, read));
                }
                if (total != release.Size) throw new IOException("Download size does not match the release.");
            }
            await using (var check = File.OpenRead(tmp))
            {
                if (!UpdateChecker.HashMatches(check, release.Sha256))
                    throw new IOException("Downloaded file does not match the published SHA-256.");
            }
            File.Move(tmp, DownloadPath, overwrite: true);
        }
        finally
        {
            if (File.Exists(tmp)) File.Delete(tmp);
        }
    }

    private void ApplyIfIdle()
    {
        if (_downloaded is null || !_isIdle()) return;
        _applyWhenIdle.Stop();
        try
        {
            ExeSwap.Apply(Installation.ExePath, _downloaded);
            Process.Start(new ProcessStartInfo(Installation.ExePath, "--after-update")
            {
                UseShellExecute = false,
                WorkingDirectory = Installation.InstallDir,
            });
            _restart();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.ComponentModel.Win32Exception)
        {
            _downloaded = null; // try again from scratch at the next check
        }
    }

    private static HttpClient CreateClient()
    {
        var client = new HttpClient { Timeout = TimeSpan.FromMinutes(5) };
        // GitHub's API requires a User-Agent.
        client.DefaultRequestHeaders.UserAgent.ParseAdd($"SeeClaudeCode/{Installation.VersionText.TrimStart('v')}");
        return client;
    }

    public void Dispose()
    {
        _check.Stop();
        _applyWhenIdle.Stop();
    }
}
