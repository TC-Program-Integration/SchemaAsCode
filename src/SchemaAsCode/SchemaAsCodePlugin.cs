using System.ComponentModel.Composition;
using XrmToolBox.Extensibility;
using XrmToolBox.Extensibility.Interfaces;

namespace SchemaAsCode
{
    /// <summary>Entry point found by XrmToolBox</summary>
    [Export(typeof(IXrmToolBoxPlugin)),
        ExportMetadata("Name", "Schema as Code"),
        ExportMetadata("Description", "Create and update tables, columns, choices, relationships and keys from the dist/schema.json a TypeScript schema builds, in a development environment"),
        ExportMetadata("SmallImageBase64", "iVBORw0KGgoAAAANSUhEUgAAACAAAAAgCAYAAABzenr0AAAAAXNSR0IArs4c6QAAAARnQU1BAACxjwv8YQUAAAAJcEhZcwAADsMAAA7DAcdvqGQAAAGtSURBVFhH7VcxTsMwFO2WDe+gXqH3ac/goYgDdOYIzSkQC5MlFhiaIEjZSVeYiASlEVCj19TBsT8lJm5QpT7pqdL/9vuvdtP83+mswbgIGBfHjIsbxsUb40J6JjShjRqBqquKdxkXU2LTtohaXf2b3xOLtk3UDGBgSCTb4hAGIiLRFmMYsH5wg3Aq41kmF++fcpI+m5tqc5IWGtCCpplHbRioBAdhIpdLWaKJgSjNSh1o9sPEWmMZgFvg9OJBHp5cWhtcCQ1oAXGaWXnLAI4M0IvjKF2hnxy0AGib9SwDClTMFZSGWW9vYLcM1Fn7U5yKgRUDvdH1atHL4qPWZpc4NIHe6KoSLw3oj9rZ7SMp6ApdA5oK+iNKGji/e/JuAJoKpAFQXcFr7v8K5vkvV7BpMxVzjVMxcG9gtwy4gtIw61kGqNex3ljUxZ9fx98NSSqPPDQk0IAWAG0zbxlA7+arJdP/3KBJ9YUwYDWl/XGyOvamTanSwCc0zTzjYg4DMZFoixEM/O9gclCMZm3OhYqoWQyp6+G0zfkQtYrhVJuQ9fE8JzY1JTShjSsvx/Mvkw6UwsI40QMAAAAASUVORK5CYII="),
        ExportMetadata("BigImageBase64", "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"),
        ExportMetadata("BackgroundColor", "#FFFFFF"),
        ExportMetadata("PrimaryFontColor", "#000000"),
        ExportMetadata("SecondaryFontColor", "#555555"),
        ExportMetadata("CliCommandName", "schema-as-code"),
        ExportMetadata("CliWorkflowType", "SchemaAsCode.SchemaAsCodeCliWorkflow")]
    public class SchemaAsCodePlugin : PluginBase
    {
        public override IXrmToolBoxPluginControl GetControl()
        {
            return new SchemaControl();
        }
    }
}
