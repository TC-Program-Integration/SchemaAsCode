using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using SchemaAsCode.AppCode.Model;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace SchemaAsCode.AppCode.Contract
{
    /// <summary>
    /// Reads dist/schema.json, the file `pnpm build` writes from the project's schema/ folder.
    /// Format: test/fixtures/schema/*.json of the Power Platform starter. Never throws on content:
    /// every problem is listed and the model holds what could be read
    /// </summary>
    public sealed class SchemaFile
    {
        /// <summary>The format version this tool reads</summary>
        public const int FormatVersion = 1;

        public const string RelativePath = "dist/schema.json";

        public SchemaModel Model { get; } = new SchemaModel();

        /// <summary>Problems that stop a push: the file is from a newer kit, or isn't a schema file</summary>
        public List<string> Problems { get; } = new List<string>();

        public string Path { get; private set; }

        public DateTime WrittenAt { get; private set; }

        /// <summary>The schema of a repository folder (its dist folder works too)</summary>
        public static SchemaFile Load(string repoFolder)
        {
            var folder = repoFolder;
            if (string.Equals(System.IO.Path.GetFileName(folder.TrimEnd('\\', '/')), "dist", StringComparison.OrdinalIgnoreCase))
                folder = System.IO.Path.GetDirectoryName(folder.TrimEnd('\\', '/'));
            var path = System.IO.Path.Combine(folder, "dist", "schema.json");
            if (!File.Exists(path))
                throw new FileNotFoundException($"No {RelativePath} in {folder}. Run pnpm build (or pnpm schema:build) in the repository first.", path);

            var file = Parse(File.ReadAllText(path));
            file.Path = path;
            file.WrittenAt = File.GetLastWriteTime(path);
            return file;
        }

        /// <summary>Reads the text of a dist/schema.json</summary>
        public static SchemaFile Parse(string json)
        {
            var file = new SchemaFile();
            JObject root;
            try
            {
                using (var reader = new JsonTextReader(new StringReader(json)) { DateParseHandling = DateParseHandling.None })
                    root = JToken.ReadFrom(reader) as JObject;
            }
            catch (JsonException error)
            {
                file.Problems.Add($"dist/schema.json isn't valid JSON: {error.Message}");
                return file;
            }

            if (root == null || Text(root["format"]) != "schema-as-code")
            {
                file.Problems.Add("dist/schema.json isn't a Schema as Code file (its \"format\" isn't \"schema-as-code\").");
                return file;
            }

            var version = (int?)root["formatVersion"] ?? 0;
            if (version != FormatVersion)
            {
                file.Problems.Add(version > FormatVersion
                    ? $"dist/schema.json has format version {version}; this tool reads version {FormatVersion}. Update Schema as Code."
                    : $"dist/schema.json has an unknown format version ({version}).");
                return file;
            }

            try
            {
                file.Read(root);
            }
            catch (Exception error) when (error is InvalidCastException || error is FormatException || error is ArgumentException)
            {
                file.Problems.Add($"dist/schema.json couldn't be read: {error.Message}. Run pnpm build again.");
            }

            return file;
        }

        private void Read(JObject root)
        {
            var model = Model;
            model.GeneratedBy = Text(root["generatedBy"]);
            var project = root["project"] as JObject ?? new JObject();
            var publisher = root["publisher"] as JObject ?? new JObject();
            var solution = root["solution"] as JObject ?? new JObject();
            model.Project = new ProjectDef
            {
                Key = Text(project["key"]),
                Id = Guid.TryParse(Text(project["id"]), out var id) ? id : Guid.Empty,
                PublisherUniqueName = Text(publisher["uniqueName"]),
                Prefix = Text(publisher["prefix"]),
                OptionPrefix = (int?)publisher["optionPrefix"] ?? 0,
                SolutionUniqueName = Text(solution["uniqueName"]),
                SolutionDisplay = Contract.Read.Labels(solution["display"]),
                Languages = (root["languages"] as JArray)?.Select(l => (int)l).ToList() ?? new List<int>()
            };
            Require(model.Project.Key, "project.key");
            Require(model.Project.Prefix, "publisher.prefix");
            Require(model.Project.SolutionUniqueName, "solution.uniqueName");
            if (model.Project.Id == Guid.Empty) Problems.Add("dist/schema.json: project.id is missing or isn't a GUID.");

            var existing = root["existing"] as JObject ?? new JObject();
            model.ExistingTables = Items(existing["tables"]).Select(t => new ExistingTableDef
            {
                LogicalName = Text(t["logicalName"]),
                PrimaryId = Text(t["primaryId"]),
                EntitySetName = Text(t["entitySetName"])
            }).ToList();
            model.ExistingChoices = (existing["choices"] as JArray)?.Select(c => (string)c).ToList() ?? new List<string>();
            model.Choices = Items(root["choices"]).Select(Contract.Read.Choice).ToList();
            model.Tables = Items(root["tables"]).Select(Contract.Read.Table).ToList();
            model.Relationships = Items(root["relationships"]).Select(Contract.Read.Relationship).ToList();
        }

        private void Require(string value, string name)
        {
            if (string.IsNullOrWhiteSpace(value)) Problems.Add($"dist/schema.json: {name} is missing.");
        }

        internal static IEnumerable<JObject> Items(JToken token) => (token as JArray)?.OfType<JObject>() ?? Enumerable.Empty<JObject>();

        internal static string Text(JToken token) => token == null || token.Type == JTokenType.Null ? null : (string)token;
    }
}
