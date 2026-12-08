using Microsoft.Xrm.Sdk;
using Microsoft.Xrm.Sdk.Messages;
using Microsoft.Xrm.Sdk.Metadata;
using System;
using System.Linq;

namespace SchemaChecks
{
    internal sealed partial class FakeService
    {
        private OrganizationResponse HandleMore(OrganizationRequest request)
        {
            switch (request)
            {
                case CreateOptionSetRequest r:
                    var set = (OptionSetMetadata)r.OptionSet;
                    Fresh(set, false);
                    Reflect.Set(set, "IsCustomOptionSet", true);
                    Choices[set.Name.ToLowerInvariant()] = set;
                    InSolution(r, 9, set.MetadataId.Value);
                    return new CreateOptionSetResponse();
                case UpdateOptionSetRequest r:
                    var stored = Choices[r.OptionSet.Name];
                    if (r.OptionSet.DisplayName != null) stored.DisplayName = Merge(stored.DisplayName, r.OptionSet.DisplayName);
                    if (r.OptionSet.Description != null) stored.Description = Merge(stored.Description, r.OptionSet.Description);
                    return new UpdateOptionSetResponse();
                case DeleteOptionSetRequest r:
                    Choices.Remove(r.Name);
                    return new DeleteOptionSetResponse();
                case InsertOptionValueRequest r:
                    Options(r).Options.Add(new OptionMetadata(r.Label, r.Value) { Description = r.Description });
                    return new InsertOptionValueResponse();
                case UpdateOptionValueRequest r:
                    if (TryBoolean(r)) return new UpdateOptionValueResponse();
                    var option = Options(r).Options.First(o => o.Value == r.Value);
                    option.Label = Merge(option.Label ?? new Label(), r.Label);
                    if (r.Description != null) option.Description = Merge(option.Description ?? new Label(), r.Description);
                    return new UpdateOptionValueResponse();
                case DeleteOptionValueRequest r:
                    var options = Options(r).Options;
                    options.Remove(options.First(o => o.Value == r.Value));
                    return new DeleteOptionValueResponse();
                case OrderOptionRequest r:
                    var ordered = Options(r);
                    var sorted = r.Values.Select(v => ordered.Options.First(o => o.Value == v)).Concat(ordered.Options.Where(o => !r.Values.Contains(o.Value ?? -1))).ToList();
                    ordered.Options.Clear();
                    foreach (var o in sorted) ordered.Options.Add(o);
                    return new OrderOptionResponse();
                case InsertStatusValueRequest r:
                    var status = (StatusAttributeMetadata)Attribute(r.EntityLogicalName, "statuscode");
                    status.OptionSet.Options.Add(new StatusOptionMetadata(r.Value.Value, r.StateCode) { Label = r.Label, Description = r.Description });
                    return new InsertStatusValueResponse();
                case UpdateStateValueRequest r:
                    var state = ((StateAttributeMetadata)Attribute(r.EntityLogicalName, "statecode")).OptionSet.Options.First(o => o.Value == r.Value);
                    state.Label = Merge(state.Label, r.Label);
                    return new UpdateStateValueResponse();
                case CreateOneToManyRequest r:
                    return CreateLookup(r, r.Lookup, new[] { r.OneToManyRelationship });
                case CreateCustomerRelationshipsRequest r:
                    return CreateLookup(r, r.Lookup, r.OneToManyRelationships);
                case CreateManyToManyRequest r:
                    var many = r.ManyToManyRelationship;
                    Fresh(many, false);
                    Reflect.Set(many, "IsCustomRelationship", true);
                    Reflect.Set(many, "IntersectEntityName", r.IntersectEntitySchemaName.ToLowerInvariant());
                    Relationships.Add(many);
                    InSolution(r, 10, many.MetadataId.Value);
                    return new CreateManyToManyResponse();
                case UpdateRelationshipRequest r:
                    var index = Relationships.FindIndex(x => x.SchemaName == r.Relationship.SchemaName);
                    Relationships[index] = r.Relationship;
                    return new UpdateRelationshipResponse();
                case DeleteRelationshipRequest r:
                    foreach (var o in Relationships.OfType<OneToManyRelationshipMetadata>().Where(x => x.SchemaName == r.Name).ToList())
                        if (Entities.TryGetValue(o.ReferencingEntity, out var referencing))
                            Reflect.Set(referencing, "Attributes", referencing.Attributes.Where(a => a.LogicalName != o.ReferencingAttribute).ToArray());
                    Relationships.RemoveAll(x => x.SchemaName == r.Name);
                    return new DeleteRelationshipResponse();
                case CreateEntityKeyRequest r:
                    var key = r.EntityKey;
                    Fresh(key, false);
                    key.LogicalName = key.SchemaName.ToLowerInvariant();
                    Reflect.Set(key, "EntityKeyIndexStatus", EntityKeyIndexStatus.Active);
                    var table = Entity(r.EntityName);
                    Reflect.Set(table, "Keys", table.Keys.Concat(new[] { key }).ToArray());
                    InSolution(r, 14, key.MetadataId.Value);
                    return new CreateEntityKeyResponse();
                case DeleteEntityKeyRequest r:
                    var owner = Entity(r.EntityLogicalName);
                    Reflect.Set(owner, "Keys", owner.Keys.Where(k => k.LogicalName != r.Name).ToArray());
                    return new DeleteEntityKeyResponse();
                case ReactivateEntityKeyRequest r:
                    Reflect.Set(Entity(r.EntityLogicalName).Keys.First(k => k.LogicalName == r.EntityKeyLogicalName), "EntityKeyIndexStatus", EntityKeyIndexStatus.Active);
                    return new ReactivateEntityKeyResponse();
                default:
                    throw new NotSupportedException($"The fake doesn't handle {request.RequestName}");
            }
        }

        private OrganizationResponse CreateLookup(OrganizationRequest request, LookupAttributeMetadata lookup, OneToManyRelationshipMetadata[] relationships)
        {
            var referencing = Entity(relationships[0].ReferencingEntity);
            Reflect.Set(lookup, "Targets", relationships.Select(r => r.ReferencedEntity).ToArray());
            AddAttribute(referencing, lookup);
            InSolution(request, 2, lookup.MetadataId.Value);
            foreach (var r in relationships)
            {
                Fresh(r, false);
                Reflect.Set(r, "IsCustomRelationship", true);
                r.ReferencingAttribute = lookup.LogicalName;
                if (r.CascadeConfiguration == null) r.CascadeConfiguration = new CascadeConfiguration { Delete = CascadeType.RemoveLink, Assign = CascadeType.NoCascade };
                Relationships.Add(r);
                InSolution(request, 10, r.MetadataId.Value);
            }

            return new CreateOneToManyResponse();
        }

        /// <summary>The options a request is about: a global choice by name, or a column's</summary>
        private OptionSetMetadata Options(OrganizationRequest r)
        {
            if (r.Parameters.TryGetValue("OptionSetName", out var name) && name is string choice) return Choices[choice];
            var attribute = Attribute((string)r["EntityLogicalName"], (string)r["AttributeLogicalName"]);
            return (attribute as PicklistAttributeMetadata)?.OptionSet ?? (attribute as MultiSelectPicklistAttributeMetadata)?.OptionSet ?? (OptionSetMetadata)((EnumAttributeMetadata)attribute).OptionSet;
        }

        /// <summary>A yes/no column's two labels</summary>
        private bool TryBoolean(UpdateOptionValueRequest r)
        {
            if (r.EntityLogicalName == null || !(Attribute(r.EntityLogicalName, r.AttributeLogicalName) is BooleanAttributeMetadata b)) return false;
            var option = r.Value == 1 ? b.OptionSet.TrueOption : b.OptionSet.FalseOption;
            option.Label = Merge(option.Label, r.Label);
            return true;
        }
    }
}
