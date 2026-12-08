using Microsoft.Crm.Sdk.Messages;
using Microsoft.Xrm.Sdk;
using Microsoft.Xrm.Sdk.Messages;
using Microsoft.Xrm.Sdk.Metadata;
using Microsoft.Xrm.Sdk.Query;
using SchemaAsCode.AppCode.Model;
using System;
using System.Collections.Generic;
using System.Linq;
using System.ServiceModel;

namespace SchemaAsCode.AppCode.Reading
{
    /// <summary>
    /// Reads what the planner compares: the publisher, the solution and its components, the
    /// tables, global choices and relationships the schema or the solution concern, their other
    /// solutions, the enabled languages and which tables can be related. Read-only. Unpublished
    /// changes are read too (RetrieveAsIfPublished), so a push whose publish failed is seen as done
    /// </summary>
    public sealed class MetadataReader
    {
        private readonly IOrganizationService service;
        private readonly Action<string> report;

        public MetadataReader(IOrganizationService service, Action<string> report = null)
        {
            this.service = service;
            this.report = report ?? (_ => { });
        }

        public EnvironmentSnapshot Read(SchemaModel schema)
        {
            var snapshot = new EnvironmentSnapshot();
            report("Reading the publisher and the solution...");
            snapshot.Publisher = SolutionQueries.Publisher(service, schema.Project.PublisherUniqueName);
            snapshot.Solution = SolutionQueries.Solution(service, schema.Project.SolutionUniqueName);
            ReadLanguages(snapshot);

            var tables = new HashSet<string>(schema.Tables.Select(t => t.LogicalName), StringComparer.OrdinalIgnoreCase);
            foreach (var table in tables.ToList())
            {
                report($"Reading {table}...");
                var metadata = RetrieveEntity(table, null);
                if (metadata != null) AddTable(snapshot, metadata);
            }

            foreach (var component in snapshot.Solution.Components.Where(c => c.Type == ComponentTypes.Entity))
            {
                if (snapshot.Tables.Values.Any(t => t.Facts.MetadataId == component.ObjectId)) continue;
                var metadata = RetrieveEntity(null, component.ObjectId);
                if (metadata != null) AddTable(snapshot, metadata);
            }

            report("Reading the choices...");
            var choices = schema.Choices.Select(c => c.LogicalName).Concat(schema.ExistingChoices).Distinct(StringComparer.OrdinalIgnoreCase);
            foreach (var name in choices) AddChoice(snapshot, RetrieveChoice(name, null));
            foreach (var component in snapshot.Solution.Components.Where(c => c.Type == ComponentTypes.OptionSet))
                if (snapshot.GlobalChoices.Values.All(c => c.Facts.MetadataId != component.ObjectId))
                    AddChoice(snapshot, RetrieveChoice(null, component.ObjectId));

            report("Reading which solutions hold them...");
            SolutionQueries.FillOtherSolutions(service, snapshot);
            ReadEligibility(snapshot, schema);
            return snapshot;
        }

        private void AddTable(EnvironmentSnapshot snapshot, EntityMetadata metadata)
        {
            snapshot.Tables[metadata.LogicalName] = MetadataMapper.Table(metadata);
            foreach (var r in (metadata.ManyToOneRelationships ?? new OneToManyRelationshipMetadata[0]).Concat(metadata.OneToManyRelationships ?? new OneToManyRelationshipMetadata[0]))
                if (r.SchemaName != null) snapshot.Relationships[r.SchemaName] = RelationshipMapper.OneToMany(r);
            foreach (var r in metadata.ManyToManyRelationships ?? new ManyToManyRelationshipMetadata[0])
                if (r.SchemaName != null) snapshot.Relationships[r.SchemaName] = RelationshipMapper.ManyToMany(r);
        }

        private static void AddChoice(EnvironmentSnapshot snapshot, OptionSetMetadata metadata)
        {
            if (metadata?.Name != null) snapshot.GlobalChoices[metadata.Name] = MetadataMapper.Choice(metadata);
        }

        private EntityMetadata RetrieveEntity(string logicalName, Guid? id)
        {
            try
            {
                var request = new RetrieveEntityRequest { EntityFilters = EntityFilters.All, RetrieveAsIfPublished = true };
                if (id.HasValue) request.MetadataId = id.Value;
                else request.LogicalName = logicalName;
                return ((RetrieveEntityResponse)service.Execute(request)).EntityMetadata;
            }
            catch (FaultException<OrganizationServiceFault> fault) when (IsMissing(fault))
            {
                return null;
            }
        }

        private OptionSetMetadata RetrieveChoice(string name, Guid? id)
        {
            try
            {
                var request = new RetrieveOptionSetRequest { RetrieveAsIfPublished = true };
                if (id.HasValue) request.MetadataId = id.Value;
                else request.Name = name;
                return ((RetrieveOptionSetResponse)service.Execute(request)).OptionSetMetadata as OptionSetMetadata;
            }
            catch (FaultException<OrganizationServiceFault> fault) when (IsMissing(fault))
            {
                return null;
            }
        }

        private void ReadLanguages(EnvironmentSnapshot snapshot)
        {
            var provisioned = (RetrieveProvisionedLanguagesResponse)service.Execute(new RetrieveProvisionedLanguagesRequest());
            foreach (var lcid in provisioned.RetrieveProvisionedLanguages) snapshot.Languages.Add(lcid);
            var organization = service.RetrieveMultiple(new QueryExpression("organization") { ColumnSet = new ColumnSet("languagecode", "isauditenabled"), TopCount = 1 }).Entities.FirstOrDefault();
            if (organization == null) return;
            if (organization.Contains("languagecode")) snapshot.Languages.Add(organization.GetAttributeValue<int>("languagecode"));
            snapshot.OrganizationAudit = organization.GetAttributeValue<bool>("isauditenabled");
        }

        /// <summary>Asks Dataverse which tables can take part in the relationships the schema adds</summary>
        private void ReadEligibility(EnvironmentSnapshot snapshot, SchemaModel schema)
        {
            foreach (var r in schema.Relationships)
            {
                if (snapshot.Relationships.ContainsKey(r.SchemaName ?? string.Empty)) continue;
                if (r.Kind == "oneToMany")
                {
                    if (snapshot.Table(r.Referenced) != null && !Can(new CanBeReferencedRequest { EntityName = r.Referenced })) snapshot.NotReferenceable.Add(r.Referenced);
                    if (snapshot.Table(r.Referencing) != null && !Can(new CanBeReferencingRequest { EntityName = r.Referencing })) snapshot.NotReferencing.Add(r.Referencing);
                }
                else if (r.Kind == "manyToMany")
                {
                    foreach (var table in new[] { r.TableA, r.TableB })
                        if (snapshot.Table(table) != null && !Can(new CanManyToManyRequest { EntityName = table })) snapshot.NotManyToMany.Add(table);
                }
            }
        }

        private bool Can(OrganizationRequest request)
        {
            var response = service.Execute(request);
            return response.Results.TryGetValue("CanBeReferenced", out var a) ? (bool)a
                : response.Results.TryGetValue("CanBeReferencing", out var b) ? (bool)b
                : response.Results.TryGetValue("CanManyToMany", out var c) && (bool)c;
        }

        /// <summary>The faults Dataverse returns for a table or choice that doesn't exist</summary>
        internal static bool IsMissing(FaultException<OrganizationServiceFault> fault)
        {
            var code = fault.Detail?.ErrorCode ?? 0;
            return code == unchecked((int)0x80040217) // ObjectDoesNotExist
                || code == unchecked((int)0x80041102) // entity doesn't exist
                || code == unchecked((int)0x8004F021) // option set not found
                || (fault.Message ?? string.Empty).IndexOf("Could not find", StringComparison.OrdinalIgnoreCase) >= 0;
        }
    }
}
