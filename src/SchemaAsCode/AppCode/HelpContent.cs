namespace SchemaAsCode.AppCode
{
    /// <summary>The help shown by F1</summary>
    public static class HelpContent
    {
        public const string Text = @"SCHEMA AS CODE

Creates and updates the tables, columns, choices, status reasons, relationships and keys that a
project's schema/ folder describes in TypeScript, in a development environment. The project's build
(pnpm build, or pnpm schema:build) writes dist/schema.json; this tool reads that file.

HOW TO WORK
1. In the repository: edit schema/, then pnpm build.
2. Here: Choose repo folder... (remembered per environment), then Reload from repo and org (F5).
3. Read the list: every difference with the environment, grouped by table.
4. Tick what to push, then Push ticked. A preview shows everything first.
5. In the repository: pnpm test:dataverse checks the environment matches the files.

WHAT THE STATES MEAN
  Ready              Can be pushed. Ticked by default.
  Same               The environment already matches (shown with Show unchanged).
  Blocked            Dataverse doesn't allow it, or it waits for a change that can't be made.
                     The details say why and what to do (for example: a column's type can't
                     change - add a new column, copy the data, delete the old one).
  Adopt              Exists here but outside the solution. Adopting adds it. Never ticked by default.
  Needs confirmation Can't be undone (a date behavior change, a key made again). Confirmed like a delete.
  Delete candidate   In the solution, not in the files. Never ticked by default.

SAFETY
- Development and test only: you are asked once per environment address; environments labelled
  PROD are refused. An environment where the solution is managed is refused: it gets managed
  imports.
- Deletes: blocked until allowed for that environment: click ""Deletes: blocked"" on the context line
  (or Settings > Allow deletes here). Each delete is listed with its data counted live, and you type
  the environment's name to confirm.
- Only components in the schema's solution, unmanaged, custom and named with the project's prefix
  are ever offered for deletion. One that is also in another solution is only taken out of this
  one, never deleted.
- The tool never creates a publisher, and never touches managed components.
- One solution belongs to one schema: its description holds the line
  ""Schema as Code: <key> (<id>)"". A solution made by hand is claimed once, with confirmation.

AFTER A FAILURE
Every change is safe to run again. Reload shows what is left; Push finishes the job. If only the
publish failed, Settings > Publish again retries it.

GOOD TO KNOW
- Names can't change in Dataverse. A renamed column (previously: ""...""): push the new one, copy
  the data, then delete the old one in a later push.
- Status reasons, choices: values never change; a new value is a new option.
- Lookups: the target can't change. Customer lookups point to accounts and contacts.";
    }
}
