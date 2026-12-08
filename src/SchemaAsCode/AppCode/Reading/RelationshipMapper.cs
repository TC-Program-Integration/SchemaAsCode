using Microsoft.Xrm.Sdk.Metadata;
using SchemaAsCode.AppCode.Model;

namespace SchemaAsCode.AppCode.Reading
{
    /// <summary>Relationships read from the environment</summary>
    internal static class RelationshipMapper
    {
        public static RelationshipDef OneToMany(OneToManyRelationshipMetadata r) => new RelationshipDef
        {
            Kind = "oneToMany",
            SchemaName = r.SchemaName,
            Referenced = r.ReferencedEntity,
            Referencing = r.ReferencingEntity,
            Lookup = new ColumnDef { LogicalName = r.ReferencingAttribute, Type = "lookup" },
            Cascade = Cascade(r.CascadeConfiguration),
            Menu = MetadataMapper.Labels(r.AssociatedMenuConfiguration?.Label),
            Facts = MetadataMapper.Facts(r, r.IsManaged, r.IsCustomizable, r.IsCustomRelationship)
        };

        public static RelationshipDef ManyToMany(ManyToManyRelationshipMetadata r) => new RelationshipDef
        {
            Kind = "manyToMany",
            SchemaName = r.SchemaName,
            Intersect = r.IntersectEntityName,
            TableA = r.Entity1LogicalName,
            TableB = r.Entity2LogicalName,
            MenuA = MetadataMapper.Labels(r.Entity1AssociatedMenuConfiguration?.Label),
            MenuB = MetadataMapper.Labels(r.Entity2AssociatedMenuConfiguration?.Label),
            Facts = MetadataMapper.Facts(r, r.IsManaged, r.IsCustomizable, r.IsCustomRelationship)
        };

        /// <summary>The DSL's cascade for a relationship: parental when deletes and assigns cascade, restrict, or remove link</summary>
        public static string Cascade(CascadeConfiguration c)
        {
            if (c == null) return "removeLink";
            if (c.Delete == CascadeType.Cascade && c.Assign == CascadeType.Cascade) return "parental";
            if (c.Delete == CascadeType.Restrict) return "restrict";
            return "removeLink";
        }
    }
}
