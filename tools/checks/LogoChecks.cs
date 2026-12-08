using SchemaAsCode;
using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using static SchemaChecks.Checks;

namespace SchemaChecks
{
    /// <summary>The plugin's logos, read from its ExportMetadata: both decode to PNG images of the family sizes</summary>
    internal static class LogoChecks
    {
        public static void Run()
        {
            var metadata = new Dictionary<string, object>();
            foreach (var attribute in typeof(SchemaAsCodePlugin).GetCustomAttributes(false))
            {
                if (attribute.GetType().Name != "ExportMetadataAttribute") continue;
                var name = (string)attribute.GetType().GetProperty("Name").GetValue(attribute, null);
                metadata[name] = attribute.GetType().GetProperty("Value").GetValue(attribute, null);
            }

            SizeCheck(metadata, "SmallImageBase64", 32);
            SizeCheck(metadata, "BigImageBase64", 80);
        }

        private static void SizeCheck(Dictionary<string, object> metadata, string key, int size)
        {
            var text = metadata.ContainsKey(key) ? metadata[key] as string : null;
            if (string.IsNullOrEmpty(text))
            {
                Check(false, key + " is set");
                return;
            }

            try
            {
                var bytes = Convert.FromBase64String(text);
                using (var stream = new MemoryStream(bytes))
                using (var image = Image.FromStream(stream))
                {
                    Check(image.Width == size && image.Height == size, key + " decodes to a " + size + "x" + size + " image (" + image.Width + "x" + image.Height + ")");
                }
            }
            catch (Exception error)
            {
                Check(false, key + " decodes to an image: " + error.Message);
            }
        }
    }
}
