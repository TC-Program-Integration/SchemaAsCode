using System;
using System.Collections.Generic;

namespace SchemaAsCode.AppCode.Model
{
    /// <summary>
    /// Where a definition comes from the environment: whether it can be changed by this tool and
    /// how to address it. Empty for definitions read from dist/schema.json
    /// </summary>
    public sealed class EnvironmentFacts
    {
        public bool IsManaged { get; set; }

        public bool IsCustomizable { get; set; } = true;

        public bool IsCustom { get; set; } = true;

        public Guid MetadataId { get; set; }

        /// <summary>Unique names of the unmanaged solutions it belongs to (Default and Active left out)</summary>
        public List<string> Solutions { get; set; } = new List<string>();
    }

    /// <summary>One option of a choice, or one status reason</summary>
    public sealed class OptionDef
    {
        public int Value { get; set; }

        public Labels Label { get; set; } = Labels.Empty;

        public Labels Description { get; set; } = Labels.Empty;

        /// <summary>For status reasons read from the environment: the state it belongs to</summary>
        public int? State { get; set; }
    }

    /// <summary>A global choice</summary>
    public sealed class ChoiceDef
    {
        public string SchemaName { get; set; }

        public string LogicalName { get; set; }

        public Labels Display { get; set; } = Labels.Empty;

        public Labels Description { get; set; } = Labels.Empty;

        public List<OptionDef> Options { get; set; } = new List<OptionDef>();

        public EnvironmentFacts Facts { get; set; }
    }

    /// <summary>A column of any type. Only the properties of its type are set</summary>
    public sealed class ColumnDef
    {
        public string SchemaName { get; set; }

        public string LogicalName { get; set; }

        /// <summary>text, memo, wholeNumber, bigNumber, decimal, money, float, yesNo, date, choice, multiChoice, file, image, lookup, customer</summary>
        public string Type { get; set; }

        public Labels Display { get; set; } = Labels.Empty;

        public Labels Description { get; set; } = Labels.Empty;

        /// <summary>none, recommended, required</summary>
        public string Required { get; set; } = "none";

        public bool Audit { get; set; } = true;

        public bool Searchable { get; set; } = true;

        public string Previously { get; set; }

        public int? MaxLength { get; set; }

        /// <summary>Text format: text, email, url, phone, textArea</summary>
        public string Format { get; set; }

        public string Autonumber { get; set; }

        public double? Min { get; set; }

        public double? Max { get; set; }

        public int? Precision { get; set; }

        public Labels Yes { get; set; }

        public Labels No { get; set; }

        public bool? DefaultBool { get; set; }

        /// <summary>Date behavior: dateOnly, userLocal, timeZoneIndependent</summary>
        public string Behavior { get; set; }

        /// <summary>Date format: date, dateTime</summary>
        public string DateFormat { get; set; }

        public bool CanChangeDateBehavior { get; set; }

        public int? MaxSizeKb { get; set; }

        public bool? PrimaryImage { get; set; }

        /// <summary>Logical name of the global choice, for choice columns that use one</summary>
        public string GlobalChoice { get; set; }

        /// <summary>The options of a local choice</summary>
        public List<OptionDef> LocalOptions { get; set; }

        public int? DefaultValue { get; set; }

        /// <summary>For lookups read from the environment: the tables it points to</summary>
        public List<string> Targets { get; set; }

        /// <summary>Set for columns Dataverse made for another one (a money column's base, a lookup's name)</summary>
        public string AttributeOf { get; set; }

        public bool IsPrimaryId { get; set; }

        public bool IsPrimaryName { get; set; }

        public bool IsLogical { get; set; }

        public EnvironmentFacts Facts { get; set; }

        public bool IsChoice => Type == "choice" || Type == "multiChoice";

        public bool IsLookup => Type == "lookup" || Type == "customer";

        /// <summary>Dataverse decides searchable for files and images: it reports false and ignores a true</summary>
        public bool SearchableIsDecided => Type == "file" || Type == "image";
    }
}
