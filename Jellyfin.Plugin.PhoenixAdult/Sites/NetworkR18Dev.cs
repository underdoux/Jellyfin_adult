using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using MediaBrowser.Controller.Entities;
using MediaBrowser.Controller.Entities.Movies;
using MediaBrowser.Controller.Providers;
using MediaBrowser.Model.Entities;
using MediaBrowser.Model.Providers;
using Newtonsoft.Json.Linq;
using PhoenixAdult.Configuration;
using PhoenixAdult.Helpers;
using PhoenixAdult.Helpers.Utils;

namespace PhoenixAdult.Sites
{
    /// <summary>
    /// r18.dev: English JAV metadata mirrored from DMM, served as JSON without Cloudflare.
    /// </summary>
    public class NetworkR18Dev : IProviderBase
    {
        private const string ActressImageBaseURL = "https://pics.dmm.co.jp/mono/actjpgs/";

        public async Task<List<RemoteSearchResult>> Search(int[] siteNum, string searchTitle, DateTime? searchDate, CancellationToken cancellationToken)
        {
            var result = new List<RemoteSearchResult>();
            if (siteNum == null || string.IsNullOrEmpty(searchTitle))
            {
                return result;
            }

            var javID = JAVID.FromSearchTitle(searchTitle);
            var lookup = await GetJson($"{BaseURL(siteNum)}/videos/vod/movies/detail/-/dvd_id={Uri.EscapeDataString(javID)}/json", cancellationToken).ConfigureAwait(false);

            var contentID = lookup.GetString("content_id");
            if (string.IsNullOrEmpty(contentID))
            {
                contentID = JAVID.ToContentID(javID);
            }

            if (string.IsNullOrEmpty(contentID))
            {
                return result;
            }

            var data = await GetMovie(siteNum, contentID, cancellationToken).ConfigureAwait(false);
            if (data == null)
            {
                return result;
            }

            var dvdID = data.GetString("dvd_id") ?? javID;
            var res = new RemoteSearchResult
            {
                ProviderIds = { { Plugin.Instance.Name, contentID } },
                Name = $"{dvdID} {GetTitle(data)}",
                ImageUrl = data.GetString("jacket_full_url") ?? data.GetString("jacket_thumb_url"),
                IndexNumber = 100 - LevenshteinDistance.Calculate(javID, dvdID, StringComparison.OrdinalIgnoreCase),
            };

            if (TryGetDate(data, out var releaseDate))
            {
                res.PremiereDate = releaseDate;
            }

            result.Add(res);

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

            var data = await GetMovie(siteNum, sceneID[0], cancellationToken).ConfigureAwait(false);
            if (data == null)
            {
                return result;
            }

            result.Item.ExternalId = $"{BaseURL(siteNum)}/videos/vod/movies/detail/-/id={Uri.EscapeDataString(sceneID[0])}/";
            result.Item.OriginalTitle = data.GetString("dvd_id")?.ToUpperInvariant();
            result.Item.Name = GetTitle(data);
            result.Item.Overview = data.GetString("comment_en");

            if (TryGetDate(data, out var releaseDate))
            {
                result.Item.PremiereDate = releaseDate;
            }

            var studio = data.GetString("maker_name_en") ?? data.GetString("maker_name_ja");
            if (!string.IsNullOrEmpty(studio))
            {
                result.Item.AddStudio(studio);
            }

            foreach (var category in data.GetArray("categories"))
            {
                var genre = category.GetString("name_en") ?? category.GetString("name_ja");
                if (!string.IsNullOrEmpty(genre))
                {
                    result.Item.AddGenre(genre);
                }
            }

            foreach (var actress in data.GetArray("actresses"))
            {
                var actorName = actress.GetString("name_romaji") ?? actress.GetString("name_kanji");
                if (string.IsNullOrEmpty(actorName))
                {
                    continue;
                }

                // r18.dev gives romaji names in Western order ("Tsukasa Aoi").
                if (Plugin.Instance.Configuration.JAVActorNamingStyle == JAVActorNamingStyle.JapaneseStyle)
                {
                    actorName = string.Join(" ", actorName.Split().Reverse());
                }

                var actor = new PersonInfo
                {
                    Name = actorName,
                };

                var image = actress.GetString("image_url");
                if (!string.IsNullOrEmpty(image))
                {
                    actor.ImageUrl = image.StartsWith("http", StringComparison.OrdinalIgnoreCase) ? image : ActressImageBaseURL + image;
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

            var data = await GetMovie(siteNum, sceneID[0], cancellationToken).ConfigureAwait(false);
            if (data == null)
            {
                return result;
            }

            var cover = data.GetString("jacket_full_url");
            if (!string.IsNullOrEmpty(cover))
            {
                result.Add(new RemoteImageInfo { Url = cover, Type = ImageType.Primary });
                result.Add(new RemoteImageInfo { Url = cover, Type = ImageType.Backdrop });
            }

            foreach (var image in data.GetArray("gallery"))
            {
                var url = image.GetString("image_full") ?? image.GetString("image_thumb");
                if (!string.IsNullOrEmpty(url))
                {
                    result.Add(new RemoteImageInfo { Url = url, Type = ImageType.Backdrop });
                }
            }

            return result;
        }

        private static string BaseURL(int[] siteNum)
            => Helper.GetSearchBaseURL(siteNum).TrimEnd('/');

        private static string GetTitle(JToken data)
            => data.GetString("title_en_uncensored") ?? data.GetString("title_en") ?? data.GetString("title_ja") ?? data.GetString("title");

        private static bool TryGetDate(JToken data, out DateTime date)
        {
            var value = data.GetString("release_date");
            if (!string.IsNullOrEmpty(value) && value.Length >= 10)
            {
                return DateTime.TryParseExact(value.Substring(0, 10), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out date);
            }

            date = default;
            return false;
        }

        private static Task<JToken> GetMovie(int[] siteNum, string contentID, CancellationToken cancellationToken)
            => GetJson($"{BaseURL(siteNum)}/videos/vod/movies/detail/-/combined={Uri.EscapeDataString(contentID)}/json", cancellationToken);

        private static async Task<JToken> GetJson(string url, CancellationToken cancellationToken)
        {
            var http = await HTTP.Request(url, cancellationToken).ConfigureAwait(false);
            if (!http.IsOK || string.IsNullOrEmpty(http.Content))
            {
                return null;
            }

            try
            {
                return JToken.Parse(http.Content);
            }
            catch (Newtonsoft.Json.JsonException e)
            {
                Logger.Error($"r18.dev returned invalid JSON for \"{url}\": {e.Message}");
                return null;
            }
        }
    }
}
