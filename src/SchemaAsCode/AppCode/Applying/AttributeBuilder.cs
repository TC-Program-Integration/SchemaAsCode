using Microsoft.Xrm.Sdk.Metadata;
using SchemaAsCode.AppCode.Model;
using System;
using System.Linq;

namespace SchemaAsCode.AppCode.Applying
{
    /// <summary>A new column's SDK definition, from the model</summary>
    public static class AttributeBuilder
    {
        public static AttributeMetadata Build(ColumnDef c)
        {
            AttributeMetadata a;
            switch (c.Type)
            {
                case "text":
                    a = new StringAttributeMetadata
                    {
                        MaxLength = c.MaxLength ?? 100,
                        FormatName = Sdk.TextFormat(c.Format),
                        AutoNumberFormat = c.Autonumber
                    };
                    break;
                case "memo":
                    a = new MemoAttributeMetadata { MaxLength = c.MaxLength ?? 2000, Format = StringFormat.TextArea };
                    break;
                case "wholeNumber":
                    a = new IntegerAttributeMetadata
                    {
                        Format = IntegerFormat.None,
                        MinValue = c.Min.HasValue ? (int?)(int)c.Min.Value : null,
                        MaxValue = c.Max.HasValue ? (int?)(int)c.Max.Value : null
                    };
                    break;
                case "bigNumber":
                    a = new BigIntAttributeMetadata();
                    break;
                case "decimal":
                    a = new DecimalAttributeMetadata
                    {
                        Precision = c.Precision,
                        MinValue = c.Min.HasValue ? (decimal?)Convert.ToDecimal(c.Min.Value) : null,
                        MaxValue = c.Max.HasValue ? (decimal?)Convert.ToDecimal(c.Max.Value) : null
                    };
                    break;
                case "money":
                    a = new MoneyAttributeMetadata { Precision = c.Precision, PrecisionSource = 0, MinValue = c.Min, MaxValue = c.Max };
                    break;
                case "float":
                    a = new DoubleAttributeMetadata { Precision = c.Precision, MinValue = c.Min, MaxValue = c.Max };
                    break;
                case "yesNo":
                    a = new BooleanAttributeMetadata
                    {
                        OptionSet = new BooleanOptionSetMetadata(new OptionMetadata(Sdk.Label(c.Yes), 1), new OptionMetadata(Sdk.Label(c.No), 0)),
                        DefaultValue = c.DefaultBool ?? false
                    };
                    break;
                case "date":
                    a = new DateTimeAttributeMetadata
                    {
                        DateTimeBehavior = Sdk.Behavior(c.Behavior),
                        Format = c.DateFormat == "date" ? DateTimeFormat.DateOnly : DateTimeFormat.DateAndTime
                    };
                    break;
                case "choice":
                    a = new PicklistAttributeMetadata { OptionSet = Options(c), DefaultFormValue = c.DefaultValue };
                    break;
                case "multiChoice":
                    a = new MultiSelectPicklistAttributeMetadata { OptionSet = Options(c), DefaultFormValue = c.DefaultValue };
                    break;
                case "file":
                    a = new FileAttributeMetadata { MaxSizeInKB = c.MaxSizeKb };
                    break;
                case "image":
                    a = new ImageAttributeMetadata { MaxSizeInKB = c.MaxSizeKb, IsPrimaryImage = c.PrimaryImage ?? false, CanStoreFullImage = true };
                    break;
                default:
                    throw new NotSupportedException($"Columns of type {c.Type} are created with their relationship.");
            }

            Common(a, c);
            return a;
        }

        /// <summary>A lookup column, created by its relationship</summary>
        public static LookupAttributeMetadata Lookup(ColumnDef c)
        {
            var a = new LookupAttributeMetadata();
            Common(a, c);
            return a;
        }

        private static void Common(AttributeMetadata a, ColumnDef c)
        {
            a.SchemaName = c.SchemaName;
            a.LogicalName = c.LogicalName;
            a.DisplayName = Sdk.Label(c.Display);
            a.Description = Sdk.Label(c.Description);
            a.RequiredLevel = Sdk.Required(c.Required);
            a.IsAuditEnabled = Sdk.Flag(c.Audit);
            // Dataverse decides searchable for files and images: nothing is sent for them
            if (!c.SearchableIsDecided) a.IsValidForAdvancedFind = Sdk.Flag(c.Searchable);
        }

        private static OptionSetMetadata Options(ColumnDef c)
        {
            if (c.GlobalChoice != null) return new OptionSetMetadata { IsGlobal = true, Name = c.GlobalChoice };
            var set = new OptionSetMetadata { IsGlobal = false, OptionSetType = OptionSetType.Picklist };
            foreach (var o in c.LocalOptions ?? Enumerable.Empty<OptionDef>())
                set.Options.Add(new OptionMetadata(Sdk.Label(o.Label), o.Value) { Description = Sdk.Label(o.Description) });
            return set;
        }
    }
}
