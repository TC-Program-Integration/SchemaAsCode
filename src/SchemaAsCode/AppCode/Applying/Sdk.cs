using Microsoft.Xrm.Sdk;
using Microsoft.Xrm.Sdk.Metadata;
using SchemaAsCode.AppCode.Model;
using System.Linq;

namespace SchemaAsCode.AppCode.Applying
{
    /// <summary>Model values in their SDK form</summary>
    internal static class Sdk
    {
        public static Label Label(Labels labels)
        {
            if (labels == null || labels.IsEmpty) return null;
            var langs = labels.Languages.ToList();
            var label = new Label(labels[langs[0]], langs[0]);
            foreach (var lcid in langs.Skip(1)) label.LocalizedLabels.Add(new LocalizedLabel(labels[lcid], lcid));
            return label;
        }

        public static AttributeRequiredLevelManagedProperty Required(string required)
        {
            switch (required)
            {
                case "required": return new AttributeRequiredLevelManagedProperty(AttributeRequiredLevel.ApplicationRequired);
                case "recommended": return new AttributeRequiredLevelManagedProperty(AttributeRequiredLevel.Recommended);
                default: return new AttributeRequiredLevelManagedProperty(AttributeRequiredLevel.None);
            }
        }

        public static StringFormatName TextFormat(string format)
        {
            switch (format)
            {
                case "email": return StringFormatName.Email;
                case "url": return StringFormatName.Url;
                case "phone": return StringFormatName.Phone;
                case "textArea": return StringFormatName.TextArea;
                default: return StringFormatName.Text;
            }
        }

        public static DateTimeBehavior Behavior(string behavior)
        {
            switch (behavior)
            {
                case "dateOnly": return DateTimeBehavior.DateOnly;
                case "timeZoneIndependent": return DateTimeBehavior.TimeZoneIndependent;
                default: return DateTimeBehavior.UserLocal;
            }
        }

        /// <summary>
        /// The cascades of a relationship: remove the link, refuse the delete, or (parental) follow
        /// the parent in every operation. Values Dataverse documents for each; confirmed in acceptance
        /// </summary>
        public static CascadeConfiguration Cascade(string cascade)
        {
            if (cascade == "parental")
                return new CascadeConfiguration
                {
                    Assign = CascadeType.Cascade,
                    Delete = CascadeType.Cascade,
                    Merge = CascadeType.Cascade,
                    Reparent = CascadeType.Cascade,
                    Share = CascadeType.Cascade,
                    Unshare = CascadeType.Cascade
                };
            return new CascadeConfiguration
            {
                Assign = CascadeType.NoCascade,
                Delete = cascade == "restrict" ? CascadeType.Restrict : CascadeType.RemoveLink,
                Merge = CascadeType.NoCascade,
                Reparent = CascadeType.NoCascade,
                Share = CascadeType.NoCascade,
                Unshare = CascadeType.NoCascade
            };
        }

        public static AssociatedMenuConfiguration Menu(Labels label) => new AssociatedMenuConfiguration
        {
            Behavior = label == null || label.IsEmpty ? AssociatedMenuBehavior.UseCollectionName : AssociatedMenuBehavior.UseLabel,
            Group = AssociatedMenuGroup.Details,
            Label = Label(label),
            Order = 10000
        };

        public static BooleanManagedProperty Flag(bool value) => new BooleanManagedProperty(value);
    }
}
