using Microsoft.Xrm.Sdk;
using Microsoft.Xrm.Sdk.Messages;
using Microsoft.Xrm.Sdk.Metadata;
using SchemaAsCode.AppCode.Model;
using SchemaAsCode.AppCode.Planning;
using System;
using System.Collections.Generic;

namespace SchemaAsCode.AppCode.Applying
{
    /// <summary>
    /// Updates follow Microsoft's pattern: read the current definition (unpublished changes
    /// included), change only what the plan says, send it back with MergeLabels so other languages
    /// stay. Two steps, so the second can be checked without Dataverse
    /// </summary>
    public static class UpdateBuilder
    {
        /// <summary>The request that reads what the change updates</summary>
        public static OrganizationRequest Retrieve(SchemaChange change)
        {
            switch (change.Kind)
            {
                case ChangeKind.UpdateTable:
                    return new RetrieveEntityRequest { LogicalName = change.Table, EntityFilters = EntityFilters.Entity, RetrieveAsIfPublished = true };
                case ChangeKind.UpdateColumn:
                case ChangeKind.ChangeDateBehavior:
                    return new RetrieveAttributeRequest { EntityLogicalName = change.Table, LogicalName = ((ColumnDef)change.Desired).LogicalName, RetrieveAsIfPublished = true };
                case ChangeKind.UpdateChoice:
                    return new RetrieveOptionSetRequest { Name = ((ChoiceDef)change.Desired).LogicalName, RetrieveAsIfPublished = true };
                case ChangeKind.UpdateRelationship:
                    return new RetrieveRelationshipRequest { Name = ((RelationshipDef)change.Desired).SchemaName, RetrieveAsIfPublished = true };
                default:
                    return null;
            }
        }

        /// <summary>The update requests, from what Retrieve returned</summary>
        public static IList<OrganizationRequest> Build(SchemaChange change, OrganizationResponse current, string solution)
        {
            switch (change.Kind)
            {
                case ChangeKind.UpdateTable:
                    return new[] { Table(((RetrieveEntityResponse)current).EntityMetadata, (TableDef)change.Desired, solution) };
                case ChangeKind.UpdateColumn:
                case ChangeKind.ChangeDateBehavior:
                    return Column(change.Table, ((RetrieveAttributeResponse)current).AttributeMetadata, (ColumnDef)change.Desired, solution, change.Kind == ChangeKind.ChangeDateBehavior);
                case ChangeKind.UpdateChoice:
                    var set = (OptionSetMetadata)((RetrieveOptionSetResponse)current).OptionSetMetadata;
                    var choice = (ChoiceDef)change.Desired;
                    set.DisplayName = Sdk.Label(choice.Display) ?? set.DisplayName;
                    set.Description = Sdk.Label(choice.Description) ?? set.Description;
                    set.Options.Clear(); // options change through their own requests
                    return new[] { new UpdateOptionSetRequest { OptionSet = set, MergeLabels = true, SolutionUniqueName = solution } };
                case ChangeKind.UpdateRelationship:
                    return new[] { Relationship(((RetrieveRelationshipResponse)current).RelationshipMetadata, (RelationshipDef)change.Desired, solution) };
                default:
                    throw RequestBuilder.Unsupported(change);
            }
        }

        private static OrganizationRequest Table(EntityMetadata e, TableDef t, string solution)
        {
            e.DisplayName = Sdk.Label(t.Display) ?? e.DisplayName;
            e.DisplayCollectionName = Sdk.Label(t.Plural) ?? e.DisplayCollectionName;
            e.Description = Sdk.Label(t.Description) ?? e.Description;
            e.IsAuditEnabled = Sdk.Flag(t.Audit);
            e.IsQuickCreateEnabled = t.QuickCreate;
            e.ChangeTrackingEnabled = t.ChangeTracking;
            e.IsDuplicateDetectionEnabled = Sdk.Flag(t.DuplicateDetection);
            if (!string.IsNullOrEmpty(t.EntitySetName)) e.EntitySetName = t.EntitySetName;
            var request = new UpdateEntityRequest { Entity = e, MergeLabels = true, SolutionUniqueName = solution };
            if (t.Notes) request.HasNotes = true;
            if (t.Activities) request.HasActivities = true;
            return request;
        }

        private static IList<OrganizationRequest> Column(string table, AttributeMetadata a, ColumnDef c, string solution, bool behavior)
        {
            var requests = new List<OrganizationRequest>();
            a.DisplayName = Sdk.Label(c.Display) ?? a.DisplayName;
            a.Description = Sdk.Label(c.Description) ?? a.Description;
            a.RequiredLevel = Sdk.Required(c.Required);
            a.IsAuditEnabled = Sdk.Flag(c.Audit);
            // Dataverse decides searchable for files and images: the value read back is not sent as a change
            a.IsValidForAdvancedFind = c.SearchableIsDecided ? null : Sdk.Flag(c.Searchable);
            switch (a)
            {
                case StringAttributeMetadata s:
                    if (c.MaxLength.HasValue) s.MaxLength = c.MaxLength;
                    if (c.Format != null) s.FormatName = Sdk.TextFormat(c.Format);
                    s.AutoNumberFormat = c.Autonumber ?? string.Empty;
                    break;
                case MemoAttributeMetadata m:
                    if (c.MaxLength.HasValue) m.MaxLength = c.MaxLength;
                    break;
                case IntegerAttributeMetadata i:
                    if (c.Min.HasValue) i.MinValue = (int)c.Min.Value;
                    if (c.Max.HasValue) i.MaxValue = (int)c.Max.Value;
                    break;
                case DecimalAttributeMetadata d:
                    if (c.Min.HasValue) d.MinValue = Convert.ToDecimal(c.Min.Value);
                    if (c.Max.HasValue) d.MaxValue = Convert.ToDecimal(c.Max.Value);
                    if (c.Precision.HasValue) d.Precision = c.Precision;
                    break;
                case MoneyAttributeMetadata money:
                    if (c.Min.HasValue) money.MinValue = c.Min;
                    if (c.Max.HasValue) money.MaxValue = c.Max;
                    if (c.Precision.HasValue) money.Precision = c.Precision;
                    break;
                case DoubleAttributeMetadata f:
                    if (c.Min.HasValue) f.MinValue = c.Min;
                    if (c.Max.HasValue) f.MaxValue = c.Max;
                    if (c.Precision.HasValue) f.Precision = c.Precision;
                    break;
                case BooleanAttributeMetadata b:
                    if (c.DefaultBool.HasValue) b.DefaultValue = c.DefaultBool;
                    b.OptionSet = null; // the two labels change through UpdateOptionValue below
                    if (c.Yes != null) requests.Add(BooleanLabel(table, c, 1, c.Yes, solution));
                    if (c.No != null) requests.Add(BooleanLabel(table, c, 0, c.No, solution));
                    break;
                case DateTimeAttributeMetadata t:
                    if (behavior) t.DateTimeBehavior = Sdk.Behavior(c.Behavior);
                    t.Format = c.DateFormat == "date" || (behavior && c.Behavior == "dateOnly") ? DateTimeFormat.DateOnly : DateTimeFormat.DateAndTime;
                    break;
                case PicklistAttributeMetadata p:
                    p.OptionSet = null; // options change through their own requests
                    if (c.DefaultValue.HasValue) p.DefaultFormValue = c.DefaultValue;
                    break;
                case MultiSelectPicklistAttributeMetadata mp:
                    mp.OptionSet = null;
                    if (c.DefaultValue.HasValue) mp.DefaultFormValue = c.DefaultValue;
                    break;
                case FileAttributeMetadata file:
                    if (c.MaxSizeKb.HasValue) file.MaxSizeInKB = c.MaxSizeKb;
                    break;
                case ImageAttributeMetadata image:
                    if (c.MaxSizeKb.HasValue) image.MaxSizeInKB = c.MaxSizeKb;
                    if (c.PrimaryImage == true) image.IsPrimaryImage = true;
                    break;
            }

            requests.Insert(0, new UpdateAttributeRequest { EntityName = table, Attribute = a, MergeLabels = true, SolutionUniqueName = solution });
            return requests;
        }

        private static OrganizationRequest BooleanLabel(string table, ColumnDef c, int value, Labels label, string solution) =>
            new UpdateOptionValueRequest { EntityLogicalName = table, AttributeLogicalName = c.LogicalName, Value = value, Label = Sdk.Label(label), MergeLabels = true, SolutionUniqueName = solution };

        private static OrganizationRequest Relationship(RelationshipMetadataBase current, RelationshipDef r, string solution)
        {
            if (current is OneToManyRelationshipMetadata one)
            {
                one.CascadeConfiguration = Sdk.Cascade(r.Cascade);
                if (r.Menu != null && !r.Menu.IsEmpty) one.AssociatedMenuConfiguration = Sdk.Menu(r.Menu);
            }
            else if (current is ManyToManyRelationshipMetadata many)
            {
                if (r.MenuA != null && !r.MenuA.IsEmpty) many.Entity1AssociatedMenuConfiguration = Sdk.Menu(r.MenuA);
                if (r.MenuB != null && !r.MenuB.IsEmpty) many.Entity2AssociatedMenuConfiguration = Sdk.Menu(r.MenuB);
            }

            return new UpdateRelationshipRequest { Relationship = current, MergeLabels = true, SolutionUniqueName = solution };
        }
    }
}
