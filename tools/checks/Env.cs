using Microsoft.Xrm.Sdk;
using Microsoft.Xrm.Sdk.Metadata;
using SchemaAsCode.AppCode.Applying;
using SchemaAsCode.AppCode.Contract;
using SchemaAsCode.AppCode.Model;
using SchemaAsCode.AppCode.Planning;
using SchemaAsCode.AppCode.Reading;
using System;
using System.Collections.Generic;
using System.Linq;

namespace SchemaChecks
{
    /// <summary>A fake environment ready for the full or minimal fixture, and helpers to plan and push against it</summary>
    internal sealed class Env
    {
        public Env(string publisher, string prefix, int optionPrefix)
        {
            Service = new FakeService(publisher, prefix, optionPrefix);
            foreach (var name in new[] { "SystemUser", "Account", "Contact", "Team" })
                Service.AddEntity(new EntityMetadata { SchemaName = name, OwnershipType = OwnershipTypes.OrganizationOwned }, new StringAttributeMetadata { SchemaName = name == "SystemUser" ? "FullName" : "Name", MaxLength = 100 }, false, true);
        }

        public FakeService Service { get; }

        /// <summary>The environment of full.json: its publisher, and the existing choice it uses</summary>
        public static Env Full()
        {
            var env = new Env("FullTestPublisher", "ft", 12345);
            var region = new OptionSetMetadata { Name = "ft_region", IsGlobal = true, OptionSetType = OptionSetType.Picklist, DisplayName = new Label("Region", 1033) };
            region.Options.Add(new OptionMetadata(new Label("North", 1033), 1));
            env.Service.Execute(new Microsoft.Xrm.Sdk.Messages.CreateOptionSetRequest { OptionSet = region });
            return env;
        }

        public static Env Minimal() => new Env("MyPublisher", "pidev", 10000);

        public EnvironmentSnapshot Read(SchemaModel schema) => new MetadataReader(Service).Read(schema);

        public List<SchemaChange> Plan(SchemaModel schema) => SchemaPlanner.Plan(schema, Read(schema));

        /// <summary>Plans and pushes what is ticked by default (plus the changes given), returns the lines</summary>
        public List<ApplyLine> Push(SchemaModel schema, Func<SchemaChange, bool> alsoTick = null)
        {
            var snapshot = Read(schema);
            var plan = SchemaPlanner.Plan(schema, snapshot);
            var ticked = plan.Where(c => c.TickedByDefault || (alsoTick != null && c.CanTick && alsoTick(c))).ToList();
            var applier = new SchemaApplier(Service, schema, snapshot) { Sleep = _ => { } };
            return applier.Apply(ticked);
        }

        public static SchemaModel Schema(string fixture, Func<string, string> edit = null)
        {
            var text = Checks.Fixture(fixture);
            var file = SchemaFile.Parse(edit == null ? text : edit(text));
            if (file.Problems.Count > 0) throw new InvalidOperationException(string.Join("; ", file.Problems));
            return file.Model;
        }

        public static string Show(IEnumerable<SchemaChange> changes) => string.Join("\n      ", changes.Select(c => $"{c.State} {c.Kind} {c.Path} {c.Describe()}"));
    }
}
