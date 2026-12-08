using Microsoft.Crm.Sdk.Messages;
using Microsoft.Xrm.Sdk;
using Microsoft.Xrm.Sdk.Messages;
using Microsoft.Xrm.Sdk.Metadata;
using System;
using System.Collections.Generic;
using System.Linq;

namespace SchemaChecks
{
    internal sealed partial class FakeService
    {
        /// <summary>Properties an update never copies: identity, and options (changed through their own requests)</summary>
        private static readonly HashSet<string> Fixed = new HashSet<string> { "MetadataId", "LogicalName", "SchemaName", "EntityLogicalName", "OptionSet", "ExtensionData", "HasChanged", "IntroducedVersion", "Targets" };

        private OrganizationResponse Handle(OrganizationRequest request)
        {
            switch (request)
            {
                case RetrieveEntityRequest r:
                    var entity = r.MetadataId != Guid.Empty ? Entities.Values.FirstOrDefault(e => e.MetadataId == r.MetadataId) : Entities.TryGetValue(r.LogicalName ?? string.Empty, out var found) ? found : null;
                    if (entity == null) throw Fault(unchecked((int)0x80040217), $"Could not find entity {r.LogicalName ?? r.MetadataId.ToString()}");
                    return Response(new RetrieveEntityResponse(), "EntityMetadata", WithRelationships(entity));
                case RetrieveAttributeRequest r:
                    return Response(new RetrieveAttributeResponse(), "AttributeMetadata", Clone(Attribute(r.EntityLogicalName, r.LogicalName)));
                case RetrieveOptionSetRequest r:
                    var set = r.MetadataId != Guid.Empty ? Choices.Values.FirstOrDefault(c => c.MetadataId == r.MetadataId) : Choices.TryGetValue(r.Name ?? string.Empty, out var c2) ? c2 : null;
                    if (set == null) throw Fault(unchecked((int)0x80040217), $"Could not find optionset {r.Name}");
                    return Response(new RetrieveOptionSetResponse(), "OptionSetMetadata", Clone(set));
                case RetrieveRelationshipRequest r:
                    return Response(new RetrieveRelationshipResponse(), "RelationshipMetadata", Clone(Relationships.First(x => x.SchemaName == r.Name)));
                case RetrieveProvisionedLanguagesRequest _:
                    return Response(new RetrieveProvisionedLanguagesResponse(), "RetrieveProvisionedLanguages", Languages.ToArray());
                case CanBeReferencedRequest _:
                    return Response(new CanBeReferencedResponse(), "CanBeReferenced", true);
                case CanBeReferencingRequest _:
                    return Response(new CanBeReferencingResponse(), "CanBeReferencing", true);
                case CanManyToManyRequest _:
                    return Response(new CanManyToManyResponse(), "CanManyToMany", true);
                case CreateRequest r:
                    var solution = r.Target;
                    solution.Id = Guid.NewGuid();
                    solution["publishername"] = Publisher.GetAttributeValue<string>("uniquename");
                    solution["ismanaged"] = false;
                    Solutions.Add(solution);
                    return Response(new CreateResponse(), "id", solution.Id);
                case UpdateRequest r:
                    Solutions.First(s => s.Id == r.Target.Id)["description"] = r.Target["description"];
                    return new UpdateResponse();
                case AddSolutionComponentRequest r:
                    AddComponent(r.SolutionUniqueName, r.ComponentType, r.ComponentId, r.DoNotIncludeSubcomponents ? 1 : 0);
                    return new AddSolutionComponentResponse();
                case RemoveSolutionComponentRequest r:
                    var target = Solutions.First(s => string.Equals(s.GetAttributeValue<string>("uniquename"), r.SolutionUniqueName, StringComparison.OrdinalIgnoreCase));
                    Components.RemoveAll(x => x.GetAttributeValue<Guid>("solutionid") == target.Id && x.GetAttributeValue<Guid>("objectid") == r.ComponentId);
                    return new RemoveSolutionComponentResponse();
                case CreateEntityRequest r:
                    if (Entities.ContainsKey(r.Entity.SchemaName.ToLowerInvariant())) throw Fault(unchecked((int)0x80044363), "A table with this name already exists");
                    r.Entity.HasNotes = r.HasNotes;
                    r.Entity.HasActivities = r.HasActivities;
                    var created = AddEntity(r.Entity, r.PrimaryAttribute);
                    InSolution(r, 1, created.MetadataId.Value);
                    return new CreateEntityResponse();
                case UpdateEntityRequest r:
                    var stored = Entity(r.Entity.LogicalName);
                    Copy(r.Entity, stored, "Attributes", "Keys", "ManyToOneRelationships", "OneToManyRelationships", "ManyToManyRelationships", "Privileges", "OwnershipType", "IsActivity", "ObjectTypeCode");
                    if (r.HasNotes == true) stored.HasNotes = true;
                    if (r.HasActivities == true) stored.HasActivities = true;
                    InSolution(r, 1, stored.MetadataId.Value);
                    return new UpdateEntityResponse();
                case CreateAttributeRequest r:
                    var attribute = AddAttribute(Entity(r.EntityName), r.Attribute);
                    InSolution(r, 2, attribute.MetadataId.Value);
                    return new CreateAttributeResponse();
                case UpdateAttributeRequest r:
                    var current = Attribute(r.EntityName, r.Attribute.LogicalName);
                    if (current.GetType() != r.Attribute.GetType()) throw Fault(-2147192829, "The attribute type can't change");
                    var searchable = current.IsValidForAdvancedFind; // Dataverse ignores a change of searchable for files and images
                    Copy(r.Attribute, current, "AttributeOf", "AttributeType", "AttributeTypeName", "IsCustomAttribute", "IsPrimaryId", "IsPrimaryName");
                    if (current is FileAttributeMetadata || current is ImageAttributeMetadata) current.IsValidForAdvancedFind = searchable;
                    InSolution(r, 2, current.MetadataId.Value);
                    return new UpdateAttributeResponse();
                case DeleteAttributeRequest r:
                    var table = Entity(r.EntityLogicalName);
                    Reflect.Set(table, "Attributes", table.Attributes.Where(a => a.LogicalName != r.LogicalName && a.AttributeOf != r.LogicalName).ToArray());
                    return new DeleteAttributeResponse();
                case DeleteEntityRequest r:
                    Entities.Remove(r.LogicalName);
                    Relationships.RemoveAll(x => x is OneToManyRelationshipMetadata o && (o.ReferencingEntity == r.LogicalName || o.ReferencedEntity == r.LogicalName));
                    return new DeleteEntityResponse();
                case PublishXmlRequest _:
                    return new PublishXmlResponse();
                default:
                    return HandleMore(request);
            }
        }

        /// <summary>Copies every settable public property an update can change, except the ones named</summary>
        private static void Copy(object from, object to, params string[] except)
        {
            foreach (var property in from.GetType().GetProperties().Where(p => p.CanRead && p.GetSetMethod() != null && !Fixed.Contains(p.Name) && !except.Contains(p.Name)))
            {
                var value = property.GetValue(from);
                if (value == null) continue;
                if (value is Label label && to.GetType().GetProperty(property.Name)?.GetValue(to) is Label old) value = Merge(old, label);
                property.SetValue(to, value);
            }
        }

        /// <summary>MergeLabels: the languages sent replace theirs; the others stay</summary>
        private static Label Merge(Label old, Label sent)
        {
            var merged = new Label();
            foreach (var l in old.LocalizedLabels.Where(o => sent.LocalizedLabels.All(s => s.LanguageCode != o.LanguageCode))) merged.LocalizedLabels.Add(l);
            foreach (var l in sent.LocalizedLabels) merged.LocalizedLabels.Add(l);
            merged.UserLocalizedLabel = merged.LocalizedLabels.FirstOrDefault();
            return merged;
        }
    }
}
