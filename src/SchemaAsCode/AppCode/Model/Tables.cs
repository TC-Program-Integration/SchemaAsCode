using System;
using System.Collections.Generic;

namespace SchemaAsCode.AppCode.Model
{
    /// <summary>An alternate key</summary>
    public sealed class KeyDef
    {
        public string SchemaName { get; set; }

        public string LogicalName => SchemaName?.ToLowerInvariant();

        public Labels Display { get; set; } = Labels.Empty;

        /// <summary>Logical names of its columns</summary>
        public List<string> Columns { get; set; } = new List<string>();

        /// <summary>For keys read from the environment: Pending, InProgress, Active or Failed</summary>
        public string IndexStatus { get; set; }

        public EnvironmentFacts Facts { get; set; }
    }

    /// <summary>A table's status reasons by state, and the labels of its two states</summary>
    public sealed class StatusDef
    {
        public List<OptionDef> Active { get; set; } = new List<OptionDef>();

        public List<OptionDef> Inactive { get; set; } = new List<OptionDef>();

        /// <summary>Labels of state 0 (Active) and 1 (Inactive), when the schema renames them</summary>
        public Dictionary<int, Labels> StateLabels { get; set; } = new Dictionary<int, Labels>();
    }

    /// <summary>A table</summary>
    public sealed class TableDef
    {
        public string SchemaName { get; set; }

        public string LogicalName { get; set; }

        public string EntitySetName { get; set; }

        public string PrimaryId { get; set; }

        public Labels Display { get; set; } = Labels.Empty;

        public Labels Plural { get; set; } = Labels.Empty;

        public Labels Description { get; set; } = Labels.Empty;

        /// <summary>user or organization</summary>
        public string Ownership { get; set; }

        public bool Audit { get; set; } = true;

        public bool Notes { get; set; }

        public bool Activities { get; set; }

        public bool QuickCreate { get; set; } = true;

        public bool ChangeTracking { get; set; }

        public bool DuplicateDetection { get; set; }

        public string Previously { get; set; }

        public ColumnDef Primary { get; set; }

        /// <summary>Every other column. From the environment this includes the ones Dataverse made</summary>
        public List<ColumnDef> Columns { get; set; } = new List<ColumnDef>();

        public StatusDef Status { get; set; }

        public List<KeyDef> Keys { get; set; } = new List<KeyDef>();

        public int? ObjectTypeCode { get; set; }

        public EnvironmentFacts Facts { get; set; }
    }

    /// <summary>A one-to-many, customer or many-to-many relationship</summary>
    public sealed class RelationshipDef
    {
        /// <summary>oneToMany, customer or manyToMany</summary>
        public string Kind { get; set; }

        public string SchemaName { get; set; }

        /// <summary>One-to-many: the table pointed to</summary>
        public string Referenced { get; set; }

        /// <summary>One-to-many and customer: the table holding the lookup</summary>
        public string Referencing { get; set; }

        /// <summary>One-to-many and customer: the lookup column</summary>
        public ColumnDef Lookup { get; set; }

        /// <summary>removeLink, restrict or parental</summary>
        public string Cascade { get; set; }

        public Labels Menu { get; set; }

        /// <summary>Customer: the two relationship schema names</summary>
        public string AccountRelationship { get; set; }

        public string ContactRelationship { get; set; }

        /// <summary>Many-to-many</summary>
        public string Intersect { get; set; }

        public string TableA { get; set; }

        public string TableB { get; set; }

        public Labels MenuA { get; set; }

        public Labels MenuB { get; set; }

        public EnvironmentFacts Facts { get; set; }

        public string Key => (Kind == "customer" ? Lookup?.SchemaName : SchemaName)?.ToLowerInvariant();
    }

    /// <summary>A table the schema points to but doesn't own</summary>
    public sealed class ExistingTableDef
    {
        public string LogicalName { get; set; }

        public string PrimaryId { get; set; }

        public string EntitySetName { get; set; }
    }

    /// <summary>The project, publisher and solution of a schema</summary>
    public sealed class ProjectDef
    {
        public string Key { get; set; }

        public Guid Id { get; set; }

        public string PublisherUniqueName { get; set; }

        public string Prefix { get; set; }

        public int OptionPrefix { get; set; }

        public string SolutionUniqueName { get; set; }

        public Labels SolutionDisplay { get; set; } = Labels.Empty;

        public List<int> Languages { get; set; } = new List<int>();

        /// <summary>The line written in the solution description to mark it as this project's</summary>
        public string OwnershipLine => $"Schema as Code: {Key} ({Id:D})";
    }

    /// <summary>Everything dist/schema.json describes</summary>
    public sealed class SchemaModel
    {
        public string GeneratedBy { get; set; }

        public ProjectDef Project { get; set; } = new ProjectDef();

        public List<ExistingTableDef> ExistingTables { get; set; } = new List<ExistingTableDef>();

        public List<string> ExistingChoices { get; set; } = new List<string>();

        public List<ChoiceDef> Choices { get; set; } = new List<ChoiceDef>();

        public List<TableDef> Tables { get; set; } = new List<TableDef>();

        public List<RelationshipDef> Relationships { get; set; } = new List<RelationshipDef>();
    }
}
