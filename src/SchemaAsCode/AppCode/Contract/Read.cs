using Newtonsoft.Json.Linq;
using SchemaAsCode.AppCode.Model;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace SchemaAsCode.AppCode.Contract
{
    /// <summary>Reads the parts of dist/schema.json into the model</summary>
    internal static class Read
    {
        public static Labels Labels(JToken token)
        {
            var labels = new Labels();
            if (!(token is JObject obj)) return labels;
            foreach (var property in obj.Properties())
                if (int.TryParse(property.Name, NumberStyles.Integer, CultureInfo.InvariantCulture, out var lcid) && property.Value.Type == JTokenType.String)
                    labels[lcid] = (string)property.Value;
            return labels;
        }

        public static OptionDef Option(JObject o) => new OptionDef
        {
            Value = (int)o["value"],
            Label = Labels(o["label"]),
            Description = Labels(o["description"])
        };

        public static ChoiceDef Choice(JObject o) => new ChoiceDef
        {
            SchemaName = SchemaFile.Text(o["schemaName"]),
            LogicalName = SchemaFile.Text(o["logicalName"]),
            Display = Labels(o["display"]),
            Description = Labels(o["description"]),
            Options = SchemaFile.Items(o["options"]).Select(Option).ToList()
        };

        public static ColumnDef Column(JObject o)
        {
            if (o == null) return null;
            var choice = o["choice"] as JObject;
            return new ColumnDef
            {
                SchemaName = SchemaFile.Text(o["schemaName"]),
                LogicalName = SchemaFile.Text(o["logicalName"]),
                Type = SchemaFile.Text(o["type"]),
                Display = Labels(o["display"]),
                Description = Labels(o["description"]),
                Required = SchemaFile.Text(o["required"]) ?? "none",
                Audit = (bool?)o["audit"] ?? true,
                Searchable = (bool?)o["searchable"] ?? true,
                Previously = SchemaFile.Text(o["previously"]),
                MaxLength = (int?)o["maxLength"],
                Format = SchemaFile.Text(o["type"]) == "date" ? null : SchemaFile.Text(o["format"]),
                Autonumber = SchemaFile.Text(o["autonumber"]),
                Min = (double?)o["min"],
                Max = (double?)o["max"],
                Precision = (int?)o["precision"],
                Yes = o["yes"] == null ? null : Labels(o["yes"]),
                No = o["no"] == null ? null : Labels(o["no"]),
                DefaultBool = o["default"]?.Type == JTokenType.Boolean ? (bool?)o["default"] : null,
                DefaultValue = o["default"]?.Type == JTokenType.Integer ? (int?)o["default"] : null,
                Behavior = SchemaFile.Text(o["behavior"]),
                DateFormat = SchemaFile.Text(o["type"]) == "date" ? SchemaFile.Text(o["format"]) : null,
                MaxSizeKb = (int?)o["maxSizeKb"],
                PrimaryImage = (bool?)o["primaryImage"],
                GlobalChoice = SchemaFile.Text(choice?["global"]),
                LocalOptions = choice?["local"] is JObject local ? SchemaFile.Items(local["options"]).Select(Option).ToList() : null
            };
        }

        public static TableDef Table(JObject o)
        {
            var status = o["status"] as JObject;
            return new TableDef
            {
                SchemaName = SchemaFile.Text(o["schemaName"]),
                LogicalName = SchemaFile.Text(o["logicalName"]),
                EntitySetName = SchemaFile.Text(o["entitySetName"]),
                PrimaryId = SchemaFile.Text(o["primaryId"]),
                Display = Labels(o["display"]),
                Plural = Labels(o["plural"]),
                Description = Labels(o["description"]),
                Ownership = SchemaFile.Text(o["ownership"]),
                Audit = (bool?)o["audit"] ?? true,
                Notes = (bool?)o["notes"] ?? false,
                Activities = (bool?)o["activities"] ?? false,
                QuickCreate = (bool?)o["quickCreate"] ?? true,
                ChangeTracking = (bool?)o["changeTracking"] ?? false,
                DuplicateDetection = (bool?)o["duplicateDetection"] ?? false,
                Previously = SchemaFile.Text(o["previously"]),
                Primary = Column(o["primary"] as JObject),
                Columns = SchemaFile.Items(o["columns"]).Select(Column).ToList(),
                Status = status == null ? null : new StatusDef
                {
                    Active = SchemaFile.Items(status["active"]).Select(Option).ToList(),
                    Inactive = SchemaFile.Items(status["inactive"]).Select(Option).ToList(),
                    StateLabels = (status["stateLabels"] as JObject)?.Properties()
                        .Where(p => p.Value.Type == JTokenType.Object)
                        .ToDictionary(p => int.Parse(p.Name, CultureInfo.InvariantCulture), p => Labels(p.Value)) ?? new Dictionary<int, Labels>()
                },
                Keys = SchemaFile.Items(o["keys"]).Select(k => new KeyDef
                {
                    SchemaName = SchemaFile.Text(k["schemaName"]),
                    Display = Labels(k["display"]),
                    Columns = (k["columns"] as JArray)?.Select(c => (string)c).ToList() ?? new List<string>()
                }).ToList()
            };
        }

        public static RelationshipDef Relationship(JObject o)
        {
            var kind = SchemaFile.Text(o["kind"]);
            var lookup = Column(o["lookup"] as JObject);
            if (lookup != null) lookup.Type = kind == "customer" ? "customer" : "lookup";
            var customer = o["relationships"] as JObject;
            return new RelationshipDef
            {
                Kind = kind,
                SchemaName = SchemaFile.Text(o["schemaName"]),
                Referenced = SchemaFile.Text(o["referenced"]),
                Referencing = SchemaFile.Text(o["referencing"]),
                Lookup = lookup,
                Cascade = SchemaFile.Text(o["cascade"]),
                Menu = o["menu"] == null ? null : Labels(o["menu"]),
                AccountRelationship = SchemaFile.Text(customer?["account"]),
                ContactRelationship = SchemaFile.Text(customer?["contact"]),
                Intersect = SchemaFile.Text(o["intersect"]),
                TableA = SchemaFile.Text(o["tableA"]),
                TableB = SchemaFile.Text(o["tableB"]),
                MenuA = o["menuA"] == null ? null : Labels(o["menuA"]),
                MenuB = o["menuB"] == null ? null : Labels(o["menuB"])
            };
        }
    }
}
