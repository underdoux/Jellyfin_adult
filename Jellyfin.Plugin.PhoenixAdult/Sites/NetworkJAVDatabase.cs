using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using HtmlAgilityPack;
using MediaBrowser.Controller.Entities;
using MediaBrowser.Controller.Entities.Movies;
using MediaBrowser.Controller.Providers;
using MediaBrowser.Model.Entities;
using MediaBrowser.Model.Providers;
using PhoenixAdult.Configuration;
using PhoenixAdult.Helpers;
using PhoenixAdult.Helpers.Utils;

namespace PhoenixAdult.Sites
{
    /// <summary>
    /// javdatabase.com: English JAV metadata, no Cloudflare. The scene ID is the movie slug, e.g. "ssis-001".
    /// </summary>
    public class NetworkJAVDatabase : IProviderBase
    {
        public async Task<List<RemoteSearchResult>> Search(int[] siteNum, string searchTitle, DateTime? searchDate, CancellationToken cancellationToken)
        {
            var result = new List<RemoteSearchResult>();
            if (siteNum == null || string.IsNullOrEmpty(searchTitle))
            {
                return result;
            }

            var javID = JAVID.FromSearchTitle(searchTitle);
            if (string.IsNullOrEmpty(javID))
            {
                return result;
            }

            // Movie pages live at /movies/<jav id>/, so try that first and fall back to the site search.
            var directResults = await Helper.GetSearchResultsFromUpdate(this, siteNum, new[] { javID.ToLowerInvariant() }, searchDate, cancellationToken).ConfigureAwait(false);
            foreach (var res in directResults)
            {
                res.IndexNumber = 100 - LevenshteinDistance.Calculate(javID, res.Name.Split(' ').First(), StringComparison.OrdinalIgnoreCase);
                result.Add(res);
            }

            if (result.Any(o => o.IndexNumber == 100))
            {
                return result;
            }

            var data = await HTML.ElementFromURL(Helper.GetSearchSearchURL(siteNum) + Uri.EscapeDataString(javID), cancellationToken).ConfigureAwait(false);
            foreach (var searchResult in data.SelectNodesSafe("//div[contains(@class, 'card h-100')]"))
            {
                var sceneURL = searchResult.SelectSingleText(".//p[contains(@class, 'display-6')]/a/@href");
                var slug = GetSlug(sceneURL);
                if (string.IsNullOrEmpty(slug) || result.Any(o => o.ProviderIds[Plugin.Instance.Name] == slug))
                {
                    continue;
                }

                var resultID = Clean(searchResult.SelectSingleText(".//p[contains(@class, 'display-6')]/a"));
                var res = new RemoteSearchResult
                {
                    ProviderIds = { { Plugin.Instance.Name, slug } },
                    Name = $"{resultID} {Clean(searchResult.SelectSingleText(".//div[contains(@class, 'mt-auto')]/a"))}",
                    ImageUrl = searchResult.SelectSingleText(".//div[@class='movie-cover-thumb']//img/@src"),
                    IndexNumber = 100 - LevenshteinDistance.Calculate(javID, resultID, StringComparison.OrdinalIgnoreCase),
                };

                result.Add(res);
            }

            return result;
        }

        public async Task<MetadataResult<BaseItem>> Update(int[] siteNum, string[] sceneID, CancellationToken cancellationToken)
        {
            var result = new MetadataResult<BaseItem>()
            {
                Item = new Movie(),
                People = new List<PersonInfo>(),
            };

            if (sceneID == null || sceneID.Length == 0)
            {
                return result;
            }

            var sceneURL = GetSceneURL(siteNum, sceneID[0]);
            var sceneData = await HTML.ElementFromURL(sceneURL, cancellationToken).ConfigureAwait(false);

            var javID = GetFieldText(sceneData, "DVD ID");
            if (string.IsNullOrEmpty(javID))
            {
                return result;
            }

            result.Item.ExternalId = sceneURL;
            result.Item.OriginalTitle = javID.ToUpperInvariant();

            var actors = sceneData.SelectNodesSafe("//div[contains(@class, 'idol-thumb')]//img")
                .Select(o => (name: Clean(o.GetAttributeValue("alt", string.Empty)), image: o.GetAttributeValue("src", string.Empty)))
                .Where(o => !string.IsNullOrEmpty(o.name))
                .ToList();

            if (!actors.Any())
            {
                actors = GetFieldLinks(sceneData, "Idol").Select(o => (name: o, image: string.Empty)).ToList();
            }

            result.Item.Name = RemoveTrailingNames(GetFieldText(sceneData, "Title"), actors.Select(o => o.name));

            var date = GetFieldText(sceneData, "Release Date");
            if (DateTime.TryParseExact(date, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var releaseDate))
            {
                result.Item.PremiereDate = releaseDate;
            }

            foreach (var studio in GetFieldLinks(sceneData, "Studio"))
            {
                result.Item.AddStudio(studio);
            }

            foreach (var genre in GetFieldLinks(sceneData, "Genre"))
            {
                result.Item.AddGenre(genre);
            }

            foreach (var (name, image) in actors)
            {
                // javdatabase.com gives names in Western order ("Tsukasa Aoi").
                var actorName = name;
                if (Plugin.Instance.Configuration.JAVActorNamingStyle == JAVActorNamingStyle.JapaneseStyle)
                {
                    actorName = string.Join(" ", actorName.Split().Reverse());
                }

                var actor = new PersonInfo
                {
                    Name = actorName,
                };

                if (!string.IsNullOrEmpty(image) && !image.Contains("unknown", StringComparison.OrdinalIgnoreCase))
                {
                    actor.ImageUrl = image;
                }

                result.AddActor(actor);
            }

            return result;
        }

        public async Task<IEnumerable<RemoteImageInfo>> GetImages(int[] siteNum, string[] sceneID, BaseItem item, CancellationToken cancellationToken)
        {
            var result = new List<RemoteImageInfo>();

            if (sceneID == null || sceneID.Length == 0)
            {
                return result;
            }

            var sceneData = await HTML.ElementFromURL(GetSceneURL(siteNum, sceneID[0]), cancellationToken).ConfigureAwait(false);

            // og:image is the full size DMM cover; the on-page cover is a smaller copy.
            var cover = sceneData.SelectSingleText("//meta[@property='og:image']/@content");
            if (string.IsNullOrEmpty(cover))
            {
                cover = sceneData.SelectSingleText("//img[contains(@src, '/covers/full/')]/@src");
            }

            if (!string.IsNullOrEmpty(cover))
            {
                result.Add(new RemoteImageInfo { Url = cover, Type = ImageType.Primary });
                result.Add(new RemoteImageInfo { Url = cover, Type = ImageType.Backdrop });
            }

            foreach (var image in sceneData.SelectNodesSafe("//div[contains(@class, 'image-gallery-section')]//a[@data-image-src]"))
            {
                var url = image.GetAttributeValue("data-image-src", string.Empty);
                if (!string.IsNullOrEmpty(url))
                {
                    result.Add(new RemoteImageInfo { Url = url, Type = ImageType.Backdrop });
                }
            }

            return result;
        }

        private static string GetSceneURL(int[] siteNum, string slug)
            => $"{Helper.GetSearchBaseURL(siteNum).TrimEnd('/')}/movies/{Uri.EscapeDataString(slug)}/";

        private static string GetSlug(string sceneURL)
        {
            if (string.IsNullOrEmpty(sceneURL) || !sceneURL.Contains("/movies/", StringComparison.OrdinalIgnoreCase))
            {
                return null;
            }

            return sceneURL.TrimEnd('/').Split('/').Last();
        }

        /// <summary>The movie details are paragraphs such as &lt;p class="mb-1"&gt;&lt;b&gt;Release Date: &lt;/b&gt;2021-02-18&lt;/p&gt;.</summary>
        private static HtmlNode GetField(HtmlNode sceneData, string label)
            => sceneData.SelectSingleNode($"//p[contains(@class, 'mb-1')][b[starts-with(normalize-space(.), '{label}')]]");

        private static string GetFieldText(HtmlNode sceneData, string label)
        {
            var field = GetField(sceneData, label);

            return field == null ? null : Clean(field.GetDirectInnerText());
        }

        private static IEnumerable<string> GetFieldLinks(HtmlNode sceneData, string label)
        {
            var field = GetField(sceneData, label);
            if (field == null)
            {
                return Enumerable.Empty<string>();
            }

            return field.SelectNodesSafe(".//a").Select(o => Clean(o.InnerText)).Where(o => !string.IsNullOrEmpty(o)).ToList();
        }

        /// <summary>Titles end with the cast, e.g. "... For 3 Days. Tsukasa Aoi Sayaka Otoshiro": drop those names.</summary>
        private static string RemoveTrailingNames(string title, IEnumerable<string> names)
        {
            if (string.IsNullOrEmpty(title))
            {
                return title;
            }

            var nameList = names.Where(o => !string.IsNullOrEmpty(o)).ToList();
            bool removed;
            do
            {
                removed = false;
                foreach (var name in nameList)
                {
                    if (title.Length > name.Length && title.EndsWith(" " + name, StringComparison.OrdinalIgnoreCase))
                    {
                        title = title.Substring(0, title.Length - name.Length).TrimEnd();
                        removed = true;
                    }
                }
            }
            while (removed);

            return title;
        }

        private static string Clean(string text)
            => string.IsNullOrEmpty(text) ? text : HtmlEntity.DeEntitize(text).Trim();
    }
}
