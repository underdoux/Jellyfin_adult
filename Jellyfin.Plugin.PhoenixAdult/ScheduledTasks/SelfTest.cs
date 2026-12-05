using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using MediaBrowser.Controller.Entities;
using MediaBrowser.Controller.Entities.Movies;
using MediaBrowser.Controller.Library;
using MediaBrowser.Controller.Providers;
using MediaBrowser.Model.Entities;
using MediaBrowser.Model.Tasks;
using Newtonsoft.Json;
using PhoenixAdult.Helpers;
using PhoenixAdult.Helpers.Utils;
using PhoenixAdult.Providers;

#if __EMBY__
using MediaBrowser.Model.Configuration;
#endif

namespace PhoenixAdult.ScheduledTasks
{
    /// <summary>
    /// Run by hand from the dashboard to see whether the plugin can work: checks the database, the library settings, every JAV source
    /// and tries to match a few files of the library without changing them. Every line goes to the Jellyfin log with a "[SelfTest]" prefix,
    /// and the task ends as failed when something stops the plugin from working.
    /// </summary>
    public class SelfTest : IScheduledTask
    {
        /// <summary>A title every JAV source has (r18.dev, javdatabase.com and the DMM image server).</summary>
        private const string TestJAVID = "SSIS-001";

        private const int LibrarySampleSize = 5;

        private static readonly int[] JAVSiteIDs = { 38, 42, 52, 53, 54, 55 };

        private readonly ILibraryManager libraryManager;

        private readonly List<string> problems = new List<string>();

        private readonly List<ReportLine> lines = new List<ReportLine>();

        /// <summary>Folders of the libraries that use the plugin; null when unknown (Emby, or the settings could not be read).</summary>
        private List<string> pluginLibraryFolders;

        public SelfTest(ILibraryManager libraryManager)
        {
            this.libraryManager = libraryManager;
        }

        public string Key => Plugin.Instance.Name + "SelfTest";

        public string Name => "Self Test";

        public string Description => "Checks the database, the library settings and every JAV source, then tries to match a few library files without changing them. Results are in the Jellyfin log, lines start with [SelfTest].";

        public string Category => Plugin.Instance.Name;

#if __EMBY__
        public async Task Execute(CancellationToken cancellationToken, IProgress<double> progress)
#else
        public async Task ExecuteAsync(IProgress<double> progress, CancellationToken cancellationToken)
#endif
        {
            this.problems.Clear();
            this.lines.Clear();
            this.pluginLibraryFolders = null;
            progress?.Report(0);

            this.Info($"Started, {Plugin.Instance.Name} {Plugin.Instance.Version}");

            this.CheckDatabase();
            this.CheckSettings();
#if !__EMBY__
            try
            {
                this.CheckLibraries();
            }
            catch (Exception e)
            {
                this.Warning($"Libraries: could not read the library settings: {e.Message}");
            }
#endif
            progress?.Report(10);

            await this.CheckSources(cancellationToken).ConfigureAwait(false);
            progress?.Report(70);

            await this.CheckLibraryFiles(cancellationToken).ConfigureAwait(false);
            progress?.Report(100);

            if (this.problems.Any())
            {
                var summary = $"Finished with {this.problems.Count} problem(s): {string.Join(" | ", this.problems)}";
                Logger.Error("[SelfTest] " + summary);
                this.SaveReport();

                // Failing the task is the only way to show the result on the scheduled tasks page.
                throw new InvalidOperationException(summary);
            }

            this.Info("Finished, everything works");
            this.SaveReport();
        }

        public IEnumerable<TaskTriggerInfo> GetDefaultTriggers()
            => Enumerable.Empty<TaskTriggerInfo>();

        private static int CountOf<T>(IEnumerable<T> items)
            => items?.Count() ?? 0;

        /// <summary>True when the path is inside one of the folders: "/movies-f2/a.mp4" is inside "/movies-f2", not inside "/movies-f".</summary>
        private static bool IsInside(string path, IEnumerable<string> folders)
            => !string.IsNullOrEmpty(path)
                && folders.Any(folder => path.StartsWith(folder.TrimEnd('/', '\\') + Path.DirectorySeparatorChar, StringComparison.Ordinal));

        private void Info(string text)
            => this.Info(text, text);

        /// <summary>
        /// The report is kept in the plugin settings, which every signed-in user can read, so it never gets file names or paths:
        /// <paramref name="reportText"/> is what the report shows (null: nothing), the log keeps the full text.
        /// </summary>
        private void Info(string text, string reportText)
        {
            Logger.Info("[SelfTest] " + text);
            if (reportText != null)
            {
                this.lines.Add(new ReportLine { Level = "info", Text = reportText });
            }
        }

        private void Warning(string text)
            => this.Warning(text, text);

        private void Warning(string text, string reportText)
        {
            Logger.Warning("[SelfTest] " + text);
            if (reportText != null)
            {
                this.lines.Add(new ReportLine { Level = "warning", Text = reportText });
            }
        }

        private void Problem(string text)
        {
            Logger.Error("[SelfTest] " + text);
            this.lines.Add(new ReportLine { Level = "error", Text = text });
            this.problems.Add(text);
        }

        /// <summary>Kept in the plugin settings so the settings page can show the last run.</summary>
        private void SaveReport()
        {
            var report = new Report
            {
                Time = DateTime.UtcNow,
                Passed = !this.problems.Any(),
                Lines = this.lines,
            };

            try
            {
                Plugin.Instance.Configuration.SelfTestReport = JsonConvert.SerializeObject(report);
                Plugin.Instance.SaveConfiguration();
            }
            catch (Exception e)
            {
                Logger.Warning($"[SelfTest] Could not save the report for the settings page: {e.Message}");
            }
        }

        private void CheckDatabase()
        {
            try
            {
                Database.EnsureLoaded();

                var sites = Database.SiteList.Sites;
                if (sites == null || !sites.Any())
                {
                    this.Problem("Database: SiteList.json is missing or empty, run the \"Update Database\" task");
                    return;
                }

                this.Info($"OK Database: {sites.Count} networks, {CountOf(Database.Actors.ActorsReplace)} actor names, {CountOf(Database.Genres.GenresReplace)} genre names");

                foreach (var siteID in JAVSiteIDs)
                {
                    if (Helper.GetProviderBySiteID(siteID) == null)
                    {
                        this.Problem($"Database: no provider for JAV site {siteID}, the SiteList.json in use is older than this plugin version");
                    }
                }
            }
            catch (Exception e)
            {
                this.Problem($"Database: {e.Message}");
            }
        }

        private void CheckSettings()
        {
            var config = Plugin.Instance.Configuration;

            if (config.DisableAutoIdentify)
            {
                this.Warning("Settings: \"Disable auto identify\" is on, a library scan matches nothing; use Identify on each item");
            }

            if (string.IsNullOrEmpty(config.DMMApiID) || string.IsNullOrEmpty(config.DMMAffiliateID))
            {
                this.Info("Settings: FANZA API ID / affiliate ID not set, the FANZA source is skipped (optional)");
            }
        }

#if !__EMBY__
        /// <summary>Jellyfin only asks the plugin when it is ticked as a movie metadata downloader of the library.</summary>
        private void CheckLibraries()
        {
            var name = Plugin.Instance.Name;
            var enabledFolders = new List<string>();
            var enabledLibraries = 0;
            var movieLibraries = 0;

            foreach (var folder in this.libraryManager.GetVirtualFolders())
            {
                var collectionType = Convert.ToString(folder.CollectionType, CultureInfo.InvariantCulture);
                var isMovieLibrary = string.IsNullOrEmpty(collectionType)
                    || collectionType.Equals("movies", StringComparison.OrdinalIgnoreCase)
                    || collectionType.Equals("mixed", StringComparison.OrdinalIgnoreCase);
                if (!isMovieLibrary)
                {
                    continue;
                }

                movieLibraries++;
                var reportLabel = $"Library \"{folder.Name}\"";
                var label = $"{reportLabel} ({string.Join(", ", folder.Locations ?? Array.Empty<string>())})";
                var typeOptions = folder.LibraryOptions?.GetTypeOptions("Movie");
                if (typeOptions == null)
                {
                    this.Warning($"{label}: no movie downloader list saved, open Manage Library and tick {name}", $"{reportLabel}: no movie downloader list saved, open Manage Library and tick {name}");
                    continue;
                }

                var metadataFetchers = typeOptions.MetadataFetchers ?? Array.Empty<string>();
                if (!metadataFetchers.Contains(name, StringComparer.OrdinalIgnoreCase))
                {
                    this.Warning($"{label}: {name} is NOT ticked under \"Metadata downloaders\", the plugin is never asked for this library", $"{reportLabel}: {name} is NOT ticked under \"Metadata downloaders\", the plugin is never asked for this library");
                    continue;
                }

                enabledLibraries++;
                enabledFolders.AddRange(folder.Locations ?? Array.Empty<string>());

                var order = typeOptions.MetadataFetcherOrder ?? Array.Empty<string>();
                var position = Array.FindIndex(order, o => o.Equals(name, StringComparison.OrdinalIgnoreCase));
                if (position > 0)
                {
                    this.Warning($"{label}: {name} is number {position + 1} in the metadata downloader order, move it to the top so it wins", $"{reportLabel}: {name} is number {position + 1} in the metadata downloader order, move it to the top so it wins");
                }

                var imageFetchers = typeOptions.ImageFetchers ?? Array.Empty<string>();
                if (!imageFetchers.Contains(name, StringComparer.OrdinalIgnoreCase))
                {
                    this.Warning($"{label}: {name} is not ticked under \"Image fetchers\", posters and backdrops will not come from the plugin", $"{reportLabel}: {name} is not ticked under \"Image fetchers\", posters and backdrops will not come from the plugin");
                }

                this.Info($"OK {label}: {name} is a metadata downloader", $"OK {reportLabel}: {name} is a metadata downloader");
            }

            this.pluginLibraryFolders = enabledFolders;

            if (movieLibraries > 0 && enabledLibraries == 0)
            {
                this.Problem($"Libraries: {name} is not a metadata downloader in any movie library, so library scans never use it");
            }
        }
#endif

        private async Task CheckSources(CancellationToken cancellationToken)
        {
            var config = Plugin.Instance.Configuration;

            // What a library scan does with a file named "SSIS-001.mp4": the JAV network goes through the sources on its own.
            var chainWorks = await this.TestSearch("JAV (automatic)", TestJAVID, cancellationToken).ConfigureAwait(false);
            if (!chainWorks)
            {
                this.Problem($"JAV: \"{TestJAVID}\" was not matched by any source, check that Jellyfin can reach the internet");
            }

            var flareSolverr = await HTTP.IsFlareSolverrAvailable(cancellationToken).ConfigureAwait(false);
            var sources = new List<(string site, string skipReason)>
            {
                ("R18Dev", null),
                ("FANZA", string.IsNullOrEmpty(config.DMMApiID) || string.IsNullOrEmpty(config.DMMAffiliateID) ? "API ID / affiliate ID not set" : null),
                ("JAVDatabase", null),
                ("JAVLibrary", string.IsNullOrEmpty(config.FlareSolverrURL) ? "FlareSolverr URL not set (optional)"
                    : !flareSolverr ? $"FlareSolverr does not answer at {config.FlareSolverrURL}" : null),
                ("DMMImages", null),
            };

            foreach (var (site, skipReason) in sources)
            {
                cancellationToken.ThrowIfCancellationRequested();

                if (skipReason != null)
                {
                    this.Info($"SKIP {site}: {skipReason}");
                    continue;
                }

                // One source down is not a problem as long as the automatic search above works.
                var label = site == "JAVLibrary" ? "JAVLibrary (needs FlareSolverr)" : site;
                await this.TestSearch(label, $"{site} {TestJAVID}", cancellationToken).ConfigureAwait(false);
            }
        }

        /// <summary>Search, fetch the metadata of the best result and its images, the way Jellyfin does during a scan.</summary>
        private async Task<bool> TestSearch(string label, string searchName, CancellationToken cancellationToken)
        {
            var name = Plugin.Instance.Name;
            var timer = Stopwatch.StartNew();

            try
            {
                var provider = new MovieProvider();
                var results = (await provider.GetSearchResults(new MovieInfo { Name = searchName }, cancellationToken).ConfigureAwait(false)).ToList();
                if (!results.Any() || !results.First().ProviderIds.TryGetValue(name, out var id))
                {
                    this.Warning($"FAIL {label}: no search result for \"{searchName}\" ({timer.ElapsedMilliseconds} ms)");
                    return false;
                }

                var info = new MovieInfo { Name = searchName };
                info.ProviderIds[name] = id;
                var metadata = await provider.GetMetadata(info, cancellationToken).ConfigureAwait(false);
                if (!metadata.HasMetadata)
                {
                    this.Warning($"FAIL {label}: found {id} but could not read its metadata ({timer.ElapsedMilliseconds} ms)");
                    return false;
                }

                var movie = new Movie();
                movie.ProviderIds[name] = id;
#if __EMBY__
                var images = (await new MovieImageProvider().GetImages(movie, new LibraryOptions(), cancellationToken).ConfigureAwait(false)).ToList();
#else
                var images = (await new MovieImageProvider().GetImages(movie, cancellationToken).ConfigureAwait(false)).ToList();
#endif

                var item = metadata.Item;
                var details = $"{id} \"{item.Name}\", {CountOf(metadata.People)} actors, {CountOf(item.Genres)} genres, "
                    + $"{images.Count(o => o.Type == ImageType.Primary)} posters, {images.Count(o => o.Type == ImageType.Backdrop)} backdrops ({timer.ElapsedMilliseconds} ms)";

                if (!JAVID.IsSame(TestJAVID, item.OriginalTitle) && !JAVID.IsSame(TestJAVID, item.Name) && !JAVID.IsSame(TestJAVID, results.First().Name))
                {
                    this.Warning($"FAIL {label}: matched a different title, {details}");
                    return false;
                }

                if (!images.Any(o => o.Type == ImageType.Primary))
                {
                    this.Warning($"FAIL {label}: no poster, {details}");
                    return false;
                }

                this.Info($"OK {label}: {details}");
                return true;
            }
            catch (Exception e) when (!(e is OperationCanceledException) || !cancellationToken.IsCancellationRequested)
            {
                this.Warning($"FAIL {label}: {e.Message} ({timer.ElapsedMilliseconds} ms)");
                return false;
            }
        }

        /// <summary>
        /// Dry run on the newest movies the plugin has not matched yet, only in the libraries that use the plugin
        /// (other movies would never be sent to it): nothing in the library is changed.
        /// </summary>
        private async Task CheckLibraryFiles(CancellationToken cancellationToken)
        {
            var name = Plugin.Instance.Name;
            var folders = this.pluginLibraryFolders;
            if (folders != null && !folders.Any())
            {
                this.Info($"Library: no library uses {name} yet, so no file is tried");
                return;
            }

            var movies = this.libraryManager.GetItemList(new InternalItemsQuery()).OfType<Movie>()
                .Where(o => folders == null || IsInside(o.Path, folders))
                .ToList();
            if (!movies.Any())
            {
                this.Info($"Library: no movies yet in the libraries that use {name}");
                return;
            }

            var matched = movies.Count(o => o.ProviderIds.ContainsKey(name));
            this.Info($"Library: {matched} of {movies.Count} movies in the libraries that use {name} are matched by it");

            var unmatched = movies.Where(o => !o.ProviderIds.ContainsKey(name)).OrderByDescending(o => o.DateCreated).Take(LibrarySampleSize).ToList();
            if (unmatched.Any())
            {
                this.Info($"Library: trying the {unmatched.Count} newest unmatched movies (dry run, nothing is saved, file names are only in the Jellyfin log)");
            }

            var provider = new MovieProvider();
            var wouldMatch = 0;
            foreach (var movie in unmatched)
            {
                cancellationToken.ThrowIfCancellationRequested();

                try
                {
#if __EMBY__
                    var searchInfo = new MovieInfo { Name = movie.Name };
#else
                    var searchInfo = new MovieInfo { Name = movie.Name, Path = movie.Path };
#endif
                    var results = (await provider.GetSearchResults(searchInfo, cancellationToken).ConfigureAwait(false)).ToList();
                    if (results.Any())
                    {
                        var best = results.First();
                        best.ProviderIds.TryGetValue(name, out var id);
                        wouldMatch++;
                        this.Info($"OK \"{movie.Name}\": would match {id} \"{best.Name}\", refresh its metadata to apply", null);
                    }
                    else
                    {
                        this.Warning($"NO MATCH \"{movie.Name}\" ({movie.Path}): rename the file to its JAV ID (ABC-123) or its site and title", null);
                    }
                }
                catch (Exception e) when (!(e is OperationCanceledException) || !cancellationToken.IsCancellationRequested)
                {
                    this.Warning($"FAIL \"{movie.Name}\": {e.Message}", null);
                }
            }

            if (!unmatched.Any())
            {
                return;
            }

            var summary = $"Library: {wouldMatch} of the {unmatched.Count} newest unmatched movies would match, file names are in the Jellyfin log ([SelfTest] lines)";
            if (wouldMatch == unmatched.Count)
            {
                this.Info("OK " + summary);
            }
            else
            {
                this.Warning(summary);
            }
        }

        private class Report
        {
            public DateTime Time { get; set; }

            public bool Passed { get; set; }

            public List<ReportLine> Lines { get; set; }
        }

        private class ReportLine
        {
            /// <summary>info, warning or error.</summary>
            public string Level { get; set; }

            public string Text { get; set; }
        }
    }
}
