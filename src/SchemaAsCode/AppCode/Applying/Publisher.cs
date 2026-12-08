using SchemaAsCode.AppCode.Model;
using SchemaAsCode.AppCode.Planning;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Security;

namespace SchemaAsCode.AppCode.Applying
{
    /// <summary>The tables and global choices a push touched, and the PublishXml parameter that publishes them</summary>
    public sealed class Publisher
    {
        private readonly HashSet<string> tables = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private readonly HashSet<string> choices = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        public void Add(SchemaChange change, SchemaModel schema)
        {
            switch (change.Kind)
            {
                case ChangeKind.CreateSolution:
                case ChangeKind.ClaimSolution:
                case ChangeKind.Adopt:
                case ChangeKind.RemoveFromSolution:
                    return;
                case ChangeKind.CreateChoice:
                case ChangeKind.UpdateChoice:
                case ChangeKind.DeleteChoice:
                    choices.Add(change.Path.Substring("choice:".Length));
                    return;
                case ChangeKind.DeleteTable:
                    return; // a deleted table has nothing left to publish
            }

            if (change.Table != null) tables.Add(change.Table);
            else if (change.OptionOwner != null && !change.OptionOwner.Contains("/")) choices.Add(change.OptionOwner);
            if (change.Desired is RelationshipDef r && r.Kind == "manyToMany")
                foreach (var t in new[] { r.TableA, r.TableB }.Where(t => schema.Tables.Any(s => string.Equals(s.LogicalName, t, StringComparison.OrdinalIgnoreCase))))
                    tables.Add(t);
        }

        /// <summary>The ParameterXml, or null when there is nothing to publish</summary>
        public string Xml()
        {
            if (tables.Count == 0 && choices.Count == 0) return null;
            var entities = string.Concat(tables.Select(t => t.ToLowerInvariant()).OrderBy(t => t, StringComparer.Ordinal).Select(t => $"<entity>{SecurityElement.Escape(t)}</entity>"));
            var optionsets = string.Concat(choices.Select(c => c.ToLowerInvariant()).OrderBy(c => c, StringComparer.Ordinal).Select(c => $"<optionset>{SecurityElement.Escape(c)}</optionset>"));
            return "<importexportxml>"
                   + (entities.Length > 0 ? $"<entities>{entities}</entities>" : string.Empty)
                   + (optionsets.Length > 0 ? $"<optionsets>{optionsets}</optionsets>" : string.Empty)
                   + "</importexportxml>";
        }
    }
}
