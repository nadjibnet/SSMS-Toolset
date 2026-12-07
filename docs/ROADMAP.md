# SSMS-Toolset — Phased Roadmap

The project is built in small, independently testable phases. Each phase ends
with a commit and a **manual validation checkpoint** so you can confirm it works
in SSMS 22 before we build on top of it.

Legend: ☐ not started · ◐ in progress · ☑ done & validated

---

## Phase 0 — Repository foundation  ☑
Repo hygiene and the plan itself. Nothing to run yet.

- License (MIT), `.gitignore`, `.editorconfig`
- `README.md`, `ARCHITECTURE.md`, `CONTRIBUTING.md`, this roadmap
- **Validation:** review the plan & architecture.

## Phase 1 — POC: an extension that loads in SSMS 22  ☑
Prove the full build → package → install → load pipeline.

- Minimal VSIX (`AsyncPackage`) with one command under the **Tools** menu that
  shows a message box.
- `build/build.ps1`, `build/install.ps1`, `build/uninstall.ps1`.
- **Validation:** install into SSMS 22, see the menu item, click it, see the box.

## Phase 2 — Context menu on **database nodes only**  ☑
Hook the Object Explorer.

- `.vsct` command placed in the database-node context menu, filtered so it only
  appears on database nodes (not servers, folders, tables, …).
- Read the selected node and prove detection by showing
  `Server / Database` of the clicked node.
- **Validation:** right-click a database → the item appears; right-click a table
  or the server → it does **not**.

## Phase 3 — Dockable WPF tool window  ☑
The ADS-style panel shell.

- `ToolWindowPane` hosting a WPF `UserControl` (MVVM). Opens dockable next to the
  query editor, like a new query window.
- Static UI only (header, search box, tree placeholder).
- **Validation:** menu item opens a dockable, re-dockable, closable panel.

## Phase 4 — Use the selected database's connection  ☑
Wire real context into the panel.

- Capture the selected node's connection (server, database, auth) and display the
  live identity in the panel header.
- Open a **New Query** window bound to that same connection (the SSMS way).
- **Validation:** panel shows the correct server/db; "New Query" opens already
  connected to that database.

## Phase 5 — Core tools (Azure Data Studio "manage"-style)  ☑
The actual value. Each tool is its own small commit.

- Object list + **search** (tables, views, stored procedures, functions).
- Per-object actions:
  - **Select Top 100** / **Select Top 1000** → new query window, executed.
  - **Script as CREATE / definition** (get definition).
  - (later) Edit Top 200, script DROP, properties, etc.
- **Validation:** search finds objects; each action produces correct SQL against
  the selected database's connection.

## Phase 6 — Packaging, installer & CI  ◐
Make it easy for others to install.

- Polished scriptable install/uninstall (`build/install.ps1`, `build/uninstall.ps1`). ☑ Install
  = **copy the extension folder** into the SSMS per-user Extensions directory
  (`%LocalAppData%\Microsoft\SSMS\<version>\Extensions\SsmsToolset\`) and restart
  SSMS. (`VSIXInstaller.exe` is *not* a reliable path for SSMS extensions.)
- A double-click **installer** (WiX or Inno Setup) that unpacks the VSIX payload
  into that Extensions folder and offers uninstall. — *not done*
- GitHub Actions: build the VSIX and attach it to releases. — *not done*
- **Validation:** a fresh machine can install from a release artifact.

---

## Shipped after the initial phases

Features added once the panel was working. Each one is validated by hand in
SSMS 22 before release (there is no headless way to test the host interop).

### User script folder → `Scripts ▾` menu  ☑ (v0.3.0, issue #4)
- A folder of the user's own `.sql` files, scanned in the background and mirrored
  into a menu: subfolders become submenus, `01_` prefixes order and are stripped.
- Configurable scan period (**Options → Auto-scan**, default 15 min) plus a manual
  **`⟳ Refresh scripts`**; the menu is only rebuilt when the folder actually
  changed, and never while it is open.
- Clicking a script opens it in a query **without executing it**.
- `Data/ScriptFolderScanner.cs`, `Data/ScriptFolderNode.cs`, `UI/ScriptMenuBuilder.cs`.
- Example library: [`samples/userscripts`](../samples/userscripts).

### Visual SELECT builder  ☑ (v0.5.0, issue #6)
- A **Builder** tab: tables on a diagram, joins proposed from the real foreign
  keys, a column grid (alias, output, sort, filters) and the generated SQL.
- Join type switchable per join; manual joins for views and missing keys; a table
  with no join path becomes a `CROSS JOIN` under a visible warning.
- **Open in query** delivers without executing; **Run** executes in the Query tab.
- Table picker matches any part of a name, completes inline and auto-selects the
  last remaining candidate, debounced so large databases stay responsive.
- `Data/SelectQuery.cs`, `Data/SelectQueryBuilder.cs`, `Data/SchemaMetadataService.cs`,
  `UI/ToolsetPanelControl.Builder.cs`.

### Smaller additions
- **Clear** button on the Query tab (empties the editor and the results).

## Non-goals (for now)
- Supporting SSMS 20 / 21 (they are on a different shell version). Targeting
  SSMS 22 keeps the model simple; multi-version support can come later.
- Replacing SSMS features that already work well.
