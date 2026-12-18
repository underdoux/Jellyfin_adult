using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Threading;
using System.Threading.Tasks;
using FlareSolverrSharp;
using Microsoft.Extensions.Caching.Abstractions;
using Microsoft.Extensions.Caching.InMemory;
using MihaZupan;

namespace PhoenixAdult.Helpers.Utils
{
    internal static class HTTP
    {
        static HTTP()
        {
            if (Plugin.Instance.Configuration.ProxyEnable && !string.IsNullOrEmpty(Plugin.Instance.Configuration.ProxyHost) && Plugin.Instance.Configuration.ProxyPort > 0)
            {
                Logger.Info("Proxy Enabled");
                var proxy = new List<ProxyInfo>();

                if (string.IsNullOrEmpty(Plugin.Instance.Configuration.ProxyLogin) || string.IsNullOrEmpty(Plugin.Instance.Configuration.ProxyPassword))
                {
                    proxy.Add(new ProxyInfo(Plugin.Instance.Configuration.ProxyHost, Plugin.Instance.Configuration.ProxyPort));
                }
                else
                {
                    proxy.Add(new ProxyInfo(
                        Plugin.Instance.Configuration.ProxyHost,
                        Plugin.Instance.Configuration.ProxyPort,
                        Plugin.Instance.Configuration.ProxyLogin,
                        Plugin.Instance.Configuration.ProxyPassword));
                    FlareSolverrProxyUsername = Plugin.Instance.Configuration.ProxyLogin;
                    FlareSolverrProxyPassword = Plugin.Instance.Configuration.ProxyPassword;
                }

                FlareSolverrProxyUrl = $"socks5://{Plugin.Instance.Configuration.ProxyHost}:{Plugin.Instance.Configuration.ProxyPort}";

                Proxy = new HttpToSocks5Proxy(proxy.ToArray());
            }

            HttpHandler = new HttpClientHandler()
            {
                CookieContainer = CookieContainer,
                Proxy = Proxy,
            };

            var noRedirectHandler = new HttpClientHandler()
            {
                AllowAutoRedirect = false,
                Proxy = Proxy,
            };

            if (Plugin.Instance.Configuration.DisableSSLCheck)
            {
                HttpHandler.ServerCertificateCustomValidationCallback += (sender, certificate, chain, errors) => true;
                noRedirectHandler.ServerCertificateCustomValidationCallback += (sender, certificate, chain, errors) => true;
            }

            NoRedirectHttp = new HttpClient(noRedirectHandler)
            {
                Timeout = TimeSpan.FromSeconds(30),
            };

            if (!Plugin.Instance.Configuration.DisableCaching)
            {
                Logger.Debug("Caching Enabled");
                CacheHandler = new InMemoryCacheHandler(HttpHandler, CacheExpirationProvider.CreateSimple(TimeSpan.FromSeconds(60), TimeSpan.FromSeconds(10), TimeSpan.FromSeconds(5)));
            }
            else
            {
                Logger.Debug("Caching Disabled");
            }
        }

        private static CookieContainer CookieContainer { get; } = new CookieContainer();

        private static IWebProxy Proxy { get; set; }

        private static HttpClientHandler HttpHandler { get; set; }

        private static InMemoryCacheHandler CacheHandler { get; set; }

        private static string FlareSolverrProxyUrl { get; set; }

        private static string FlareSolverrProxyUsername { get; set; }

        private static string FlareSolverrProxyPassword { get; set; }

        private static object HttpLock { get; } = new object();

        /// <summary>The FlareSolverr URL <see cref="Http"/> was made with.</summary>
        private static string HttpFlareSolverrURL { get; set; }

        private static HttpClient Http { get; set; }

        private static HttpClient NoRedirectHttp { get; set; }

        private static HttpClient FlareSolverrCheckHttp { get; } = new HttpClient { Timeout = TimeSpan.FromSeconds(5) };

        private static DateTime FlareSolverrCheckedAt { get; set; } = DateTime.MinValue;

        private static string FlareSolverrCheckedURL { get; set; }

        private static bool FlareSolverrAvailable { get; set; }

        public static string GetUserAgent()
            => "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/110.0.0.0 Safari/537.36";

        public static async Task<HTTPResponse> Request(string url, HttpMethod method, HttpContent param, IDictionary<string, string> headers, IDictionary<string, string> cookies, CancellationToken cancellationToken)
        {
            var result = new HTTPResponse()
            {
                IsOK = false,
            };

            url = Uri.EscapeUriString(Uri.UnescapeDataString(url));

            if (method == null)
            {
                method = HttpMethod.Get;
            }

            var request = new HttpRequestMessage(method, new Uri(url));

            Logger.Debug(string.Format(CultureInfo.InvariantCulture, "Requesting {1} \"{0}\"", request.RequestUri.AbsoluteUri, method.Method));

            request.Headers.TryAddWithoutValidation("User-Agent", GetUserAgent());

            if (param != null)
            {
                request.Content = param;
            }

            if (headers != null)
            {
                foreach (var header in headers)
                {
                    request.Headers.TryAddWithoutValidation(header.Key, header.Value);
                }
            }

            if (cookies != null)
            {
                foreach (var cookie in cookies)
                {
                    CookieContainer.Add(request.RequestUri, new Cookie(cookie.Key, cookie.Value));
                }
            }

            if (CacheHandler != null && request.RequestUri.AbsoluteUri == Consts.DatabaseUpdateURL)
            {
                CacheHandler.InvalidateCache(request.RequestUri);
            }

            HttpResponseMessage response = null;
            try
            {
                response = await GetHttp().SendAsync(request, cancellationToken).ConfigureAwait(false);
            }
            catch (Exception e)
            {
                Logger.Error($"Request error: {e.Message}");

                await Analytics.Send(
                    new AnalyticsExeption
                    {
                        Request = url,
                        Exception = e,
                    }, cancellationToken).ConfigureAwait(false);
            }

            if (response != null)
            {
                result.IsOK = response.IsSuccessStatusCode;
#if __EMBY__
                result.Content = await response.Content.ReadAsStringAsync().ConfigureAwait(false);
                result.ContentStream = await response.Content.ReadAsStreamAsync().ConfigureAwait(false);
#else
                result.Content = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
                result.ContentStream = await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
#endif
                result.Headers = response.Headers;
                result.Cookies = CookieContainer.GetCookies(request.RequestUri).Cast<Cookie>();
            }

            return result;
        }

        /// <summary>
        /// Sends a HEAD request that does not follow redirects and is never cached, so a site that redirects missing files
        /// to a placeholder (DMM does) reports them as missing.
        /// </summary>
        public static async Task<bool> ExistsWithoutRedirect(string url, CancellationToken cancellationToken)
        {
            Logger.Debug($"Checking \"{url}\"");

            try
            {
                using (var request = new HttpRequestMessage(HttpMethod.Head, new Uri(url)))
                {
                    request.Headers.TryAddWithoutValidation("User-Agent", GetUserAgent());

                    using (var response = await NoRedirectHttp.SendAsync(request, cancellationToken).ConfigureAwait(false))
                    {
                        return response.IsSuccessStatusCode;
                    }
                }
            }
            catch (HttpRequestException e)
            {
                Logger.Error($"Request error: {e.Message}");
            }
            catch (TaskCanceledException) when (!cancellationToken.IsCancellationRequested)
            {
                Logger.Error($"Request timed out: \"{url}\"");
            }

            return false;
        }

        /// <summary>
        /// True when a FlareSolverr URL is set and something answers there. The answer is kept 5 minutes, so a FlareSolverr that is
        /// not running costs one quick check instead of a failed request with a long error for every file.
        /// </summary>
        public static async Task<bool> IsFlareSolverrAvailable(CancellationToken cancellationToken)
        {
            var url = Plugin.Instance.Configuration.FlareSolverrURL;
            if (string.IsNullOrEmpty(url))
            {
                return false;
            }

            if (url == FlareSolverrCheckedURL && DateTime.UtcNow - FlareSolverrCheckedAt < TimeSpan.FromMinutes(5))
            {
                return FlareSolverrAvailable;
            }

            var available = false;
            try
            {
                // Any answer from the server will do: "/v1" only takes POST, so ask the root.
                using (var response = await FlareSolverrCheckHttp.GetAsync(new Uri(new Uri(url), "/"), cancellationToken).ConfigureAwait(false))
                {
                    available = true;
                }
            }
            catch (UriFormatException)
            {
                Logger.Warning($"FlareSolverr URL \"{url}\" is not a valid URL");
            }
            catch (HttpRequestException)
            {
            }
            catch (TaskCanceledException) when (!cancellationToken.IsCancellationRequested)
            {
            }

            if (!available)
            {
                Logger.Warning($"FlareSolverr does not answer at \"{url}\", sites behind Cloudflare (JAVLibrary) are skipped for 5 minutes");
            }

            FlareSolverrAvailable = available;
            FlareSolverrCheckedAt = DateTime.UtcNow;
            FlareSolverrCheckedURL = url;

            return available;
        }

        public static async Task<HTTPResponse> Request(string url, HttpMethod method, HttpContent param, CancellationToken cancellationToken, IDictionary<string, string> headers = null, IDictionary<string, string> cookies = null)
            => await Request(url, method, param, headers, cookies, cancellationToken).ConfigureAwait(false);

        public static async Task<HTTPResponse> Request(string url, HttpMethod method, CancellationToken cancellationToken, IDictionary<string, string> headers = null, IDictionary<string, string> cookies = null)
            => await Request(url, method, null, headers, cookies, cancellationToken).ConfigureAwait(false);

        public static async Task<HTTPResponse> Request(string url, CancellationToken cancellationToken, IDictionary<string, string> headers = null, IDictionary<string, string> cookies = null)
            => await Request(url, null, null, headers, cookies, cancellationToken).ConfigureAwait(false);

        /// <summary>
        /// The client for site requests, which hands Cloudflare challenges to FlareSolverr. FlareSolverrSharp only takes the URL when it is
        /// made, so a new client is made when the setting changes: a new URL works at once, without a restart.
        /// </summary>
        private static HttpClient GetHttp()
        {
            var url = Plugin.Instance.Configuration.FlareSolverrURL ?? string.Empty;

            lock (HttpLock)
            {
                if (Http == null || url != HttpFlareSolverrURL)
                {
                    ClearanceHandler cloudflareHandler;
                    try
                    {
                        cloudflareHandler = new ClearanceHandler(url);
                    }
                    catch (Exception e)
                    {
                        // A mistyped URL must not stop the sites that need no FlareSolverr.
                        Logger.Warning($"FlareSolverr URL \"{url}\" can not be used: {e.Message}");
                        cloudflareHandler = new ClearanceHandler(string.Empty);
                    }

                    cloudflareHandler.MaxTimeout = (int)TimeSpan.FromSeconds(120).TotalMilliseconds;
                    cloudflareHandler.InnerHandler = (HttpMessageHandler)CacheHandler ?? HttpHandler;

                    if (!string.IsNullOrEmpty(FlareSolverrProxyUrl))
                    {
                        cloudflareHandler.ProxyUrl = FlareSolverrProxyUrl;
                    }

                    if (!string.IsNullOrEmpty(FlareSolverrProxyUsername))
                    {
                        cloudflareHandler.ProxyUsername = FlareSolverrProxyUsername;
                        cloudflareHandler.ProxyPassword = FlareSolverrProxyPassword;
                    }

                    // The old client is left undisposed: requests may still run on it, and disposing it would dispose the shared inner handler.
                    Http = new HttpClient(cloudflareHandler, false)
                    {
                        Timeout = TimeSpan.FromSeconds(120),
                    };
                    HttpFlareSolverrURL = url;
                }

                return Http;
            }
        }

        internal struct HTTPResponse
        {
            public string Content { get; set; }

            public Stream ContentStream { get; set; }

            public bool IsOK { get; set; }

            public IEnumerable<Cookie> Cookies { get; set; }

            public HttpResponseHeaders Headers { get; set; }
        }
    }
}
