using Microsoft.Xrm.Sdk;
using Microsoft.Xrm.Sdk.Messages;
using SchemaAsCode.AppCode.Model;
using SchemaAsCode.AppCode.Planning;
using System;
using System.Collections.Generic;
using System.Linq;
using System.ServiceModel;
using System.Threading;

namespace SchemaAsCode.AppCode.Applying
{
    /// <summary>What happened to one change</summary>
    public sealed class ApplyLine
    {
        public SchemaChange Change { get; set; }

        /// <summary>OK, FAILED or SKIPPED</summary>
        public string Outcome { get; set; }

        public string Message { get; set; }
    }

    /// <summary>
    /// Applies ticked changes one request at a time, in the ChangeKind order: creates, then
    /// updates, then a publish, then confirmed deletes and a second publish. A failure skips the
    /// changes that wait for it; the others go on. Never throws: every outcome is a line
    /// </summary>
    public sealed class SchemaApplier
    {
        private static readonly TimeSpan[] Backoff = { TimeSpan.FromSeconds(5), TimeSpan.FromSeconds(15), TimeSpan.FromSeconds(30) };
        private readonly IOrganizationService service;
        private readonly SchemaModel schema;
        private readonly RequestBuilder builder;
        private readonly Action<string> report;

        public SchemaApplier(IOrganizationService service, SchemaModel schema, EnvironmentSnapshot environment, Action<string> report = null)
        {
            this.service = service;
            this.schema = schema;
            builder = new RequestBuilder(schema, environment);
            this.report = report ?? (_ => { });
        }

        /// <summary>Waits between retries; the checks replace it to run instantly</summary>
        public Action<TimeSpan> Sleep { get; set; } = Thread.Sleep;

        public List<ApplyLine> Lines { get; } = new List<ApplyLine>();

        public string PublishError { get; private set; }

        public List<ApplyLine> Apply(IEnumerable<SchemaChange> ticked)
        {
            var changes = ticked.OrderBy(c => c.Kind).ToList();
            var failed = new HashSet<string>();
            var touched = new Publisher();
            foreach (var change in changes.Where(c => !c.IsDelete)) Run(change, failed, touched);
            Publish(touched);

            var deletes = changes.Where(c => c.IsDelete).ToList();
            if (deletes.Count == 0) return Lines;
            var deleted = new Publisher();
            foreach (var change in deletes) Run(change, failed, deleted);
            Publish(deleted);
            return Lines;
        }

        /// <summary>Publishes again what a push touched, for when its publish failed</summary>
        public void PublishAgain(IEnumerable<SchemaChange> changes)
        {
            var touched = new Publisher();
            foreach (var change in changes) touched.Add(change, schema);
            Publish(touched);
        }

        private void Run(SchemaChange change, HashSet<string> failed, Publisher touched)
        {
            var waitsFor = change.Prerequisites.FirstOrDefault(failed.Contains);
            if (waitsFor != null)
            {
                Lines.Add(new ApplyLine { Change = change, Outcome = "SKIPPED", Message = $"It waits for {waitsFor}, which didn't go through." });
                failed.Add(change.Id);
                return;
            }

            report($"{change.Kind} {change.Name}...");
            try
            {
                foreach (var request in Requests(change)) Execute(request);
                Lines.Add(new ApplyLine { Change = change, Outcome = "OK", Message = change.Describe() });
                touched.Add(change, schema);
            }
            catch (Exception error)
            {
                failed.Add(change.Id);
                Lines.Add(new ApplyLine { Change = change, Outcome = "FAILED", Message = ErrorReport.OneLine(error) });
            }
        }

        private IEnumerable<OrganizationRequest> Requests(SchemaChange change)
        {
            var read = UpdateBuilder.Retrieve(change);
            if (read != null) return UpdateBuilder.Build(change, Execute(read), schema.Project.SolutionUniqueName);
            if (change.Kind == ChangeKind.RecreateKey) return RecreateKey(change);
            return new[] { builder.Build(change) };
        }

        /// <summary>Deletes the key, waits until Dataverse has removed it, then makes it again</summary>
        private IEnumerable<OrganizationRequest> RecreateKey(SchemaChange change)
        {
            var requests = builder.RecreateKey(change);
            Execute(requests[0]);
            var name = ((KeyDef)change.Actual).LogicalName;
            for (var attempt = 0; attempt < 24; attempt++)
            {
                var entity = (RetrieveEntityResponse)Execute(new RetrieveEntityRequest { LogicalName = change.Table, EntityFilters = Microsoft.Xrm.Sdk.Metadata.EntityFilters.Entity, RetrieveAsIfPublished = true });
                if (entity.EntityMetadata.Keys == null || entity.EntityMetadata.Keys.All(k => !string.Equals(k.LogicalName, name, StringComparison.OrdinalIgnoreCase))) break;
                Sleep(TimeSpan.FromSeconds(5));
            }

            return new[] { requests[1] };
        }

        /// <summary>Runs a request, waiting and retrying while another customization (an import, a publish) holds the lock</summary>
        private OrganizationResponse Execute(OrganizationRequest request)
        {
            for (var attempt = 0; ; attempt++)
            {
                try
                {
                    return service.Execute(request);
                }
                catch (FaultException<OrganizationServiceFault> fault) when (attempt < Backoff.Length && IsBusy(fault))
                {
                    report($"Dataverse is busy with another customization; trying again in {Backoff[attempt].TotalSeconds:0} s...");
                    Sleep(Backoff[attempt]);
                }
            }
        }

        private void Publish(Publisher touched)
        {
            var xml = touched.Xml();
            if (xml == null) return;
            report("Publishing...");
            try
            {
                Execute(new Microsoft.Crm.Sdk.Messages.PublishXmlRequest { ParameterXml = xml });
            }
            catch (Exception error)
            {
                PublishError = $"The publish failed: {ErrorReport.OneLine(error)}. Settings > Publish again retries it.";
            }
        }

        /// <summary>
        /// Another import or publish is running. Matched by message until the code is pinned on a real
        /// environment (see the README)
        /// </summary>
        internal static bool IsBusy(FaultException<OrganizationServiceFault> fault)
        {
            var message = fault.Detail?.Message ?? fault.Message ?? string.Empty;
            return message.IndexOf("another", StringComparison.OrdinalIgnoreCase) >= 0
                && (message.IndexOf("in progress", StringComparison.OrdinalIgnoreCase) >= 0 || message.IndexOf("customization", StringComparison.OrdinalIgnoreCase) >= 0);
        }
    }
}
