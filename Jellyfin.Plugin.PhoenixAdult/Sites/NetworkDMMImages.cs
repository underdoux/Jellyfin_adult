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
using PhoenixAdult.Helpers;
using PhoenixAdult.Helpers.Utils;

namespace PhoenixAdult.Sites
{
    /// <summary>
    /// Last resort for JAV: no metadata, only the cover and screenshots read straight from the DMM image server
    /// (pics.dmm.co.jp, reachable outside Japan), found by building the DMM content ID from the JAV ID.
    /// Scene ID: content ID, "mono" or "digital", JAV ID.
    /// </summary>
    public class NetworkDMMImages : IProviderBase
    {
        private const int MaxScreenshots = 20;

        public async Task<List<RemoteSearchResult>> Search(int[] siteNum, string searchTitle, DateTime? searchDate, CancellationToken cancellationToken)
        {
            var result = new List<RemoteSearchResult>();
            if (siteNum == null || string.IsNullOrEmpty(searchTitle))
            {
                return result;
            }

            var javID = JAVID.FromSearchTitle(searchTitle);
            foreach (var (contentID, coverURL) in JAVID.DMMCoverCandidates(javID))
            {
                if (!await HTTP.ExistsWithoutRedirect(coverURL, cancellationToken).ConfigureAwait(false))
                {
                    continue;
                }

                var kind = IsMono(coverURL) ? "mono" : "digital";
                result.Add(new RemoteSearchResult
                {
                    ProviderIds = { { Plugin.Instance.Name, $"{contentID}#{kind}#{javID}" } },
                    Name = javID,
                    ImageUrl = coverURL,
                    IndexNumber = 100,
                });

                break;
            }

            return result;
        }

        public Task<MetadataResult<BaseItem>> Update(int[] siteNum, string[] sceneID, CancellationToken cancellationToken)
        {
            var result = new MetadataResult<BaseItem>()
            {
                Item = new Movie(),
                People = new List<PersonInfo>(),
            };

            if (sceneID == null || sceneID.Length < 3)
            {
                return Task.FromResult(result);
            }

            var (contentID, mono, javID) = (sceneID[0], sceneID[1] == "mono", sceneID[2]);

            result.Item.Name = javID;
            result.Item.OriginalTitle = javID;
            result.Item.ExternalId = mono
                ? $"https://www.dmm.co.jp/mono/dvd/-/detail/=/cid={contentID}/"
                : $"https://www.dmm.co.jp/digital/videoa/-/detail/=/cid={contentID}/";

            return Task.FromResult(result);
        }

        public async Task<IEnumerable<RemoteImageInfo>> GetImages(int[] siteNum, string[] sceneID, BaseItem item, CancellationToken cancellationToken)
        {
            var result = new List<RemoteImageInfo>();

            if (sceneID == null || sceneID.Length < 2)
            {
                return result;
            }

            var contentID = sceneID[0];
            var cover = sceneID[1] == "mono"
                ? $"https://pics.dmm.co.jp/mono/movie/adult/{contentID}/{contentID}pl.jpg"
                : JAVID.DMMDigitalImageURL(contentID, "pl");

            result.Add(new RemoteImageInfo { Url = cover, Type = ImageType.Primary });
            result.Add(new RemoteImageInfo { Url = cover, Type = ImageType.Backdrop });

            // The screenshots are not always under the ID the cover was found with (e.g. "1dandy00500" has them, "1dandy500" not),
            // so take the first ID that has a first screenshot.
            var screenshotIDs = new List<string> { contentID };
            if (sceneID.Length > 2)
            {
                screenshotIDs.AddRange(JAVID.DMMCoverCandidates(sceneID[2]).Select(o => o.contentID));
            }

            foreach (var id in screenshotIDs.Distinct())
            {
                if (!await HTTP.ExistsWithoutRedirect(GetScreenshotURL(id, 1), cancellationToken).ConfigureAwait(false))
                {
                    continue;
                }

                result.Add(new RemoteImageInfo { Url = GetScreenshotURL(id, 1), Type = ImageType.Backdrop });

                // Screenshots are numbered from 1 without gaps; the first missing one ends the list.
                for (var i = 2; i <= MaxScreenshots; i++)
                {
                    var url = GetScreenshotURL(id, i);
                    if (!await HTTP.ExistsWithoutRedirect(url, cancellationToken).ConfigureAwait(false))
                    {
                        break;
                    }

                    result.Add(new RemoteImageInfo { Url = url, Type = ImageType.Backdrop });
                }

                break;
            }

            return result;
        }

        private static string GetScreenshotURL(string contentID, int number)
            => JAVID.DMMDigitalImageURL(contentID, "jp-" + number.ToString(CultureInfo.InvariantCulture));

        private static bool IsMono(string coverURL)
            => coverURL.Contains("/mono/", StringComparison.OrdinalIgnoreCase);
    }
}
