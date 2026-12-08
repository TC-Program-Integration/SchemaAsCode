using Microsoft.Crm.Sdk.Messages;
using Microsoft.Xrm.Sdk;
using Microsoft.Xrm.Sdk.Messages;
using Microsoft.Xrm.Sdk.Metadata;
using SchemaAsCode.AppCode.Model;
using SchemaAsCode.AppCode.Planning;
using System;
using System.Collections.Generic;
using System.Linq;

namespace SchemaAsCode.AppCode.Applying
{
    /// <summary>
    /// The requests of a change that needs nothing read first: creates, option changes, keys and
    /// deletes. Pure: every request can be checked without Dataverse. Updates are built by
    /// UpdateBuilder from the current definition
    /// </summary>
    public sealed class RequestBuilder
    {
        private readonly SchemaModel schema;
        private readonly EnvironmentSnapshot environment;

        public RequestBuilder(SchemaModel schema, EnvironmentSnapshot environment)
        {
            this.schema = schema;
            this.environment = environment;
        }

        private string Solution => schema.Project.SolutionUniqueName;

        public OrganizationRequest Build(SchemaChange change)
        {
            switch (change.Kind)
            {
                case ChangeKind.CreateSolution: return CreateSolution();
                case ChangeKind.ClaimSolution: return ClaimSolution();
                case ChangeKind.Adopt:
                    var adopt = (AdoptTarget)change.Desired;
                    return new AddSolutionComponentRequest { ComponentType = adopt.ComponentType, ComponentId = adopt.ObjectId, SolutionUniqueName = Solution, AddRequiredComponents = false, DoNotIncludeSubcomponents = true };
                case ChangeKind.RemoveFromSolution:
                    var remove = (AdoptTarget)change.Desired;
                    return new RemoveSolutionComponentRequest { ComponentType = remove.ComponentType, ComponentId = remove.ObjectId, SolutionUniqueName = Solution };
                case ChangeKind.CreateChoice: return CreateChoice((ChoiceDef)change.Desired);
                case ChangeKind.CreateTable: return CreateTable((TableDef)change.Desired);
                case ChangeKind.CreateColumn:
                    return new CreateAttributeRequest { EntityName = change.Table, Attribute = AttributeBuilder.Build((ColumnDef)change.Desired), SolutionUniqueName = Solution };
                case ChangeKind.CreateRelationship: return RelationshipRequests.Create((RelationshipDef)change.Desired, schema, Solution);
                case ChangeKind.CreateKey: return CreateKey(change);
                case ChangeKind.ReactivateKey:
                    return new ReactivateEntityKeyRequest { EntityLogicalName = change.Table, EntityKeyLogicalName = ((KeyDef)change.Desired).LogicalName };
                case ChangeKind.DeleteKey:
                    return new DeleteEntityKeyRequest { EntityLogicalName = change.Table, Name = ((KeyDef)change.Actual).LogicalName };
                case ChangeKind.DeleteRelationship: return new DeleteRelationshipRequest { Name = ((RelationshipDef)change.Actual).SchemaName };
                case ChangeKind.DeleteColumn: return new DeleteAttributeRequest { EntityLogicalName = change.Table, LogicalName = ((ColumnDef)change.Actual).LogicalName };
                case ChangeKind.DeleteTable: return new DeleteEntityRequest { LogicalName = ((TableDef)change.Actual).LogicalName };
                case ChangeKind.DeleteChoice: return new DeleteOptionSetRequest { Name = ((ChoiceDef)change.Actual).LogicalName };
                default: return OptionRequests.Build(change, Solution);
            }
        }

        /// <summary>RecreateKey: the delete, then (once it's gone) the create</summary>
        public IList<OrganizationRequest> RecreateKey(SchemaChange change) => new List<OrganizationRequest>
        {
            new DeleteEntityKeyRequest { EntityLogicalName = change.Table, Name = ((KeyDef)change.Actual).LogicalName },
            CreateKey(change)
        };

        private OrganizationRequest CreateSolution()
        {
            var project = schema.Project;
            var solution = new Entity("solution")
            {
                ["uniquename"] = project.SolutionUniqueName,
                ["friendlyname"] = project.SolutionDisplay[project.Languages.FirstOrDefault()] ?? project.SolutionUniqueName,
                ["publisherid"] = new EntityReference("publisher", environment.Publisher.Id),
                ["version"] = "1.0.0.0",
                ["description"] = project.OwnershipLine
            };
            return new CreateRequest { Target = solution };
        }

        private OrganizationRequest ClaimSolution()
        {
            var description = environment.Solution.Description;
            var line = schema.Project.OwnershipLine;
            return new UpdateRequest
            {
                Target = new Entity("solution", environment.Solution.Id)
                {
                    ["description"] = string.IsNullOrWhiteSpace(description) ? line : $"{description.TrimEnd()}\n{line}"
                }
            };
        }

        private OrganizationRequest CreateChoice(ChoiceDef choice)
        {
            var set = new OptionSetMetadata
            {
                Name = choice.SchemaName,
                DisplayName = Sdk.Label(choice.Display),
                Description = Sdk.Label(choice.Description),
                IsGlobal = true,
                OptionSetType = OptionSetType.Picklist
            };
            foreach (var o in choice.Options) set.Options.Add(new OptionMetadata(Sdk.Label(o.Label), o.Value) { Description = Sdk.Label(o.Description) });
            return new CreateOptionSetRequest { OptionSet = set, SolutionUniqueName = Solution };
        }

        private OrganizationRequest CreateTable(TableDef t)
        {
            var entity = new EntityMetadata
            {
                SchemaName = t.SchemaName,
                LogicalName = t.LogicalName,
                DisplayName = Sdk.Label(t.Display),
                DisplayCollectionName = Sdk.Label(t.Plural),
                Description = Sdk.Label(t.Description),
                OwnershipType = t.Ownership == "organization" ? OwnershipTypes.OrganizationOwned : OwnershipTypes.UserOwned,
                IsActivity = false,
                IsAuditEnabled = Sdk.Flag(t.Audit),
                IsQuickCreateEnabled = t.QuickCreate,
                ChangeTrackingEnabled = t.ChangeTracking,
                IsDuplicateDetectionEnabled = Sdk.Flag(t.DuplicateDetection),
                EntitySetName = t.EntitySetName
            };
            var primary = (StringAttributeMetadata)AttributeBuilder.Build(t.Primary);
            return new CreateEntityRequest
            {
                Entity = entity,
                PrimaryAttribute = primary,
                HasNotes = t.Notes,
                HasActivities = t.Activities,
                SolutionUniqueName = Solution
            };
        }

        private OrganizationRequest CreateKey(SchemaChange change)
        {
            var key = (KeyDef)change.Desired;
            return new CreateEntityKeyRequest
            {
                EntityName = change.Table,
                EntityKey = new EntityKeyMetadata { SchemaName = key.SchemaName, DisplayName = Sdk.Label(key.Display), KeyAttributes = key.Columns.ToArray() },
                SolutionUniqueName = Solution
            };
        }

        /// <summary>The table and component type a delete or removal concerns, for the data checks and publish</summary>
        public static string TableOf(SchemaChange change) => change.Table ?? (change.Actual as TableDef)?.LogicalName;

        internal static Exception Unsupported(SchemaChange change) => new NotSupportedException($"No request builds {change.Kind}.");
    }
}
