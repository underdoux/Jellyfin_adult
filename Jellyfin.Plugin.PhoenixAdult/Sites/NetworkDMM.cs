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
using PhoenixAdult.Helpers;
using PhoenixAdult.Helpers.Utils;

namespace PhoenixAdult.Sites
{
    /// <summary>
    /// FANZA (DMM) official Web API v3. Needs an API ID and an affiliate ID (ending in -990 to -999)
    /// from https://affiliate.dmm.com/api/. Metadata is in Japanese.
    /// </summary>
    public class NetworkDMM : IProviderBase
    {
        private const string ApiURL = "https://api.dmm.com/affiliate/v3/ItemList";

        public async Task<List<RemoteSearchResult>> Search(int[] siteNum, string searchTitle, DateTime? searchDate, CancellationToken cancellationToken)
        {
            var result = new List<RemoteSearchResult>();
            if (siteNum == null || string.IsNullOrEmpty(searchTitle) || !IsConfigured())
            {
                return result;
            }

            var javID = JAVID.FromSearchTitle(searchTitle);
            var items = new List<JToken>();

            var contentID = JAVID.ToContentID(javID);
            if (!string.IsNullOrEmpty(contentID))
            {
                items.AddRange(await GetItems($"cid={Uri.EscapeDataString(contentID)}", cancellationToken).ConfigureAwait(false));
            }

            if (!items.Any())
            {
                items.AddRange(await GetItems($"keyword={Uri.EscapeDataString(javID)}&hits=20", cancellationToken).ConfigureAwait(false));
            }

            foreach (var item in items)
            {
                var itemID = item.GetString("content_id");
                if (string.IsNullOrEmpty(itemID) || result.Any(o => o.ProviderIds[Plugin.Instance.Name] == itemID))
                {
                    continue;
                }

                var res = new RemoteSearchResult
                {
                    ProviderIds = { { Plugin.Instance.Name, itemID } },
                    Name = $"{ToDisplayID(itemID)} {item.GetString("title")}",
                    ImageUrl = item.GetString("imageURL.large") ?? item.GetString("imageURL.list"),
                    IndexNumber = JAVID.IsSame(javID, itemID) ? 100 : 100 - LevenshteinDistance.Calculate(contentID ?? javID, itemID, StringComparison.OrdinalIgnoreCase),
                };

                if (TryGetDate(item, out var releaseDate))
                {
                    res.PremiereDate = releaseDate;
                }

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

            var item = await GetItem(sceneID[0], cancellationToken).ConfigureAwait(false);
            if (item == null)
            {
                return result;
            }

            result.Item.ExternalId = item.GetString("URL");
            result.Item.OriginalTitle = ToDisplayID(item.GetString("content_id"));
            result.Item.Name = item.GetString("title");

            if (TryGetDate(item, out var releaseDate))
            {
                result.Item.PremiereDate = releaseDate;
            }

            foreach (var maker in item.GetArray("iteminfo.maker"))
            {
                var studio = maker.GetString("name");
                if (!string.IsNullOrEmpty(studio))
                {
                    result.Item.AddStudio(studio);
                }
            }

            foreach (var genre in item.GetArray("iteminfo.genre"))
            {
                var genreName = genre.GetString("name");
                if (!string.IsNullOrEmpty(genreName))
                {
                    result.Item.AddGenre(genreName);
                }
            }

            foreach (var actress in item.GetArray("iteminfo.actress"))
            {
                var actorName = actress.GetString("name");
                if (!string.IsNullOrEmpty(actorName))
                {
                    result.AddActor(new PersonInfo { Name = actorName });
                }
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

            var data = await GetItem(sceneID[0], cancellationToken).ConfigureAwait(false);
            if (data == null)
            {
                return result;
            }

            var cover = data.GetString("imageURL.large");
            if (!string.IsNullOrEmpty(cover))
            {
                result.Add(new RemoteImageInfo { Url = cover, Type = ImageType.Primary });
                result.Add(new RemoteImageInfo { Url = cover, Type = ImageType.Backdrop });
            }

            var samples = data.GetArray("sampleImageURL.sample_l.image");
            if (!samples.Any())
            {
                samples = data.GetArray("sampleImageURL.sample_s.image");
            }

            foreach (var sample in samples)
            {
                var url = sample.Type == JTokenType.String ? sample.ToString() : null;
                if (!string.IsNullOrEmpty(url))
                {
                    result.Add(new RemoteImageInfo { Url = url, Type = ImageType.Backdrop });
                }
            }

            return result;
        }

        private static bool IsConfigured()
            => !string.IsNullOrEmpty(Plugin.Instance.Configuration.DMMApiID) && !string.IsNullOrEmpty(Plugin.Instance.Configuration.DMMAffiliateID);

        private static async Task<JToken> GetItem(string contentID, CancellationToken cancellationToken)
        {
            if (!IsConfigured())
            {
                return null;
            }

            var items = await GetItems($"cid={Uri.EscapeDataString(contentID)}", cancellationToken).ConfigureAwait(false);

            return items.FirstOrDefault(o => string.Equals(o.GetString("content_id"), contentID, StringComparison.OrdinalIgnoreCase)) ?? items.FirstOrDefault();
        }

        private static async Task<List<JToken>> GetItems(string query, CancellationToken cancellationToken)
        {
            var config = Plugin.Instance.Configuration;
            var url = $"{ApiURL}?api_id={Uri.EscapeDataString(config.DMMApiID)}&affiliate_id={Uri.EscapeDataString(config.DMMAffiliateID)}&site=FANZA&service=digital&output=json&{query}";

            var http = await HTTP.Request(url, cancellationToken).ConfigureAwait(false);
            if (string.IsNullOrEmpty(http.Content))
            {
                return new List<JToken>();
            }

            JToken json;
            try
            {
                json = JToken.Parse(http.Content);
            }
            catch (Newtonsoft.Json.JsonException e)
            {
                Logger.Error($"FANZA API returned invalid JSON: {e.Message}");
                return new List<JToken>();
            }

            if (!http.IsOK || json.GetString("result.status") != "200")
            {
                Logger.Error($"FANZA API error: {json.GetString("result.message")} {json.GetString("result.errors")}");
                return new List<JToken>();
            }

            return json.GetArray("result.items").ToList();
        }

        private static bool TryGetDate(JToken item, out DateTime date)
        {
            var value = item.GetString("date");
            if (!string.IsNullOrEmpty(value) && value.Length >= 10)
            {
                return DateTime.TryParseExact(value.Substring(0, 10), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out date);
            }

            date = default;
            return false;
        }

        private static string ToDisplayID(string contentID)
        {
            if (string.IsNullOrEmpty(contentID))
            {
                return null;
            }

            var match = System.Text.RegularExpressions.Regex.Match(contentID.ToLowerInvariant(), @"([a-z]+)0*(\d{3,})[a-z]?$");

            return match.Success ? $"{match.Groups[1].Value.ToUpperInvariant()}-{match.Groups[2].Value}" : contentID.ToUpperInvariant();
        }
    }
}
