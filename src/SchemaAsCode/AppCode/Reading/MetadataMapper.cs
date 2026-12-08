using Microsoft.Xrm.Sdk;
using Microsoft.Xrm.Sdk.Metadata;
using SchemaAsCode.AppCode.Model;
using System.Collections.Generic;
using System.Linq;

namespace SchemaAsCode.AppCode.Reading
{
    /// <summary>Turns SDK metadata into the tool's model. The only place, with MetadataReader, that knows the SDK types</summary>
    public static class MetadataMapper
    {
        public static Labels Labels(Label label)
        {
            var labels = new Labels();
            if (label?.LocalizedLabels == null) return labels;
            foreach (var l in label.LocalizedLabels) labels[l.LanguageCode] = l.Label;
            return labels;
        }

        public static EnvironmentFacts Facts(MetadataBase metadata, bool? isManaged, BooleanManagedProperty customizable, bool? isCustom) => new EnvironmentFacts
        {
            IsManaged = isManaged ?? false,
            IsCustomizable = customizable?.Value ?? true,
            IsCustom = isCustom ?? false,
            MetadataId = metadata.MetadataId ?? default(System.Guid)
        };

        public static TableDef Table(EntityMetadata e)
        {
            var columns = (e.Attributes ?? new AttributeMetadata[0]).Select(Column).ToList();
            var table = new TableDef
            {
                SchemaName = e.SchemaName,
                LogicalName = e.LogicalName,
                EntitySetName = e.EntitySetName,
                PrimaryId = e.PrimaryIdAttribute,
                Display = Labels(e.DisplayName),
                Plural = Labels(e.DisplayCollectionName),
                Description = Labels(e.Description),
                Ownership = e.OwnershipType == OwnershipTypes.OrganizationOwned ? "organization" : "user",
                Audit = e.IsAuditEnabled?.Value ?? false,
                Notes = e.HasNotes ?? false,
                Activities = e.HasActivities ?? false,
                QuickCreate = e.IsQuickCreateEnabled ?? false,
                ChangeTracking = e.ChangeTrackingEnabled ?? false,
                DuplicateDetection = e.IsDuplicateDetectionEnabled?.Value ?? false,
                ObjectTypeCode = e.ObjectTypeCode,
                Primary = columns.FirstOrDefault(c => c.LogicalName == e.PrimaryNameAttribute),
                Columns = columns.Where(c => c.LogicalName != e.PrimaryNameAttribute).ToList(),
                Keys = (e.Keys ?? new EntityKeyMetadata[0]).Select(Key).ToList(),
                Facts = Facts(e, e.IsManaged, e.IsCustomizable, e.IsCustomEntity)
            };
            var status = (e.Attributes ?? new AttributeMetadata[0]).OfType<StatusAttributeMetadata>().FirstOrDefault();
            var state = (e.Attributes ?? new AttributeMetadata[0]).OfType<StateAttributeMetadata>().FirstOrDefault();
            table.Status = new StatusDef();
            foreach (var o in status?.OptionSet?.Options.OfType<StatusOptionMetadata>() ?? Enumerable.Empty<StatusOptionMetadata>())
            {
                var option = Option(o);
                option.State = o.State;
                (o.State == 0 ? table.Status.Active : table.Status.Inactive).Add(option);
            }

            foreach (var o in state?.OptionSet?.Options ?? new OptionMetadataCollection())
                if (o.Value.HasValue) table.Status.StateLabels[o.Value.Value] = Labels(o.Label);
            return table;
        }

        public static OptionDef Option(OptionMetadata o) => new OptionDef
        {
            Value = o.Value ?? 0,
            Label = Labels(o.Label),
            Description = Labels(o.Description)
        };

        public static ChoiceDef Choice(OptionSetMetadata o) => new ChoiceDef
        {
            SchemaName = o.Name,
            LogicalName = o.Name?.ToLowerInvariant(),
            Display = Labels(o.DisplayName),
            Description = Labels(o.Description),
            Options = o.Options.Select(Option).ToList(),
            Facts = Facts(o, o.IsManaged, o.IsCustomizable, o.IsCustomOptionSet)
        };

        public static KeyDef Key(EntityKeyMetadata k) => new KeyDef
        {
            SchemaName = k.SchemaName,
            Display = Labels(k.DisplayName),
            Columns = (k.KeyAttributes ?? new string[0]).ToList(),
            IndexStatus = k.EntityKeyIndexStatus.ToString(),
            Facts = Facts(k, k.IsManaged, k.IsCustomizable, true)
        };

        public static ColumnDef Column(AttributeMetadata a)
        {
            var column = new ColumnDef
            {
                SchemaName = a.SchemaName,
                LogicalName = a.LogicalName,
                Type = TypeOf(a),
                Display = Labels(a.DisplayName),
                Description = Labels(a.Description),
                Required = Required(a.RequiredLevel?.Value),
                Audit = a.IsAuditEnabled?.Value ?? false,
                Searchable = a.IsValidForAdvancedFind?.Value ?? false,
                AttributeOf = a.AttributeOf,
                IsPrimaryId = a.IsPrimaryId ?? false,
                IsPrimaryName = a.IsPrimaryName ?? false,
                IsLogical = a.IsLogical ?? false,
                Facts = Facts(a, a.IsManaged, a.IsCustomizable, a.IsCustomAttribute)
            };
            ColumnDetails.Fill(column, a);
            return column;
        }

        /// <summary>The DSL's name for an attribute type. AttributeTypeName, not AttributeType, which shows images and multi-choice as Virtual</summary>
        public static string TypeOf(AttributeMetadata a)
        {
            switch (a.AttributeTypeName?.Value)
            {
                case "StringType": return "text";
                case "MemoType": return "memo";
                case "IntegerType": return "wholeNumber";
                case "BigIntType": return "bigNumber";
                case "DecimalType": return "decimal";
                case "MoneyType": return "money";
                case "DoubleType": return "float";
                case "BooleanType": return "yesNo";
                case "DateTimeType": return "date";
                case "PicklistType": return "choice";
                case "MultiSelectPicklistType": return "multiChoice";
                case "LookupType": return "lookup";
                case "CustomerType": return "customer";
                case "FileType": return "file";
                case "ImageType": return "image";
                default: return a.AttributeTypeName?.Value ?? a.AttributeType?.ToString() ?? "unknown";
            }
        }

        public static string Required(AttributeRequiredLevel? level)
        {
            switch (level)
            {
                case AttributeRequiredLevel.ApplicationRequired: return "required";
                case AttributeRequiredLevel.Recommended: return "recommended";
                case AttributeRequiredLevel.SystemRequired: return "system";
                default: return "none";
            }
        }

        public static IEnumerable<OptionDef> Options(OptionSetMetadata set) =>
            set?.Options?.Select(Option) ?? Enumerable.Empty<OptionDef>();
    }
}
