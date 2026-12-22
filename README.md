# Schema as Code

An XrmToolBox plugin that creates and updates Dataverse **tables, columns, choices, status reasons,
relationships and keys** from the `dist/schema.json` a project's TypeScript schema builds
(Power Platform starter: `schema/*.ts`, `pnpm build`). Nobody edits XML; the solution exported
afterwards carries the result to test and prod. Version 0.5.3.

**Documentation**: [Schema as Code documentation](https://tc-program-integration.github.io/docs/tools/plugins/schema-as-code/)

## How to work
A 4-step guided flow walks through the work (**Get schema → Check → Review → Update**), with the **Theme** toggle (5 themes + Follow Windows), environment chip, **Help** (`F1`), and **More** (`Allow deletes here`, `Reload from repo and org (F5)`, `Publish again`, `Forget environment answers...`, `Theme`) at the top and **Back** / primary action at the bottom.
1. In the repository: edit `schema/`, then `pnpm build` (or `pnpm schema:build`).
2. In XrmToolBox, connected to a **development** environment: choose or paste your repo folder on **Get schema** (remembered per environment; choosing while connected reloads right away), confirm **Development or test** and review the deletes policy on **Check**, then run **Reload from repo and org** (`F5`).
3. On **Review**, click the summary tiles (*Ready to push*, *Confirm / delete*, *Blocked / invalid*, *All differences* / *All rows* when **Show unchanged** is ticked), filter by search text or table, or use **Reset ticks** / **Clear** / **Reload**. Select a row to see each field as `old -> new`, or why it is blocked and what to do.
4. Tick changes, click **Next (N)**, review the summary, and click **Push N change(s)**: if deletes or `NeedsConfirmation` changes are ticked, live data counts & environment-name-typed confirmation run first, followed by a pre-apply drift re-scan, the push preview, apply, and publish (twice when deletes are included); afterward, a results card offers **View log...**, **Retry publish**, **Back to review**, and **Reload and check again**.
5. In the repository: `pnpm test:dataverse` checks the environment matches the files.

## What it does
- **Reads** `dist/schema.json` (format 1; a newer format is refused with "update Schema as Code"),
  then the environment: the publisher, the solution and its components, every table, choice and
  relationship concerned (unpublished changes included), the enabled languages.
- **Plans** each change with a state:

| State | Meaning |
|---|---|
| Ready | Can be pushed; ticked by default |
| Same | Already matches (hidden unless **Show unchanged**) |
| Blocked | Dataverse doesn't allow it (a column's type, a name, a lookup's target, ownership, turning notes or activities off, changing primary column, switching choice global/local, unsetting `PrimaryImage`, a key's name, or publisher/solution/language/managed blockers), or it waits for a change that can't be made. The details give the remedy |
| Adopt | Exists here but outside the solution; adopting adds it (without its subcomponents). Never ticked by default, nor what waits for it |
| Needs confirmation | Can't be undone or claims ownership: a date behavior change (user-local to date-only), a key made again with other columns, or claiming a pre-existing solution (`ClaimSolution`) |
| Delete candidate | In the solution, not in the files (`Take out of solution` when also in another unmanaged solution). Never ticked by default |

- **Applies** in a fixed order (solution / `ClaimSolution`, `Adopt`, choices, tables, columns, status reasons, relationships,
  keys, updates, publish, then confirmed deletes and a second publish), one request at a time.
  Updates read the current definition and change only what the plan says, with `MergeLabels`.
  A failure skips what waits for it; the rest goes on. Every change is safe to run again.
- **Creates the solution** when it is missing, under the existing publisher (never creates a
  publisher), and marks it `Schema as Code: <key> (<id>)`: one solution belongs to one schema.

## Safety
- **Development and test only**: confirmed inline on **Check** (or asked once per address); environments labelled PROD refused; an
  environment where the schema's solution is managed is refused (it gets managed imports).
- **Deletes**: off until allowed for that environment: toggle **Deletes: blocked** / **Deletes: allowed** directly on the **Check** or **Review** screen (or **More > Allow deletes here**). Delete rows turn bold red when enabled. Each one is listed with its data counted live, and you type the environment's name to go ahead.
- **Only components in the schema's solution, unmanaged, custom and named with the project's
  prefix** are ever offered for deletion. One that is also in another unmanaged solution is only
  taken out of this one. Lookups go with their relationship; columns Dataverse makes itself are
  never touched.
- **French** (or any language the schema uses) must be enabled, or nothing is pushed: its labels
  would be lost.
- Managed components are never changed.

## CLI workflow
Run `xtb run schema-as-code` using the `TC-Program-Integration/XrmToolBox` fork CLI host (omit the subcommand to run `validate` by default, or use the interactive CLI menu):
- `validate` (`--repo`/`-r`, default `.`): offline validation of `dist/schema.json`.
- `scan` (alias `plan`, `--repo`/`-r`): scan `dist/schema.json` against the connected Dataverse environment.
- `push` (alias `apply`, `--repo`/`-r`, `--allow-deletes`/`-d`, `--include "a;b"`, `--env-type dev|prod`): review, confirm, and push schema changes to a dev/test environment (with pre-apply drift re-scan).

Supports `--json` output and `--non-interactive` fail-closed safety guards (exit codes: `0` success, `1` error/failed apply, `2` invalid command or option, `4` not connected, `5` blocked production/unclassified environment or disabled deletes, `130` cancelled).

## What's new

### 0.6.0

- **CLI `push --include`**: also ticks the changes named (by name or path, separated by semicolons), so an Adopt or a delete, never ticked by default, can be pushed headless. Deletes still need `--allow-deletes` and the typed confirmation (`--confirm-text`).

### 0.5.3
- **NuGet.org & Tool Library packaging**: embedded 80×80 plugin icon (`assets/icon.png`), added Tool Library `.nuspec` metadata (`owners`, `iconUrl`, `summary`, `releaseNotes`, `copyright`), and enabled automated NuGet.org Trusted Publishing.

### 0.5.2
- **Plugin metadata**: set plugin author to Mohammed Elhasnaoui.
- **CLI workflow (`xtb run schema-as-code`)**: `validate`, `scan`, and `push` commands, interactive CLI session, `--json` output, and 7 CLI checks (`tools/checks/CliWorkflowChecks.cs`).

### 0.5.1
- **Rounded buttons**: all guided UI and shared kit dialog buttons render with antialiased rounded corners and focus rings (`FlatButton` and `XrmTools.UI` v1.4.1).

### 0.5.0
- **Theme toggle and 5 themes**: header theme toggle and **More > Theme** submenu with 5 explicit themes (**Light**, **Dark**, **Midnight**, **Forest**, **Sand**) plus **Follow Windows**, and dark-mode dialog/list styling.

### 0.4.0
- **Guided 4-step UI**: replaced the 3-step toolbar, context strip, banner, and start page with **Get schema → Check → Review → Update**, clickable `StatTile` cards, inline environment confirmation, and a post-push results card.

### 0.3.0
- **Unified header and compact banners**: shared workspace context strip and slimmer notices (later evolved into the 0.4.0 guided UI).

### 0.2.1
- Files and images: Dataverse always reports them as not searchable, so a `"searchable": true` in an older `dist/schema.json` is no longer offered as an update on every scan.
- **Forget environment answers** also clears saved `DeletesAllowed` settings even when no environment-type answers are saved; updated starter contract fixtures.

### 0.2.0 (historical)
- Initial UI rework introducing the start page, 3-step toolbar, next-step banner, notice bar, and table-grouped columns (superseded by the 0.4.0 guided UI).

## Install

- **XrmToolBox Tool Library / NuGet**: install `TCProgramIntegration.SchemaAsCode` once published to NuGet / the XrmToolBox Tool Library.
- **GitHub Releases**: download `SchemaAsCode-v*.zip` from [Releases](https://github.com/TC-Program-Integration/SchemaAsCode/releases), extract `SchemaAsCode.dll` into `%AppData%\MscrmTools\XrmToolBox\Plugins`, run `Unblock-File` on it if downloaded via browser, and restart XrmToolBox.
- **Compatibility**: the plugin GUI runs on **standard upstream XrmToolBox** as well as the `TC-Program-Integration/XrmToolBox` fork. Headless and interactive CLI commands (`xtb run schema-as-code`) require the `TC-Program-Integration/XrmToolBox` fork CLI host (`XrmToolBox.Cli.exe`).

## Build
Clone with submodules: `git clone --recurse-submodules https://github.com/TC-Program-Integration/SchemaAsCode.git` (or `git submodule update --init` after a plain clone).
The shared kit `XrmTools.UI` lives in `external/XrmTools.UI` (or sibling `XrmTools.UI`; override with `XrmToolsUIDir`).
Building requires `XrmToolBox.Extensibility.dll` from the `TC-Program-Integration/XrmToolBox` fork (resolved from `external\XrmToolBox\...`, a sibling `XrmToolBox` repo next to `XrmTools` (`..\..\..\..\XrmToolBox\...` from `src\SchemaAsCode`), or `-p:XrmToolBoxExtensibilityDll=<path>`).
`dotnet build SchemaAsCode.sln -c Release -m:1`. A plain `dotnet build` (Debug) of
`src/SchemaAsCode` copies the DLL to `%AppData%\MscrmTools\XrmToolBox\Plugins` when that folder exists (override with `-p:DeployToXrmToolBox=false`). One DLL, nothing
besides what XrmToolBox ships (CLI usage requires the fork CLI host).

## Code
| Part | Files |
|---|---|
| Plugin entry point & CLI metadata | `src/SchemaAsCode/SchemaAsCodePlugin.cs` |
| `dist/schema.json` contract | `src/SchemaAsCode/AppCode/Contract/` |
| The model both sides fill | `src/SchemaAsCode/AppCode/Model/` |
| Reading the environment (SDK metadata) | `src/SchemaAsCode/AppCode/Reading/` |
| Planning (pure, no SDK) | `src/SchemaAsCode/AppCode/Planning/` |
| Requests, applying, publish, data counts (SDK metadata) | `src/SchemaAsCode/AppCode/Applying/` |
| CLI workflow (`validate`, `scan`, `push`, interactive session) | `src/SchemaAsCode/AppCode/SchemaAsCodeCliWorkflow.cs` |
| Tick rules, stale detection, settings, dev/test rule, help, errors | `src/SchemaAsCode/AppCode/` |
| Screen, guided 4-step workflow, dialogs | `src/SchemaAsCode/SchemaControl*.cs`, `src/SchemaAsCode/UI/Guided/`, `src/SchemaAsCode/Forms/` |

## Checks
`dotnet run --project tools/checks/SchemaChecks.csproj -c Release` (requires the fork `XrmToolBox.Extensibility.dll`) runs 131 checks across 7 suites against a fake Dataverse that keeps real SDK metadata and answers every request the tool sends:
- the contract (`ContractChecks`), on the starter's golden fixtures (`tools/checks/fixtures`, guarded by the same hash as the starter's `test/fixtures/schema/HASH`);
- a **round trip** (`RoundTripChecks`) of both fixtures (push everything, read back, plan again: all Same);
- planner rules (`PlannerChecks`): each blocked rule, option and status changes, keys, date behavior, renames (`previously`), deletes, adoption, solution ownership, file/image searchability, and refused environments;
- safety & execution (`SafetyChecks`): the dev/test rule, the publish, live counts, failures that skip what waits for them, and retries while another customization runs;
- CLI workflow (`CliWorkflowChecks`): `validate`, `scan`, and `push` (including non-interactive guards);
- guided UI & logos (`UiChecks`, `LogoChecks`): tick rules, guided 4-step layout, 5-theme switching, and plugin icons.

File/image searchability behavior has been observed against a real environment (v0.2.1); four Dataverse metadata details remain unpinned in code and should be verified on a real run: the root behavior a new table gets in its solution, updates of choice columns with their option set left out, the exact cascade values Dataverse accepts, and the `"customization in progress"` fault code (currently matched by message in `SchemaApplier.IsBusy`).

## License

Licensed under the [MIT License](LICENSE).
