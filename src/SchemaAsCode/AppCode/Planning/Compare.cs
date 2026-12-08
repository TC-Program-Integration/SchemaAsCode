using SchemaAsCode.AppCode.Model;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace SchemaAsCode.AppCode.Planning
{
    /// <summary>Field-by-field comparison of what the file wants with what the environment has</summary>
    internal sealed class Compare
    {
        private readonly List<FieldChange> fields = new List<FieldChange>();
        private readonly List<string> signature = new List<string>();
        private readonly IReadOnlyList<int> languages;

        public Compare(IReadOnlyList<int> languages)
        {
            this.languages = languages;
        }

        public List<FieldChange> Fields => fields;

        public string Signature => string.Join("|", signature);

        /// <summary>Labels: only the schema's languages count. An unset wanted label never differs</summary>
        public Compare Label(string field, Labels actual, Labels wanted)
        {
            signature.Add($"{field}={Show(actual)}");
            if (wanted == null || wanted.IsEmpty) return this;
            if (!Labels.Covers(actual, Only(wanted))) fields.Add(new FieldChange(field, Show(actual), Show(wanted)));
            return this;
        }

        public Compare Value<T>(string field, T actual, T wanted)
        {
            signature.Add($"{field}={Text(actual)}");
            if (!Equals(actual, wanted)) fields.Add(new FieldChange(field, Text(actual), Text(wanted)));
            return this;
        }

        /// <summary>A value the environment decides: it stays in the signature, but never becomes a change</summary>
        public Compare Decided<T>(string field, T actual)
        {
            signature.Add($"{field}={Text(actual)}");
            return this;
        }

        /// <summary>A value the file may leave unset: unset means "keep what is there"</summary>
        public Compare Optional<T>(string field, T? actual, T? wanted) where T : struct
        {
            signature.Add($"{field}={Text(actual)}");
            if (wanted.HasValue && !Equals(actual, wanted)) fields.Add(new FieldChange(field, Text(actual), Text(wanted)));
            return this;
        }

        /// <summary>A number compared with a small tolerance (Dataverse stores min and max as doubles)</summary>
        public Compare Number(string field, double? actual, double? wanted)
        {
            signature.Add($"{field}={Text(actual)}");
            if (wanted.HasValue && (!actual.HasValue || Math.Abs(actual.Value - wanted.Value) > 1e-9))
                fields.Add(new FieldChange(field, Text(actual), Text(wanted)));
            return this;
        }

        private Labels Only(Labels wanted)
        {
            var only = new Labels();
            foreach (var lcid in languages) only[lcid] = wanted[lcid];
            return only;
        }

        private string Show(Labels labels) =>
            labels == null ? null : string.Join(" / ", languages.Select(l => labels[l] ?? "-"));

        internal static string Text(object value)
        {
            if (value == null) return null;
            if (value is bool b) return b ? "yes" : "no";
            if (value is double d) return d.ToString(CultureInfo.InvariantCulture);
            return Convert.ToString(value, CultureInfo.InvariantCulture);
        }
    }

    /// <summary>Signatures of definitions the planner treats as one block (options, keys)</summary>
    internal static class Signatures
    {
        public static string Options(IEnumerable<OptionDef> options) =>
            string.Join(",", (options ?? Enumerable.Empty<OptionDef>()).Select(o => $"{o.Value}:{o.Label}:{o.Description}"));

        public static string Key(KeyDef key) =>
            key == null ? "none" : $"{key.SchemaName}:{string.Join("+", key.Columns)}:{key.Display}:{key.IndexStatus}";
    }
}
