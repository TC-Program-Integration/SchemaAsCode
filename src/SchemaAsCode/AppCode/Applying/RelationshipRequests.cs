using Microsoft.Xrm.Sdk;
using Microsoft.Xrm.Sdk.Messages;
using Microsoft.Xrm.Sdk.Metadata;
using SchemaAsCode.AppCode.Model;
using System;
using System.Linq;

namespace SchemaAsCode.AppCode.Applying
{
    /// <summary>Requests that create a relationship, with its lookup column for one-to-many and customer</summary>
    internal static class RelationshipRequests
    {
        public static OrganizationRequest Create(RelationshipDef r, SchemaModel schema, string solution)
        {
            switch (r.Kind)
            {
                case "oneToMany":
                    return new CreateOneToManyRequest
                    {
                        Lookup = AttributeBuilder.Lookup(r.Lookup),
                        OneToManyRelationship = new OneToManyRelationshipMetadata
                        {
                            SchemaName = r.SchemaName,
                            ReferencedEntity = r.Referenced,
                            ReferencedAttribute = PrimaryId(schema, r.Referenced),
                            ReferencingEntity = r.Referencing,
                            CascadeConfiguration = Sdk.Cascade(r.Cascade),
                            AssociatedMenuConfiguration = Sdk.Menu(r.Menu)
                        },
                        SolutionUniqueName = solution
                    };
                case "customer":
                    return new CreateCustomerRelationshipsRequest
                    {
                        Lookup = AttributeBuilder.Lookup(r.Lookup),
                        OneToManyRelationships = new[]
                        {
                            new OneToManyRelationshipMetadata { SchemaName = r.AccountRelationship, ReferencedEntity = "account", ReferencingEntity = r.Referencing },
                            new OneToManyRelationshipMetadata { SchemaName = r.ContactRelationship, ReferencedEntity = "contact", ReferencingEntity = r.Referencing }
                        },
                        SolutionUniqueName = solution
                    };
                case "manyToMany":
                    return new CreateManyToManyRequest
                    {
                        IntersectEntitySchemaName = r.Intersect,
                        ManyToManyRelationship = new ManyToManyRelationshipMetadata
                        {
                            SchemaName = r.SchemaName,
                            Entity1LogicalName = r.TableA,
                            Entity2LogicalName = r.TableB,
                            Entity1AssociatedMenuConfiguration = Sdk.Menu(r.MenuA),
                            Entity2AssociatedMenuConfiguration = Sdk.Menu(r.MenuB)
                        },
                        SolutionUniqueName = solution
                    };
                default:
                    throw new NotSupportedException($"Unknown relationship kind {r.Kind}.");
            }
        }

        /// <summary>The primary id column of a table of the schema or an existing one</summary>
        private static string PrimaryId(SchemaModel schema, string table) =>
            schema.Tables.FirstOrDefault(t => string.Equals(t.LogicalName, table, StringComparison.OrdinalIgnoreCase))?.PrimaryId
            ?? schema.ExistingTables.FirstOrDefault(t => string.Equals(t.LogicalName, table, StringComparison.OrdinalIgnoreCase))?.PrimaryId
            ?? $"{table}id";
    }
}
