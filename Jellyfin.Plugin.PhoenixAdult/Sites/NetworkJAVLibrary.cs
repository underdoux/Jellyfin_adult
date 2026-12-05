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
using PhoenixAdult.Configuration;
using PhoenixAdult.Helpers;
using PhoenixAdult.Helpers.Utils;

namespace PhoenixAdult.Sites
{
    public class NetworkJAVLibrary : IProviderBase
    {
        public async Task<List<RemoteSearchResult>> Search(int[] siteNum, string searchTitle, DateTime? searchDate, CancellationToken cancellationToken)
        {
            var result = new List<RemoteSearchResult>();

            // JAVLibrary sits behind Cloudflare: without FlareSolverr every request fails.
            if (siteNum == null || string.IsNullOrEmpty(searchTitle) || !await HTTP.IsFlareSolverrAvailable(cancellationToken).ConfigureAwait(false))
            {
                return result;
            }

            string searchJAVID = null;
            var splitedTitle = searchTitle.Split();
            if (splitedTitle.Length > 1 && int.TryParse(splitedTitle[1], out _))
            {
                searchJAVID = $"{splitedTitle[0]}-{splitedTitle[1]}";
            }

            if (!string.IsNullOrEmpty(searchJAVID))
            {
                searchTitle = searchJAVID;
            }

            foreach (var site in Database.SiteList.Sites[siteNum[0]])
            {
                siteNum[1] = site.Key;
                var url = Helper.GetSearchSearchURL(siteNum) + searchTitle;
                var data = await HTML.ElementFromURL(url, cancellationToken).ConfigureAwait(false);

                var searchResults = data.SelectNodesSafe("//div[@class='videos']//div[@class='video']");
                if (searchResults.Any())
                {
                    foreach (var searchResult in searchResults)
                    {
                        var sceneURL = new Uri(Helper.GetSearchBaseURL(siteNum) + $"/en/?v={searchResult.SelectSingleText(".//a/@id")}");
                        string curID = Helper.Encode(sceneURL.PathAndQuery),
                            sceneName = searchResult.SelectSingleText(".//div[@class='title']"),
                            scenePoster = $"{searchResult.SelectSingleText(".//img/@src").Replace("ps.", "pl.", StringComparison.OrdinalIgnoreCase)}",
                            javID = searchResult.SelectSingleText(".//div[@class='id']");

                        if (!string.IsNullOrEmpty(scenePoster) && !scenePoster.StartsWith("http", StringComparison.OrdinalIgnoreCase))
                        {
                            scenePoster = $"https:{scenePoster}";
                        }

                        var res = new RemoteSearchResult
                        {
                            ProviderIds = { { Plugin.Instance.Name, curID } },
                            Name = $"{javID} {sceneName}",
                            ImageUrl = scenePoster,
                        };

                        if (!string.IsNullOrEmpty(searchJAVID))
                        {
                            res.IndexNumber = 100 - LevenshteinDistance.Calculate(searchJAVID, javID, StringComparison.OrdinalIgnoreCase);
                        }

                        result.Add(res);
                    }
                }
                else
                {
                    var sceneHref = data.SelectSingleText("//div[@id='video_title']//a/@href");
                    if (string.IsNullOrEmpty(sceneHref))
                    {
                        continue;
                    }

                    if (sceneHref.StartsWith("//", StringComparison.Ordinal))
                    {
                        sceneHref = $"https:{sceneHref}";
                    }

                    var sceneURL = sceneHref.StartsWith("http", StringComparison.OrdinalIgnoreCase) ? new Uri(sceneHref) : new Uri(Helper.GetSearchBaseURL(siteNum) + sceneHref);
                    var sceneID = new string[] { Helper.Encode(sceneURL.PathAndQuery) };

                    var searchResult = await Helper.GetSearchResultsFromUpdate(this, siteNum, sceneID, searchDate, cancellationToken).ConfigureAwait(false);
                    if (searchResult.Any())
                    {
                        result.AddRange(searchResult);
                    }
                }

                if (result.Any())
                {
                    break;
                }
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

            if (sceneID == null || !await HTTP.IsFlareSolverrAvailable(cancellationToken).ConfigureAwait(false))
            {
                return result;
            }

            var sceneURL = Helper.Decode(sceneID[0]);
            if (!sceneURL.StartsWith("http", StringComparison.OrdinalIgnoreCase))
            {
                sceneURL = Helper.GetSearchBaseURL(siteNum) + sceneURL;
            }

            var sceneData = await HTML.ElementFromURL(sceneURL, cancellationToken).ConfigureAwait(false);

            result.Item.ExternalId = sceneURL;

            var javID = sceneData.SelectSingleText("//div[@id='video_id']//td[@class='text']");
            var title = sceneData.SelectSingleText("//div[@id='video_title']//h3");
            if (!string.IsNullOrEmpty(javID))
            {
                result.Item.OriginalTitle = javID.ToUpperInvariant();
                title = title.Replace(javID, string.Empty, StringComparison.OrdinalIgnoreCase);
            }

            result.Item.Name = title;

            var studio = sceneData.SelectSingleText("//div[@id='video_maker']//td[@class='text']");
            if (!string.IsNullOrEmpty(studio))
            {
                result.Item.AddStudio(studio);
            }

            var date = sceneData.SelectSingleText("//div[@id='video_date']//td[@class='text']");
            if (DateTime.TryParseExact(date, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var sceneDateObj))
            {
                result.Item.PremiereDate = sceneDateObj;
            }

            var genreNode = sceneData.SelectNodesSafe("//div[@id='video_genres']//td[@class='text']//a");
            foreach (var genreLink in genreNode)
            {
                var genreName = genreLink.InnerText;

                result.Item.AddGenre(genreName);
            }

            var actorsNode = sceneData.SelectNodesSafe("//div[@id='video_cast']//td[@class='text']//span[@class='cast']//a");
            foreach (var actorLink in actorsNode)
            {
                var actorName = actorLink.InnerText;

                if (actorName != "----")
                {
                    switch (Plugin.Instance.Configuration.JAVActorNamingStyle)
                    {
                        case JAVActorNamingStyle.WesternStyle:
                            actorName = string.Join(" ", actorName.Split().Reverse());
                            break;
                    }

                    var actor = new PersonInfo
                    {
                        Name = actorName,
                    };

                    result.AddActor(actor);
                }
            }

            return result;
        }

        public async Task<IEnumerable<RemoteImageInfo>> GetImages(int[] siteNum, string[] sceneID, BaseItem item, CancellationToken cancellationToken)
        {
            var result = new List<RemoteImageInfo>();

            if (sceneID == null || !await HTTP.IsFlareSolverrAvailable(cancellationToken).ConfigureAwait(false))
            {
                return result;
            }

            var sceneURL = Helper.Decode(sceneID[0]);
            if (!sceneURL.StartsWith("http", StringComparison.OrdinalIgnoreCase))
            {
                sceneURL = Helper.GetSearchBaseURL(siteNum) + sceneURL;
            }

            var sceneData = await HTML.ElementFromURL(sceneURL, cancellationToken).ConfigureAwait(false);

            var img = sceneData.SelectSingleText("//img[@id='video_jacket_img']/@src");
            if (!string.IsNullOrEmpty(img))
            {
                if (!img.StartsWith("http", StringComparison.OrdinalIgnoreCase))
                {
                    img = $"https:{img}";
                }

                result.Add(new RemoteImageInfo
                {
                    Url = img,
                    Type = ImageType.Primary,
                });
            }

            var sceneImages = sceneData.SelectNodesSafe("//div[@class='previewthumbs']/img");
            foreach (var sceneImage in sceneImages)
            {
                img = sceneImage.GetAttributeValue("src", string.Empty);
                if (string.IsNullOrEmpty(img))
                {
                    continue;
                }

                // DMM thumbnails "xxx-1.jpg" have a full size version "xxxjp-1.jpg": only touch the file name, not the host.
                var fileNameIndex = img.LastIndexOf('/') + 1;
                var dashIndex = img.LastIndexOf('-');
                if (dashIndex >= fileNameIndex)
                {
                    img = img.Substring(0, dashIndex) + "jp" + img.Substring(dashIndex);
                }

                if (!img.StartsWith("http", StringComparison.OrdinalIgnoreCase))
                {
                    img = $"https:{img}";
                }

                result.Add(new RemoteImageInfo
                {
                    Url = img,
                    Type = ImageType.Primary,
                });

                result.Add(new RemoteImageInfo
                {
                    Url = img,
                    Type = ImageType.Backdrop,
                });
            }

            return result;
        }
    }
}
