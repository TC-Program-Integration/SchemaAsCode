using Microsoft.Xrm.Sdk.Metadata;
using SchemaAsCode.AppCode.Model;
using System.Linq;

namespace SchemaAsCode.AppCode.Reading
{
    /// <summary>The type-specific properties of a column read from the environment</summary>
    internal static class ColumnDetails
    {
        public static void Fill(ColumnDef column, AttributeMetadata a)
        {
            switch (a)
            {
                case StringAttributeMetadata s:
                    column.MaxLength = s.MaxLength;
                    column.Format = TextFormat(s.FormatName?.Value);
                    column.Autonumber = string.IsNullOrEmpty(s.AutoNumberFormat) ? null : s.AutoNumberFormat;
                    break;
                case MemoAttributeMetadata m:
                    column.MaxLength = m.MaxLength;
                    break;
                case IntegerAttributeMetadata i:
                    column.Min = i.MinValue;
                    column.Max = i.MaxValue;
                    break;
                case DecimalAttributeMetadata d:
                    column.Min = d.MinValue.HasValue ? (double?)(double)d.MinValue.Value : null;
                    column.Max = d.MaxValue.HasValue ? (double?)(double)d.MaxValue.Value : null;
                    column.Precision = d.Precision;
                    break;
                case MoneyAttributeMetadata money:
                    column.Min = money.MinValue;
                    column.Max = money.MaxValue;
                    column.Precision = money.Precision;
                    break;
                case DoubleAttributeMetadata f:
                    column.Min = f.MinValue;
                    column.Max = f.MaxValue;
                    column.Precision = f.Precision;
                    break;
                case BooleanAttributeMetadata b:
                    column.Yes = MetadataMapper.Labels(b.OptionSet?.TrueOption?.Label);
                    column.No = MetadataMapper.Labels(b.OptionSet?.FalseOption?.Label);
                    column.DefaultBool = b.DefaultValue;
                    break;
                case DateTimeAttributeMetadata t:
                    column.Behavior = Behavior(t.DateTimeBehavior?.Value);
                    column.DateFormat = t.Format == DateTimeFormat.DateOnly ? "date" : "dateTime";
                    column.CanChangeDateBehavior = t.CanChangeDateTimeBehavior?.Value ?? false;
                    break;
                case PicklistAttributeMetadata p:
                    Choice(column, p.OptionSet);
                    column.DefaultValue = p.DefaultFormValue == -1 ? null : p.DefaultFormValue;
                    break;
                case MultiSelectPicklistAttributeMetadata mp:
                    Choice(column, mp.OptionSet);
                    column.DefaultValue = mp.DefaultFormValue == -1 ? null : mp.DefaultFormValue;
                    break;
                case LookupAttributeMetadata l:
                    column.Targets = (l.Targets ?? new string[0]).ToList();
                    break;
                case FileAttributeMetadata file:
                    column.MaxSizeKb = file.MaxSizeInKB;
                    break;
                case ImageAttributeMetadata image:
                    column.MaxSizeKb = image.MaxSizeInKB;
                    column.PrimaryImage = image.IsPrimaryImage;
                    break;
            }
        }

        private static void Choice(ColumnDef column, OptionSetMetadata set)
        {
            if (set == null) return;
            if (set.IsGlobal == true) column.GlobalChoice = set.Name?.ToLowerInvariant();
            else column.LocalOptions = MetadataMapper.Options(set).ToList();
        }

        public static string TextFormat(string format)
        {
            switch (format)
            {
                case "Email": return "email";
                case "Url": return "url";
                case "Phone": return "phone";
                case "TextArea": return "textArea";
                default: return "text";
            }
        }

        public static string Behavior(string behavior)
        {
            switch (behavior)
            {
                case "DateOnly": return "dateOnly";
                case "TimeZoneIndependent": return "timeZoneIndependent";
                default: return "userLocal";
            }
        }
    }
}
