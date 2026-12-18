using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace PhoenixAdult.Helpers.Utils
{
    internal static class Database
    {
        private static readonly string DatabasePath = Path.Combine(Plugin.Instance.DataFolderPath, "data");

        private static readonly string[] DatabaseFiles = { "SiteList.json", "Actors.json", "Genres.json" };

        static Database()
        {
            LoadAll();
        }

        public static SiteListStructure SiteList { get; set; }

        public static ActorsStructure Actors { get; set; }

        public static GenresStructure Genres { get; set; }

        public static async Task<bool> Download(string url, string fileName, CancellationToken cancellationToken)
        {
            if (!Directory.Exists(DatabasePath))
            {
                Logger.Info($"Creating database directory \"{DatabasePath}\"");
                Directory.CreateDirectory(DatabasePath);
            }

            var encoding = new UTF8Encoding(false);
            var http = await HTTP.Request(url, cancellationToken).ConfigureAwait(false);
            if (http.IsOK && !string.IsNullOrEmpty(http.Content))
            {
                try
                {
                    JToken.Parse(http.Content);
                }
                catch (JsonException e)
                {
                    Logger.Error($"Database file \"{fileName}\" is not valid JSON, skipped: {e.Message}");

                    return false;
                }

                Logger.Info($"Database file \"{fileName}\" downloaded successfully");
                File.WriteAllText(Path.Combine(DatabasePath, fileName), http.Content, encoding);

                return true;
            }

            return false;
        }

        public static void EnsureLoaded()
        {
            if (SiteList.Sites == null || Actors.ActorsReplace == null || Genres.GenresReplace == null)
            {
                LoadAll();
            }
        }

        public static void LoadAll()
        {
            foreach (var fileName in DatabaseFiles)
            {
                Load(fileName);
            }
        }

        public static bool IsExist(string fileName)
        {
            return File.Exists(Path.Combine(DatabasePath, fileName));
        }

        private static void Load(string fileName)
        {
            var encoding = new UTF8Encoding(false);
            var serializer = new JsonSerializerSettings()
            {
                TypeNameHandling = TypeNameHandling.None,
            };

            var filePath = Path.Combine(DatabasePath, fileName);
            if (File.Exists(filePath))
            {
                try
                {
                    Parse(fileName, File.ReadAllText(filePath, encoding), serializer);

                    return;
                }
                catch (Exception e)
                {
                    Logger.Error($"Database file \"{filePath}\" is corrupted, using bundled copy: {e.Message}");
                }
            }

            try
            {
                var bundled = ReadBundled(fileName);
                if (bundled != null)
                {
                    Parse(fileName, bundled, serializer);
                }
            }
            catch (Exception e)
            {
                Logger.Error($"Bundled database file \"{fileName}\" could not be loaded: {e.Message}");
            }
        }

        private static void Parse(string fileName, string data, JsonSerializerSettings serializer)
        {
            switch (fileName)
            {
                case "SiteList.json":
                    SiteList = JsonConvert.DeserializeObject<SiteListStructure>(data, serializer);
                    break;

                case "Actors.json":
                    Actors = JsonConvert.DeserializeObject<ActorsStructure>(data, serializer);
                    break;

                case "Genres.json":
                    Genres = JsonConvert.DeserializeObject<GenresStructure>(data, serializer);
                    break;

                default:
                    break;
            }
        }

        private static string ReadBundled(string fileName)
        {
            var assembly = typeof(Database).Assembly;
            using (var stream = assembly.GetManifestResourceStream($"{typeof(Plugin).Namespace}.Data.{fileName}"))
            {
                if (stream == null)
                {
                    return null;
                }

                using (var reader = new StreamReader(stream, new UTF8Encoding(false)))
                {
                    return reader.ReadToEnd();
                }
            }
        }

        public struct SiteListStructure
        {
            public Dictionary<int, Dictionary<int, string[]>> Sites { get; set; }

            public Dictionary<int, string> SiteIDList { get; set; }

            public Dictionary<string, string> Abbrieviations { get; set; }
        }

        public struct ActorsStructure
        {
            public Dictionary<string, string[]> ActorsReplace { get; set; }

            public Dictionary<int, string[]> ActorsStudioIndexes { get; set; }

            public Dictionary<int, Dictionary<string, string[]>> ActorsReplaceStudios { get; set; }
        }

        public struct GenresStructure
        {
            public Dictionary<string, string[]> GenresReplace { get; set; }

            public Dictionary<string, string[]> GenresPartialReplace { get; set; }

            public Dictionary<string, string[]> GenresSplit { get; set; }

            public List<string> GenresSkip { get; set; }

            public List<string> GenresPartialSkip { get; set; }
        }
    }
}
