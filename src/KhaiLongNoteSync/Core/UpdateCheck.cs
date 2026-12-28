using System;
using System.Collections.Generic;
using System.Globalization;

namespace KhaiLongNoteSync.Core
{
    /// <summary>One published GitHub Release, reduced to what the update notice needs.</summary>
    public sealed class ReleaseInfo
    {
        public string Version;          // normalised, no leading v: "0.1.4.0"
        public string Tag;              // as published: "v0.1.4"
        public string HtmlUrl;
        public DateTime? PublishedUtc;
        public string Body;             // release notes; carries the published hashes
        public List<ReleaseAsset> Assets = new List<ReleaseAsset>();
    }

    public sealed class UpdateCheckResult
    {
        // update-available | up-to-date | no-release | skipped-version |
        // check-failed | rate-limited
        public string Code;
        public ReleaseInfo Release;
        public int HttpStatus;
    }

    /// <summary>
    /// Deciding whether a newer KhaiLongNoteSync exists, without touching the
    /// network. The editor side fetches one public URL and hands the status
    /// and body here; everything that can be wrong about the answer — a repo
    /// with no releases yet, a rate limit, a tag that is not a version, a
    /// release the user already skipped — is decided in this file where the
    /// tests can reach it.
    ///
    /// The check itself only notices. Downloading and installing happen
    /// solely when the user presses "Update now", and then only the exact
    /// asset of this repository whose SHA-256 matches the published digest
    /// and the release notes; that machinery lives in UpdateInstall. A
    /// plugin that quietly fetched code from the network would be
    /// indistinguishable from the thing antivirus heuristics are trained
    /// to flag, and it would deserve it — so nothing here, or there, ever
    /// runs without the button.
    /// </summary>
    public static class UpdateCheck
    {
        public const string LatestReleaseApiUrl =
            "https://api.github.com/repos/ngophuhung/KhaiLongNoteSync/releases/latest";
        public const string ReleasesPageUrl =
            "https://github.com/ngophuhung/KhaiLongNoteSync/releases";

        /// <summary>Once a day is plenty for a plugin that releases when it releases.</summary>
        public static readonly TimeSpan CheckInterval = TimeSpan.FromDays(1);

        public static bool IsDue(bool enabled, DateTime? lastCheckUtc, DateTime nowUtc)
        {
            if (!enabled) return false;
            if (!lastCheckUtc.HasValue) return true;
            // A clock that jumped backwards must not silence the check for
            // the length of the jump; a stamp far in the future is treated
            // as no stamp at all.
            if (lastCheckUtc.Value > nowUtc.AddDays(1)) return true;
            return nowUtc - lastCheckUtc.Value >= CheckInterval;
        }

        /// <summary>
        /// Parse "v0.1.4", "0.1.4.0" or "0.2.0-beta" into comparable parts.
        /// Returns null for anything that is not a version, because a tag
        /// somebody named "christmas" must not become an update notice.
        /// </summary>
        public static int[] ParseVersion(string text, out bool prerelease)
        {
            prerelease = false;
            if (string.IsNullOrWhiteSpace(text)) return null;
            string value = text.Trim();
            if (value.StartsWith("v", StringComparison.OrdinalIgnoreCase))
                value = value.Substring(1);
            int dash = value.IndexOf('-');
            if (dash >= 0)
            {
                prerelease = dash < value.Length - 1;
                value = value.Substring(0, dash);
            }
            int plus = value.IndexOf('+');
            if (plus >= 0) value = value.Substring(0, plus);
            string[] pieces = value.Split('.');
            if (pieces.Length == 0 || pieces.Length > 4) return null;
            var parts = new int[4];
            for (int i = 0; i < pieces.Length; i++)
            {
                int number;
                if (!int.TryParse(pieces[i], NumberStyles.None,
                        CultureInfo.InvariantCulture, out number) || number < 0)
                    return null;
                parts[i] = number;
            }
            return parts;
        }

        public static string NormaliseVersion(string text)
        {
            bool prerelease;
            int[] parts = ParseVersion(text, out prerelease);
            if (parts == null) return null;
            string value = parts[0] + "." + parts[1] + "." + parts[2] + "." + parts[3];
            return prerelease ? value + "-pre" : value;
        }

        /// <summary>Negative, zero or positive, the usual way. Unparseable compares as oldest.</summary>
        public static int CompareVersions(string left, string right)
        {
            bool leftPre, rightPre;
            int[] a = ParseVersion(left, out leftPre);
            int[] b = ParseVersion(right, out rightPre);
            if (a == null && b == null) return 0;
            if (a == null) return -1;
            if (b == null) return 1;
            for (int i = 0; i < 4; i++)
                if (a[i] != b[i]) return a[i] < b[i] ? -1 : 1;
            // Same numbers: a prerelease is older than the release itself.
            if (leftPre == rightPre) return 0;
            return leftPre ? -1 : 1;
        }

        /// <summary>
        /// Turn one GitHub API answer into a decision. A 404 from the
        /// latest-release endpoint is how GitHub says "no published release
        /// yet" — that is the state this repository is in today, and it must
        /// be silence, not an error the user is shown.
        /// </summary>
        public static UpdateCheckResult Evaluate(int httpStatus, string body,
            string currentVersion, string skippedVersion)
        {
            var result = new UpdateCheckResult { HttpStatus = httpStatus };
            if (httpStatus == 404)
            {
                result.Code = "no-release";
                return result;
            }
            if (httpStatus == 403 || httpStatus == 429)
            {
                // Unauthenticated GitHub API calls are limited per address;
                // a shared office proxy can spend that budget for everybody.
                // Waiting a day is the whole remedy, so say nothing.
                result.Code = "rate-limited";
                return result;
            }
            if (httpStatus < 200 || httpStatus >= 300 || string.IsNullOrWhiteSpace(body))
            {
                result.Code = "check-failed";
                return result;
            }

            Dictionary<string, object> obj;
            try { obj = Json.ParseObject(body); }
            catch (Exception)
            {
                result.Code = "check-failed";
                return result;
            }

            string tag = Json.GetString(obj, "tag_name");
            string version = NormaliseVersion(tag);
            if (version == null)
            {
                result.Code = "check-failed";
                return result;
            }

            var release = new ReleaseInfo
            {
                Version = version,
                Tag = tag,
                HtmlUrl = SafeReleaseUrl(Json.GetString(obj, "html_url")),
                PublishedUtc = ParseTime(Json.GetString(obj, "published_at")),
                Body = Json.GetString(obj, "body"),
                Assets = ParseAssets(obj),
            };
            result.Release = release;

            if (CompareVersions(version, currentVersion) <= 0)
            {
                result.Code = "up-to-date";
                return result;
            }
            if (!string.IsNullOrEmpty(skippedVersion) &&
                CompareVersions(version, skippedVersion) <= 0)
            {
                result.Code = "skipped-version";
                return result;
            }
            result.Code = "update-available";
            return result;
        }

        /// <summary>
        /// The notice opens this URL in the user's browser, so it is only
        /// ever a page in this repository. Anything else the API might say —
        /// a moved repo, a compromised answer, a future field change —
        /// falls back to the releases page rather than being followed.
        /// </summary>
        public static string SafeReleaseUrl(string url)
        {
            const string prefix = "https://github.com/ngophuhung/KhaiLongNoteSync/releases";
            if (!string.IsNullOrEmpty(url) &&
                url.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                return url;
            return ReleasesPageUrl;
        }

        private static List<ReleaseAsset> ParseAssets(Dictionary<string, object> obj)
        {
            var assets = new List<ReleaseAsset>();
            object raw;
            var list = obj != null && obj.TryGetValue("assets", out raw)
                ? raw as List<object> : null;
            if (list == null) return assets;
            foreach (object item in list)
            {
                var entry = item as Dictionary<string, object>;
                if (entry == null) continue;
                assets.Add(new ReleaseAsset
                {
                    Name = Json.GetString(entry, "name"),
                    DownloadUrl = Json.GetString(entry, "browser_download_url"),
                    DigestSha256 = UpdateInstall.NormaliseHash(
                        Json.GetString(entry, "digest")),
                    Size = Json.GetLong(entry, "size", 0),
                });
            }
            return assets;
        }

        private static DateTime? ParseTime(string text)
        {
            DateTime parsed;
            if (!string.IsNullOrEmpty(text) &&
                DateTime.TryParse(text, CultureInfo.InvariantCulture,
                    DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal,
                    out parsed))
                return parsed;
            return null;
        }
    }
}
