using Microsoft.Xrm.Sdk;
using Microsoft.Xrm.Sdk.Query;
using SchemaAsCode.AppCode.Model;
using SchemaAsCode.AppCode.Planning;
using System;
using System.Linq;
using System.Security;
using System.ServiceModel;

namespace SchemaAsCode.AppCode.Applying
{
    /// <summary>
    /// How much data a delete would remove, read live from the environment just before asking and
    /// again just before deleting. Never a cached figure
    /// </summary>
    public sealed class DataChecks
    {
        private readonly IOrganizationService service;
        private readonly EnvironmentSnapshot environment;

        public DataChecks(IOrganizationService service, EnvironmentSnapshot environment)
        {
            this.service = service;
            this.environment = environment;
        }

        /// <summary>"no data", "12 rows", "50,000+ rows", or why it couldn't be counted</summary>
        public string Describe(SchemaChange change)
        {
            try
            {
                var count = Count(change);
                if (count == null) return "no data to count";
                if (count < 0) return "50,000+ rows";
                return count == 0 ? "no data" : $"{count:N0} row{(count == 1 ? string.Empty : "s")}";
            }
            catch (Exception error)
            {
                return $"couldn't be counted: {error.Message}";
            }
        }

        /// <summary>Rows that hold data the delete removes; -1 when over the aggregate limit, null when it removes none</summary>
        public int? Count(SchemaChange change)
        {
            switch (change.Kind)
            {
                case ChangeKind.DeleteTable:
                    return Rows(((TableDef)change.Actual).LogicalName, ((TableDef)change.Actual).PrimaryId, null);
                case ChangeKind.DeleteColumn:
                    var column = (ColumnDef)change.Actual;
                    return Rows(change.Table, environment.Table(change.Table)?.PrimaryId, $"<condition attribute='{Esc(column.LogicalName)}' operator='not-null' />");
                case ChangeKind.DeleteOption:
                case ChangeKind.DeleteStatusReason:
                    return OptionRows(change);
                default:
                    return null;
            }
        }

        private int? OptionRows(SchemaChange change)
        {
            var value = change.OptionValue ?? 0;
            var owner = change.OptionOwner ?? string.Empty;
            var parts = owner.Split('/');
            if (parts.Length >= 2)
            {
                var table = environment.Table(parts[0]);
                var column = parts[1];
                var multi = table?.Columns.FirstOrDefault(c => c.LogicalName == column)?.Type == "multiChoice";
                return Rows(parts[0], table?.PrimaryId, Condition(column, value, multi));
            }

            // A global choice: every column of the tables read that uses it
            var total = 0;
            foreach (var table in environment.Tables.Values)
                foreach (var column in table.Columns.Where(c => string.Equals(c.GlobalChoice, owner, StringComparison.OrdinalIgnoreCase)))
                {
                    var rows = Rows(table.LogicalName, table.PrimaryId, Condition(column.LogicalName, value, column.Type == "multiChoice"));
                    if (rows < 0) return -1;
                    total += rows ?? 0;
                }

            return total;
        }

        private static string Condition(string column, int value, bool multi) => multi
            ? $"<condition attribute='{Esc(column)}' operator='contain-values'><value>{value}</value></condition>"
            : $"<condition attribute='{Esc(column)}' operator='eq' value='{value}' />";

        private int? Rows(string table, string primaryId, string condition)
        {
            if (table == null || primaryId == null) return null;
            var fetch = $"<fetch aggregate='true'><entity name='{Esc(table)}'><attribute name='{Esc(primaryId)}' alias='n' aggregate='count' />"
                        + (condition == null ? string.Empty : $"<filter>{condition}</filter>")
                        + "</entity></fetch>";
            try
            {
                var row = service.RetrieveMultiple(new FetchExpression(fetch)).Entities.FirstOrDefault();
                return (int?)(row?.GetAttributeValue<AliasedValue>("n")?.Value) ?? 0;
            }
            catch (FaultException<OrganizationServiceFault> fault) when ((fault.Detail?.Message ?? fault.Message ?? string.Empty).IndexOf("AggregateQueryRecordLimit", StringComparison.OrdinalIgnoreCase) >= 0 || fault.Detail?.ErrorCode == unchecked((int)0x8004E023))
            {
                return -1;
            }
        }

        private static string Esc(string value) => SecurityElement.Escape(value ?? string.Empty);
    }
}
