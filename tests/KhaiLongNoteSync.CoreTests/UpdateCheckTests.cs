using System;
using KhaiLongNoteSync.Core;

namespace KhaiLongNoteSync.CoreTests
{
    /// <summary>
    /// The update notice, decided without a network. The cases that matter
    /// are the quiet ones: a repository with no release yet (this one,
    /// today), a rate limit spent by a shared proxy, and a version the
    /// user already said no to must all produce silence, not a dialog.
    /// </summary>
    public static class UpdateCheckTests
    {
        private static string Body(string tag)
        {
            return "{\"tag_name\":\"" + tag + "\"," +
                   "\"html_url\":\"https://github.com/ngophuhung/KhaiLongNoteSync/releases/tag/" + tag + "\"," +
                   "\"published_at\":\"2026-12-22T03:00:00Z\"}";
        }

        public static void Register()
        {
            T.Test("update: a newer release is an update, with its date and page", delegate
            {
                UpdateCheckResult r = UpdateCheck.Evaluate(200, Body("v0.1.4"), "0.1.3.0", null);
                T.Equal("update-available", r.Code, "newer tag");
                T.Equal("0.1.4.0", r.Release.Version, "normalised version");
                T.True(r.Release.PublishedUtc.HasValue, "published date parsed");
                T.True(r.Release.HtmlUrl.EndsWith("/releases/tag/v0.1.4", StringComparison.Ordinal),
                    "release page kept");
            });

            T.Test("update: the same version is up to date, v prefix or not", delegate
            {
                T.Equal("up-to-date",
                    UpdateCheck.Evaluate(200, Body("v0.1.3"), "0.1.3.0", null).Code, "v0.1.3 vs 0.1.3.0");
                T.Equal("up-to-date",
                    UpdateCheck.Evaluate(200, Body("0.1.3.0"), "0.1.3.0", null).Code, "identical");
            });

            T.Test("update: an older release never asks anybody to downgrade", delegate
            {
                T.Equal("up-to-date",
                    UpdateCheck.Evaluate(200, Body("v0.1.2"), "0.1.3.0", null).Code, "older tag");
                T.True(UpdateCheck.CompareVersions("0.2.0", "0.10.0") < 0,
                    "numbers compare as numbers, not text");
                T.True(UpdateCheck.CompareVersions("0.2.0-beta", "0.2.0") < 0,
                    "a prerelease is older than its release");
            });

            T.Test("update: no release yet is silence, not an error", delegate
            {
                // GitHub answers the latest-release endpoint with 404 until
                // the first release is published.
                UpdateCheckResult r = UpdateCheck.Evaluate(404,
                    "{\"message\":\"Not Found\"}", "0.1.3.0", null);
                T.Equal("no-release", r.Code, "404 means none published");
                T.True(r.Release == null, "nothing to announce");
            });

            T.Test("update: rate limits and failures stay quiet and distinct", delegate
            {
                T.Equal("rate-limited",
                    UpdateCheck.Evaluate(403, "{}", "0.1.3.0", null).Code, "403");
                T.Equal("rate-limited",
                    UpdateCheck.Evaluate(429, "{}", "0.1.3.0", null).Code, "429");
                T.Equal("check-failed",
                    UpdateCheck.Evaluate(500, "{}", "0.1.3.0", null).Code, "500");
                T.Equal("check-failed",
                    UpdateCheck.Evaluate(200, "not json", "0.1.3.0", null).Code, "bad body");
                T.Equal("check-failed",
                    UpdateCheck.Evaluate(200, Body("christmas"), "0.1.3.0", null).Code,
                    "a tag that is not a version");
            });

            T.Test("update: a skipped version stays skipped until a newer one", delegate
            {
                T.Equal("skipped-version",
                    UpdateCheck.Evaluate(200, Body("v0.1.4"), "0.1.3.0", "0.1.4.0").Code,
                    "the skipped one");
                T.Equal("update-available",
                    UpdateCheck.Evaluate(200, Body("v0.1.5"), "0.1.3.0", "0.1.4.0").Code,
                    "the one after it");
            });

            T.Test("update: the daily gate, the off switch and a jumped clock", delegate
            {
                DateTime now = new DateTime(2026, 12, 22, 10, 0, 0, DateTimeKind.Utc);
                T.True(UpdateCheck.IsDue(true, null, now), "never checked");
                T.False(UpdateCheck.IsDue(true, now.AddHours(-23), now), "checked yesterday-ish");
                T.True(UpdateCheck.IsDue(true, now.AddDays(-1), now), "a day has passed");
                T.False(UpdateCheck.IsDue(false, null, now), "switched off");
                T.False(UpdateCheck.IsDue(false, now.AddDays(-30), now), "off stays off");
                T.True(UpdateCheck.IsDue(true, now.AddDays(30), now),
                    "a stamp far in the future does not silence the check");
            });

            T.Test("update: the browser only ever opens this repository", delegate
            {
                T.Equal(UpdateCheck.ReleasesPageUrl,
                    UpdateCheck.SafeReleaseUrl("https://example.com/evil"), "foreign host");
                T.Equal(UpdateCheck.ReleasesPageUrl,
                    UpdateCheck.SafeReleaseUrl(null), "missing");
                string good = "https://github.com/ngophuhung/KhaiLongNoteSync/releases/tag/v0.1.4";
                T.Equal(good, UpdateCheck.SafeReleaseUrl(good), "our own release page");
            });
        }
    }
}
