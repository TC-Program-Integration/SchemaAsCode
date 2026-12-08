using System.Collections.Generic;
using System.Linq;

namespace SchemaAsCode.AppCode.Planning
{
    /// <summary>What a change does. The order of the values is the order changes are applied in</summary>
    public enum ChangeKind
    {
        CreateSolution,
        ClaimSolution,
        Adopt,
        CreateChoice,
        CreateTable,
        CreateColumn,
        AddStatusReason,
        CreateRelationship,
        CreateKey,
        RecreateKey,
        UpdateTable,
        UpdateColumn,
        UpdateChoice,
        AddOption,
        UpdateOption,
        ReorderOptions,
        UpdateStatusReason,
        UpdateStateLabel,
        UpdateRelationship,
        ChangeDateBehavior,
        ReactivateKey,
        RemoveFromSolution,
        DeleteKey,
        DeleteRelationship,
        DeleteColumn,
        DeleteOption,
        DeleteStatusReason,
        DeleteTable,
        DeleteChoice
    }

    /// <summary>Whether a change can be pushed</summary>
    public enum ChangeState
    {
        /// <summary>Can be pushed; ticked by default unless it waits for a change that isn't</summary>
        Ready,

        /// <summary>The environment already matches</summary>
        Same,

        /// <summary>Dataverse doesn't allow it, or another change must happen first: see the reason</summary>
        Blocked,

        /// <summary>The file has a problem</summary>
        Invalid,

        /// <summary>In the environment, not in the files: deleted only after confirmation</summary>
        DeleteCandidate,

        /// <summary>Allowed but can't be undone: confirmed like a delete</summary>
        NeedsConfirmation
    }

    /// <summary>One property that changes, as shown in the details pane</summary>
    public sealed class FieldChange
    {
        public FieldChange(string field, string oldValue, string newValue)
        {
            Field = field;
            Old = oldValue;
            New = newValue;
        }

        public string Field { get; }

        public string New { get; }

        public string Old { get; }

        public override string ToString() => $"{Field}: {Old ?? "(none)"} -> {New ?? "(none)"}";
    }

    /// <summary>One change between dist/schema.json and the environment</summary>
    public sealed class SchemaChange
    {
        /// <summary>Stable id: kind and component path, so a re-plan finds the same change</summary>
        public string Id => $"{Kind}:{Path}";

        public ChangeKind Kind { get; set; }

        public ChangeState State { get; set; }

        /// <summary>Logical name of the table it belongs to, or null (solution, global choices)</summary>
        public string Table { get; set; }

        /// <summary>Where it is, for example "contoso_request/contoso_duedate" or "choice:contoso_type/897630001"</summary>
        public string Path { get; set; }

        /// <summary>What people see in the list: the schema name or the option label</summary>
        public string Name { get; set; }

        /// <summary>Why it is blocked and what to do, or a note</summary>
        public string Note { get; set; }

        public List<FieldChange> Fields { get; } = new List<FieldChange>();

        /// <summary>Ids of the changes that must be applied first</summary>
        public List<string> Prerequisites { get; } = new List<string>();

        /// <summary>The values of the environment the change was planned against: a changed signature means drift</summary>
        public string Signature { get; set; } = string.Empty;

        /// <summary>The definition wanted (from the file) and the one found (from the environment)</summary>
        public object Desired { get; set; }

        public object Actual { get; set; }

        /// <summary>For option changes: the value concerned</summary>
        public int? OptionValue { get; set; }

        /// <summary>For option changes: the choice's logical name (global) or "table/column" (local, status)</summary>
        public string OptionOwner { get; set; }

        /// <summary>For deletes: the change it pairs with when a column or table was renamed</summary>
        public string PairedWith { get; set; }

        public bool IsDelete => Kind >= ChangeKind.DeleteKey || Kind == ChangeKind.RemoveFromSolution;

        public bool CanTick => State == ChangeState.Ready || State == ChangeState.DeleteCandidate || State == ChangeState.NeedsConfirmation;

        /// <summary>Ticked when the list is shown: ready changes only, unless they wait for one that needs a decision</summary>
        public bool TickedByDefault { get; set; }

        public string Describe() => Fields.Count == 0 ? Note ?? string.Empty : string.Join("; ", Fields.Select(f => f.ToString()));

        public override string ToString() => $"{State} {Kind} {Path}";
    }
}
