using Microsoft.Xrm.Sdk;
using Microsoft.Xrm.Sdk.Query;
using SchemaAsCode.AppCode.Model;
using System;
using System.Collections.Generic;
using System.Linq;

namespace SchemaAsCode.AppCode.Reading
{
    /// <summary>The publisher, the solution, its components, and the other solutions components are in</summary>
    internal static class SolutionQueries
    {
        public static PublisherState Publisher(IOrganizationService service, string uniqueName)
        {
            var query = new QueryExpression("publisher") { ColumnSet = new ColumnSet("customizationprefix", "customizationoptionvalueprefix"), TopCount = 1 };
            query.Criteria.AddCondition("uniquename", ConditionOperator.Equal, uniqueName ?? string.Empty);
            var row = service.RetrieveMultiple(query).Entities.FirstOrDefault();
            return row == null ? new PublisherState() : new PublisherState
            {
                Exists = true,
                Id = row.Id,
                Prefix = row.GetAttributeValue<string>("customizationprefix"),
                OptionPrefix = row.GetAttributeValue<int?>("customizationoptionvalueprefix") ?? 0
            };
        }

        public static SolutionState Solution(IOrganizationService service, string uniqueName)
        {
            var query = new QueryExpression("solution") { ColumnSet = new ColumnSet("ismanaged", "description", "publisherid"), TopCount = 1 };
            query.Criteria.AddCondition("uniquename", ConditionOperator.Equal, uniqueName ?? string.Empty);
            var publisher = query.AddLink("publisher", "publisherid", "publisherid");
            publisher.Columns = new ColumnSet("uniquename");
            publisher.EntityAlias = "p";
            var row = service.RetrieveMultiple(query).Entities.FirstOrDefault();
            if (row == null) return new SolutionState();

            var state = new SolutionState
            {
                Exists = true,
                Id = row.Id,
                IsManaged = row.GetAttributeValue<bool>("ismanaged"),
                Description = row.GetAttributeValue<string>("description"),
                PublisherUniqueName = row.GetAttributeValue<AliasedValue>("p.uniquename")?.Value as string
            };
            var components = new QueryExpression("solutioncomponent") { ColumnSet = new ColumnSet("componenttype", "objectid", "rootcomponentbehavior") };
            components.Criteria.AddCondition("solutionid", ConditionOperator.Equal, row.Id);
            state.Components = All(service, components).Select(c => new SolutionComponent
            {
                Type = c.GetAttributeValue<OptionSetValue>("componenttype")?.Value ?? 0,
                ObjectId = c.GetAttributeValue<Guid>("objectid"),
                Behavior = c.GetAttributeValue<OptionSetValue>("rootcomponentbehavior")?.Value ?? 0
            }).ToList();
            return state;
        }

        /// <summary>Fills Facts.Solutions: the unmanaged solutions (Default and Active left out) each component is in</summary>
        public static void FillOtherSolutions(IOrganizationService service, EnvironmentSnapshot snapshot)
        {
            var facts = Facts(snapshot).Where(f => f.MetadataId != Guid.Empty).ToList();
            var byId = facts.GroupBy(f => f.MetadataId).ToDictionary(g => g.Key, g => g.ToList());
            foreach (var batch in byId.Keys.Select((id, i) => new { id, i }).GroupBy(x => x.i / 200, x => x.id))
            {
                var query = new QueryExpression("solutioncomponent") { ColumnSet = new ColumnSet("objectid") };
                query.Criteria.AddCondition("objectid", ConditionOperator.In, batch.Cast<object>().ToArray());
                var solution = query.AddLink("solution", "solutionid", "solutionid");
                solution.EntityAlias = "s";
                solution.Columns = new ColumnSet("uniquename");
                solution.LinkCriteria.AddCondition("ismanaged", ConditionOperator.Equal, false);
                solution.LinkCriteria.AddCondition("uniquename", ConditionOperator.NotIn, "Default", "Active");
                foreach (var row in All(service, query))
                {
                    var name = row.GetAttributeValue<AliasedValue>("s.uniquename")?.Value as string;
                    if (name == null || !byId.TryGetValue(row.GetAttributeValue<Guid>("objectid"), out var owners)) continue;
                    foreach (var owner in owners)
                        if (!owner.Solutions.Contains(name)) owner.Solutions.Add(name);
                }
            }
        }

        private static IEnumerable<EnvironmentFacts> Facts(EnvironmentSnapshot snapshot)
        {
            foreach (var table in snapshot.Tables.Values)
            {
                yield return table.Facts;
                foreach (var column in table.Columns.Concat(new[] { table.Primary }).Where(c => c != null)) yield return column.Facts;
                foreach (var key in table.Keys) yield return key.Facts;
            }

            foreach (var choice in snapshot.GlobalChoices.Values) yield return choice.Facts;
            foreach (var relationship in snapshot.Relationships.Values) yield return relationship.Facts;
        }

        /// <summary>Every page of a query</summary>
        internal static IEnumerable<Entity> All(IOrganizationService service, QueryExpression query)
        {
            query.PageInfo = new PagingInfo { Count = 5000, PageNumber = 1 };
            while (true)
            {
                var page = service.RetrieveMultiple(query);
                foreach (var entity in page.Entities) yield return entity;
                if (!page.MoreRecords) yield break;
                query.PageInfo.PageNumber++;
                query.PageInfo.PagingCookie = page.PagingCookie;
            }
        }
    }
}
