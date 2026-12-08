using Microsoft.Xrm.Sdk;
using Microsoft.Xrm.Sdk.Messages;
using SchemaAsCode.AppCode.Model;
using SchemaAsCode.AppCode.Planning;
using System.Collections.Generic;

namespace SchemaAsCode.AppCode.Applying
{
    /// <summary>
    /// Requests on options: of a global choice ("contoso_type"), of a local choice
    /// ("table/column"), status reasons ("table/statuscode/state") and state labels ("table/statecode")
    /// </summary>
    internal static class OptionRequests
    {
        public static OrganizationRequest Build(SchemaChange change, string solution)
        {
            var owner = Owner.Parse(change.OptionOwner);
            var option = change.Desired as OptionDef;
            var value = change.OptionValue ?? 0;
            switch (change.Kind)
            {
                case ChangeKind.AddOption:
                    return Target(new InsertOptionValueRequest { Value = value, Label = Sdk.Label(option.Label), Description = Sdk.Label(option.Description), SolutionUniqueName = solution }, owner);
                case ChangeKind.AddStatusReason:
                    return new InsertStatusValueRequest
                    {
                        EntityLogicalName = owner.Table,
                        AttributeLogicalName = "statuscode",
                        Value = value,
                        StateCode = owner.State,
                        Label = Sdk.Label(option.Label),
                        Description = Sdk.Label(option.Description),
                        SolutionUniqueName = solution
                    };
                case ChangeKind.UpdateOption:
                case ChangeKind.UpdateStatusReason:
                    return Target(new UpdateOptionValueRequest { Value = value, Label = Sdk.Label(option.Label), Description = Sdk.Label(option.Description), MergeLabels = true, SolutionUniqueName = solution }, owner);
                case ChangeKind.ReorderOptions:
                    return Target(new OrderOptionRequest { Values = ((List<int>)change.Desired).ToArray(), SolutionUniqueName = solution }, owner);
                case ChangeKind.UpdateStateLabel:
                    return new UpdateStateValueRequest { EntityLogicalName = owner.Table, AttributeLogicalName = "statecode", Value = value, Label = Sdk.Label((Labels)change.Desired), MergeLabels = true };
                case ChangeKind.DeleteOption:
                case ChangeKind.DeleteStatusReason:
                    return Target(new DeleteOptionValueRequest { Value = value, SolutionUniqueName = solution }, owner);
                default:
                    throw RequestBuilder.Unsupported(change);
            }
        }

        /// <summary>Sets the choice name, or the table and column, the request is about</summary>
        private static OrganizationRequest Target(OrganizationRequest request, Owner owner)
        {
            if (owner.Table == null) request["OptionSetName"] = owner.Choice;
            else
            {
                request["EntityLogicalName"] = owner.Table;
                request["AttributeLogicalName"] = owner.Column;
            }

            return request;
        }

        /// <summary>The OptionOwner of a change, taken apart</summary>
        internal sealed class Owner
        {
            public string Choice { get; private set; }

            public string Table { get; private set; }

            public string Column { get; private set; }

            public int State { get; private set; }

            public static Owner Parse(string text)
            {
                var parts = (text ?? string.Empty).Split('/');
                if (parts.Length == 1) return new Owner { Choice = parts[0] };
                return new Owner
                {
                    Table = parts[0],
                    Column = parts[1],
                    State = parts.Length > 2 && int.TryParse(parts[2], out var state) ? state : 0
                };
            }
        }
    }
}
