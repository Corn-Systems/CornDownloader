using System;
using System.Net.Http;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace CornDownloader
{
    internal sealed class updateInfo
    {
        public bool   isNewer     { get; init; }
        public string latestTag   { get; init; }
        public string releaseUrl  { get; init; }
    }

    // Non-blocking check against GitHub Releases. Never throws; returns null when the
    // check couldn't complete (offline, rate-limited, API shape changed).
    internal static class updateChecker
    {
        private static readonly HttpClient _http = new HttpClient { Timeout = TimeSpan.FromSeconds(8) };

        static updateChecker()
        {
            _http.DefaultRequestHeaders.UserAgent.ParseAdd(appInfo.userAgent);
            _http.DefaultRequestHeaders.Accept.ParseAdd("application/vnd.github+json");
        }

        public static async Task<updateInfo> checkAsync(CancellationToken ct = default)
        {
            try
            {
                string url = $"https://api.github.com/repos/{appInfo.repoOwner}/{appInfo.repoName}/releases/latest";
                using var resp = await _http.GetAsync(url, ct);
                if (!resp.IsSuccessStatusCode)
                {
                    sessionLog.write($"[UPDATE] GitHub returned {(int)resp.StatusCode}");
                    return null;
                }

                using var doc = JsonDocument.Parse(await resp.Content.ReadAsStringAsync(ct));
                var root = doc.RootElement;
                string tag  = root.TryGetProperty("tag_name", out var t) ? t.GetString() : null;
                string html = root.TryGetProperty("html_url", out var h) ? h.GetString() : appInfo.releasesUrl;
                if (string.IsNullOrWhiteSpace(tag)) return null;

                bool newer = isNewer(tag, appInfo.version);
                sessionLog.write($"[UPDATE] latest={tag} current={appInfo.version} newer={newer}");
                return new updateInfo { isNewer = newer, latestTag = tag, releaseUrl = html };
            }
            catch (OperationCanceledException) { return null; }
            catch (Exception ex)
            {
                sessionLog.write("UPDATE", ex);
                return null;
            }
        }

        internal static bool isNewer(string remoteTag, string local)
        {
            if (!Version.TryParse(normalize(remoteTag), out var remote)) return false;
            if (!Version.TryParse(normalize(local), out var current)) return false;
            // Version treats a missing component as -1, so "1.4" < "1.4.0" and a "v1.4.0" tag
            // against a "1.4" build reported a phantom update. Compare on three parts.
            return pad(remote) > pad(current);
        }

        private static Version pad(Version v) =>
            new Version(v.Major, Math.Max(0, v.Minor), Math.Max(0, v.Build));

        private static string normalize(string v)
        {
            if (string.IsNullOrWhiteSpace(v)) return "0.0.0";
            v = v.Trim();
            if (v.StartsWith("v", StringComparison.OrdinalIgnoreCase)) v = v.Substring(1);
            int cut = v.IndexOfAny(new[] { '-', '+', ' ' });
            if (cut > 0) v = v.Substring(0, cut);
            // Version.TryParse needs at least major.minor
            return v.Contains('.') ? v : v + ".0";
        }
    }
}
