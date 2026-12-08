using Microsoft.Xrm.Sdk;
using Microsoft.Xrm.Sdk.Metadata;
using Microsoft.Xrm.Sdk.Query;
using System;
using System.Collections.Generic;
using System.Linq;
using System.ServiceModel;

namespace SchemaChecks
{
    /// <summary>
    /// A Dataverse that keeps tables, columns, choices, relationships and keys as real SDK metadata,
    /// the publisher, solutions and solution components as records, and answers the requests the
    /// tool sends. Records every request in Log, and can be told to fail some
    /// </summary>
    internal sealed partial class FakeService : IOrganizationService
    {
        public readonly Dictionary<string, EntityMetadata> Entities = new Dictionary<string, EntityMetadata>(StringComparer.OrdinalIgnoreCase);
        public readonly Dictionary<string, OptionSetMetadata> Choices = new Dictionary<string, OptionSetMetadata>(StringComparer.OrdinalIgnoreCase);
        public readonly List<RelationshipMetadataBase> Relationships = new List<RelationshipMetadataBase>();
        public readonly List<Entity> Solutions = new List<Entity>();
        public readonly List<Entity> Components = new List<Entity>();
        public readonly HashSet<int> Languages = new HashSet<int> { 1033, 1036 };
        public readonly Dictionary<string, int> Counts = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        public readonly List<string> Log = new List<string>();
        public Func<OrganizationRequest, Exception> Fail = r => null;
        public Entity Publisher;
        public bool OrganizationAudit = true;
        private int nextTypeCode = 10_000;

        public FakeService(string publisher = "TestPublisher", string prefix = "tst", int optionPrefix = 12345)
        {
            Publisher = new Entity("publisher", Guid.NewGuid())
            {
                ["uniquename"] = publisher,
                ["customizationprefix"] = prefix,
                ["customizationoptionvalueprefix"] = optionPrefix
            };
        }

        public OrganizationResponse Execute(OrganizationRequest request)
        {
            var error = Fail(request);
            Log.Add((error == null ? string.Empty : "FAILED ") + Describe(request));
            if (error != null) throw error;
            return Handle(request);
        }

        public EntityCollection RetrieveMultiple(QueryBase query)
        {
            if (query is FetchExpression fetch) return Count(fetch.Query);
            var q = (QueryExpression)query;
            switch (q.EntityName)
            {
                case "publisher":
                    return Collection(Matches(q, "uniquename", Publisher) ? new[] { Publisher } : new Entity[0]);
                case "organization":
                    return Collection(new[] { new Entity("organization", Guid.NewGuid()) { ["languagecode"] = 1033, ["isauditenabled"] = OrganizationAudit } });
                case "solution":
                    return Collection(Solutions.Where(s => Matches(q, "uniquename", s)).Select(WithPublisher));
                case "solutioncomponent":
                    return Collection(SolutionComponents(q));
                default:
                    throw new NotSupportedException($"Query on {q.EntityName}");
            }
        }

        /// <summary>A solution owned by the fake publisher (or another one)</summary>
        public Entity AddSolution(string uniqueName, string description = null, bool managed = false, Entity publisher = null)
        {
            var solution = new Entity("solution", Guid.NewGuid())
            {
                ["uniquename"] = uniqueName,
                ["description"] = description,
                ["ismanaged"] = managed,
                ["publisherid"] = new EntityReference("publisher", (publisher ?? Publisher).Id),
                ["publishername"] = (publisher ?? Publisher).GetAttributeValue<string>("uniquename")
            };
            Solutions.Add(solution);
            return solution;
        }

        public void AddComponent(string solution, int type, Guid objectId, int behavior = 0)
        {
            var s = Solutions.First(x => string.Equals(x.GetAttributeValue<string>("uniquename"), solution, StringComparison.OrdinalIgnoreCase));
            if (Components.Any(c => c.GetAttributeValue<Guid>("solutionid") == s.Id && c.GetAttributeValue<Guid>("objectid") == objectId)) return;
            Components.Add(new Entity("solutioncomponent", Guid.NewGuid())
            {
                ["solutionid"] = s.Id,
                ["componenttype"] = new OptionSetValue(type),
                ["objectid"] = objectId,
                ["rootcomponentbehavior"] = new OptionSetValue(behavior)
            });
        }

        private static bool Matches(QueryExpression q, string attribute, Entity row)
        {
            var condition = q.Criteria.Conditions.FirstOrDefault(c => c.AttributeName == attribute);
            return condition == null || string.Equals(row.GetAttributeValue<string>(attribute), (string)condition.Values[0], StringComparison.OrdinalIgnoreCase);
        }

        private Entity WithPublisher(Entity solution)
        {
            var copy = new Entity("solution", solution.Id);
            foreach (var a in solution.Attributes) copy[a.Key] = a.Value;
            copy["p.uniquename"] = new AliasedValue("publisher", "uniquename", solution.GetAttributeValue<string>("publishername"));
            return copy;
        }

        private IEnumerable<Entity> SolutionComponents(QueryExpression q)
        {
            var bySolution = q.Criteria.Conditions.FirstOrDefault(c => c.AttributeName == "solutionid");
            if (bySolution != null) return Components.Where(c => c.GetAttributeValue<Guid>("solutionid") == (Guid)bySolution.Values[0]);

            var ids = new HashSet<Guid>(q.Criteria.Conditions.First(c => c.AttributeName == "objectid").Values.Cast<Guid>());
            return Components.Where(c => ids.Contains(c.GetAttributeValue<Guid>("objectid"))).Select(c =>
            {
                var solution = Solutions.First(s => s.Id == c.GetAttributeValue<Guid>("solutionid"));
                return new { c, solution };
            }).Where(x => !x.solution.GetAttributeValue<bool>("ismanaged")).Select(x => new Entity("solutioncomponent", x.c.Id)
            {
                ["objectid"] = x.c.GetAttributeValue<Guid>("objectid"),
                ["s.uniquename"] = new AliasedValue("solution", "uniquename", x.solution.GetAttributeValue<string>("uniquename"))
            });
        }

        private EntityCollection Count(string fetch)
        {
            var table = System.Text.RegularExpressions.Regex.Match(fetch, "entity name='([^']+)'").Groups[1].Value;
            var key = Counts.Keys.FirstOrDefault(k => fetch.Contains(k)) ?? table;
            if (Counts.TryGetValue(key, out var n) && n < 0) throw Fault(unchecked((int)0x8004E023), "AggregateQueryRecordLimit exceeded");
            var row = new Entity(table) { ["n"] = new AliasedValue(table, "n", Counts.TryGetValue(key, out var count) ? count : 0) };
            return Collection(new[] { row });
        }

        private static EntityCollection Collection(IEnumerable<Entity> rows) => new EntityCollection(rows.ToList());

        public static FaultException<OrganizationServiceFault> Fault(int code, string message) =>
            new FaultException<OrganizationServiceFault>(new OrganizationServiceFault { ErrorCode = code, Message = message }, message);

        public Guid Create(Entity entity)
        {
            var response = (Microsoft.Xrm.Sdk.Messages.CreateResponse)Execute(new Microsoft.Xrm.Sdk.Messages.CreateRequest { Target = entity });
            return response.id;
        }

        public void Update(Entity entity) => Execute(new Microsoft.Xrm.Sdk.Messages.UpdateRequest { Target = entity });

        public Entity Retrieve(string entityName, Guid id, ColumnSet columnSet) => throw new NotSupportedException();

        public void Delete(string entityName, Guid id) => throw new NotSupportedException("The tool never deletes records.");

        public void Associate(string entityName, Guid entityId, Relationship relationship, EntityReferenceCollection relatedEntities) => throw new NotSupportedException();

        public void Disassociate(string entityName, Guid entityId, Relationship relationship, EntityReferenceCollection relatedEntities) => throw new NotSupportedException();

        private int NextTypeCode() => nextTypeCode++;
    }
}
