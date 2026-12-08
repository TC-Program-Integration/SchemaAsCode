using SchemaAsCode.AppCode.Contract;
using System;
using System.IO;
using System.Linq;

namespace SchemaAsCode.AppCode
{
    /// <summary>Warns when the schema files changed after dist/schema.json was written</summary>
    public static class Stale
    {
        /// <summary>" - schema/ changed since: run pnpm build" or an empty text</summary>
        public static string Warning(string repoFolder, SchemaFile file)
        {
            if (string.IsNullOrEmpty(repoFolder) || file == null || file.WrittenAt == default(DateTime)) return string.Empty;
            var newest = Newest(Path.Combine(repoFolder, "schema"), "*.ts")
                .Concat(Newest(Path.Combine(repoFolder, "src", "schema-dsl"), "*.ts"))
                .Concat(File.Exists(Path.Combine(repoFolder, "flows", "solution.json")) ? new[] { File.GetLastWriteTime(Path.Combine(repoFolder, "flows", "solution.json")) } : new DateTime[0])
                .DefaultIfEmpty(DateTime.MinValue)
                .Max();
            return newest > file.WrittenAt ? "  -  the schema changed after this file was written: run pnpm build, then Reload" : string.Empty;
        }

        private static DateTime[] Newest(string folder, string pattern) =>
            Directory.Exists(folder) ? Directory.GetFiles(folder, pattern, SearchOption.AllDirectories).Select(File.GetLastWriteTime).ToArray() : new DateTime[0];
    }
}
