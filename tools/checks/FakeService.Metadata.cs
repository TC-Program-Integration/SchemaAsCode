using Microsoft.Crm.Sdk.Messages;
using Microsoft.Xrm.Sdk;
using Microsoft.Xrm.Sdk.Messages;
using Microsoft.Xrm.Sdk.Metadata;
using System;
using System.IO;
using System.Linq;
using System.Runtime.Serialization;

namespace SchemaChecks
{
    internal sealed partial class FakeService
    {
        private static readonly Type[] AttributeTypes = typeof(AttributeMetadata).Assembly.GetTypes()
            .Where(t => typeof(AttributeMetadata).IsAssignableFrom(t) || typeof(RelationshipMetadataBase).IsAssignableFrom(t) || typeof(OptionMetadata).IsAssignableFrom(t) || typeof(OptionSetMetadataBase).IsAssignableFrom(t))
            .Where(t => !t.IsAbstract).ToArray();

        /// <summary>A copy, as a real service returns: changing it changes nothing until it is sent back</summary>
        public static T Clone<T>(T value)
        {
            var serializer = new DataContractSerializer(typeof(T), AttributeTypes);
            using (var stream = new MemoryStream())
            {
                serializer.WriteObject(stream, value);
                stream.Position = 0;
                return (T)serializer.ReadObject(stream);
            }
        }

        /// <summary>Adds a table as Dataverse makes it: primary id and name, state, status, owner, created on</summary>
        public EntityMetadata AddEntity(EntityMetadata e, StringAttributeMetadata primary, bool custom = true, bool managed = false)
        {
            var logical = e.SchemaName.ToLowerInvariant();
            e.LogicalName = logical;
            Fresh(e, managed);
            Reflect.Set(e, "IsCustomEntity", custom);
            Reflect.Set(e, "ObjectTypeCode", NextTypeCode());
            Reflect.Set(e, "PrimaryIdAttribute", logical + "id");
            Reflect.Set(e, "PrimaryNameAttribute", primary.SchemaName.ToLowerInvariant());
            Reflect.Set(e, "Attributes", new AttributeMetadata[0]);
            Reflect.Set(e, "Keys", new EntityKeyMetadata[0]);
            if (e.EntitySetName == null) e.EntitySetName = logical + "s";
            if (e.HasNotes == null) e.HasNotes = false;
            if (e.HasActivities == null) e.HasActivities = false;
            Entities[logical] = e;
            AddAttribute(e, primary, custom, managed);
            Reflect.Set(primary, "IsPrimaryName", true);
            var id = new UniqueIdentifierAttributeMetadata { SchemaName = e.SchemaName + "Id" };
            AddAttribute(e, id, false, managed);
            Reflect.Set(id, "IsPrimaryId", true);
            var state = new StateAttributeMetadata { SchemaName = "statecode", OptionSet = new OptionSetMetadata() };
            state.OptionSet.Options.Add(new StateOptionMetadata { Value = 0, Label = new Label("Active", 1033), DefaultStatus = 1 });
            state.OptionSet.Options.Add(new StateOptionMetadata { Value = 1, Label = new Label("Inactive", 1033), DefaultStatus = 2 });
            AddAttribute(e, state, false, managed);
            var status = new StatusAttributeMetadata { SchemaName = "statuscode", OptionSet = new OptionSetMetadata() };
            status.OptionSet.Options.Add(new StatusOptionMetadata(1, 0) { Label = new Label("Active", 1033) });
            status.OptionSet.Options.Add(new StatusOptionMetadata(2, 1) { Label = new Label("Inactive", 1033) });
            AddAttribute(e, status, false, managed);
            AddAttribute(e, new DateTimeAttributeMetadata { SchemaName = "CreatedOn" }, false, managed);
            if (e.OwnershipType == OwnershipTypes.UserOwned) AddAttribute(e, new LookupAttributeMetadata { SchemaName = "OwnerId" }, false, managed);
            return e;
        }

        public AttributeMetadata AddAttribute(EntityMetadata e, AttributeMetadata a, bool custom = true, bool managed = false)
        {
            a.LogicalName = a.SchemaName.ToLowerInvariant();
            Fresh(a, managed);
            Reflect.Set(a, "EntityLogicalName", e.LogicalName);
            Reflect.Set(a, "IsCustomAttribute", custom);
            Reflect.Set(a, "AttributeTypeName", DisplayName(TypeName(a)));
            // Dataverse reports searchable false for files and images, whatever was sent
            var fileOrImage = a is FileAttributeMetadata || a is ImageAttributeMetadata;
            if (a.IsValidForAdvancedFind == null || fileOrImage) a.IsValidForAdvancedFind = new BooleanManagedProperty(!fileOrImage);
            if (a.IsAuditEnabled == null) a.IsAuditEnabled = new BooleanManagedProperty(true);
            if (a is DateTimeAttributeMetadata date) date.CanChangeDateTimeBehavior = new BooleanManagedProperty(date.DateTimeBehavior == null || date.DateTimeBehavior == DateTimeBehavior.UserLocal);
            if (a is PicklistAttributeMetadata p && p.OptionSet?.IsGlobal == true) p.OptionSet = Choices[p.OptionSet.Name];
            if (a is MultiSelectPicklistAttributeMetadata m && m.OptionSet?.IsGlobal == true) m.OptionSet = Choices[m.OptionSet.Name];
            Reflect.Set(e, "Attributes", e.Attributes.Concat(new[] { a }).ToArray());
            if (a is MoneyAttributeMetadata && !a.SchemaName.EndsWith("_Base", StringComparison.Ordinal))
            {
                var baseAmount = new MoneyAttributeMetadata { SchemaName = a.SchemaName + "_Base" };
                AddAttribute(e, baseAmount, custom, managed);
                Reflect.Set(baseAmount, "AttributeOf", a.LogicalName);
            }

            return a;
        }

        private static AttributeTypeDisplayName DisplayName(string name)
        {
            const System.Reflection.BindingFlags flags = System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static;
            var type = typeof(AttributeTypeDisplayName);
            return (AttributeTypeDisplayName)(type.GetField(name, flags)?.GetValue(null) ?? type.GetProperty(name, flags)?.GetValue(null));
        }

        private static void Fresh(MetadataBase m, bool managed)
        {
            if (m.MetadataId == null) m.MetadataId = Guid.NewGuid();
            Reflect.Set(m, "IsManaged", managed);
            var customizable = m.GetType().GetProperty("IsCustomizable");
            if (customizable != null && customizable.GetValue(m) == null) customizable.SetValue(m, new BooleanManagedProperty(true));
        }

        private static string TypeName(AttributeMetadata a)
        {
            switch (a)
            {
                case StringAttributeMetadata _: return "StringType";
                case MemoAttributeMetadata _: return "MemoType";
                case IntegerAttributeMetadata _: return "IntegerType";
                case BigIntAttributeMetadata _: return "BigIntType";
                case DecimalAttributeMetadata _: return "DecimalType";
                case MoneyAttributeMetadata _: return "MoneyType";
                case DoubleAttributeMetadata _: return "DoubleType";
                case BooleanAttributeMetadata _: return "BooleanType";
                case DateTimeAttributeMetadata _: return "DateTimeType";
                case StatusAttributeMetadata _: return "StatusType";
                case StateAttributeMetadata _: return "StateType";
                case PicklistAttributeMetadata _: return "PicklistType";
                case MultiSelectPicklistAttributeMetadata _: return "MultiSelectPicklistType";
                case LookupAttributeMetadata l: return l.Targets != null && l.Targets.Length == 2 && l.Targets.Contains("account") ? "CustomerType" : a.SchemaName == "OwnerId" ? "OwnerType" : "LookupType";
                case FileAttributeMetadata _: return "FileType";
                case ImageAttributeMetadata _: return "ImageType";
                case UniqueIdentifierAttributeMetadata _: return "UniqueidentifierType";
                default: return "VirtualType";
            }
        }

        private EntityMetadata Entity(string name) =>
            Entities.TryGetValue(name ?? string.Empty, out var e) ? e : throw Fault(unchecked((int)0x80040217), $"Could not find an entity with name {name}");

        private AttributeMetadata Attribute(string entity, string name) =>
            Entity(entity).Attributes.FirstOrDefault(a => string.Equals(a.LogicalName, name, StringComparison.OrdinalIgnoreCase))
            ?? throw Fault(unchecked((int)0x80040217), $"Could not find attribute {name} on {entity}");

        /// <summary>A copy of a table with its relationships, as RetrieveEntity returns it</summary>
        private EntityMetadata WithRelationships(EntityMetadata stored)
        {
            var copy = Clone(stored);
            Reflect.Set(copy, "ManyToOneRelationships", Relationships.OfType<OneToManyRelationshipMetadata>().Where(r => r.ReferencingEntity == stored.LogicalName).Select(Clone).ToArray());
            Reflect.Set(copy, "OneToManyRelationships", Relationships.OfType<OneToManyRelationshipMetadata>().Where(r => r.ReferencedEntity == stored.LogicalName).Select(Clone).ToArray());
            Reflect.Set(copy, "ManyToManyRelationships", Relationships.OfType<ManyToManyRelationshipMetadata>().Where(r => r.Entity1LogicalName == stored.LogicalName || r.Entity2LogicalName == stored.LogicalName).Select(Clone).ToArray());
            return copy;
        }

        private void InSolution(OrganizationRequest request, int type, Guid id)
        {
            if (request.Parameters.TryGetValue("SolutionUniqueName", out var name) && name is string solution && Solutions.Any(s => string.Equals(s.GetAttributeValue<string>("uniquename"), solution, StringComparison.OrdinalIgnoreCase)))
                AddComponent(solution, type, id, type == 1 ? 0 : 0);
        }

        private static OrganizationResponse Response(OrganizationResponse response, string key, object value)
        {
            response.Results[key] = value;
            return response;
        }

        private static string Describe(OrganizationRequest request)
        {
            string P(string key) => request.Parameters.TryGetValue(key, out var v) ? Convert.ToString(v) : null;
            switch (request)
            {
                case CreateEntityRequest r: return $"CreateEntity {r.Entity.SchemaName}";
                case CreateAttributeRequest r: return $"CreateAttribute {r.EntityName}.{r.Attribute.SchemaName}";
                case UpdateAttributeRequest r: return $"UpdateAttribute {r.EntityName}.{r.Attribute.LogicalName}";
                case UpdateEntityRequest r: return $"UpdateEntity {r.Entity.LogicalName}";
                case PublishXmlRequest r: return $"PublishXml {r.ParameterXml}";
                default: return $"{request.RequestName} {P("LogicalName") ?? P("Name") ?? P("EntityLogicalName") ?? P("EntityName") ?? P("OptionSetName") ?? string.Empty}".Trim();
            }
        }
    }
}
