# SSMS-Toolset

**Latest release: [v0.5.5](https://github.com/nadjibnet/SSMS-Toolset/releases/tag/0.5.5)** &nbsp;·&nbsp; [⬇ Download VSIX](https://github.com/nadjibnet/SSMS-Toolset/releases/download/0.5.5/SsmsToolset_0.5.5.vsix)

An open-source extension for **SQL Server Management Studio 22** that adds an
**Azure Data Studio–style set of database tools** to the Object Explorer.

Right-click a **database** in Object Explorer → open a dockable panel (like a new
query window) that uses that database's own connection, where you can:

- 🔍 quickly **search** database objects (tables, views, stored procedures, functions)
- 📄 **script / get definition** of an object
- ▶️ **Select Top 100** / **Select Top 1000** into a new query window
- 🔗 build a **multi-table SELECT visually** — drop tables on a diagram, joins come
  from the real foreign keys, tick columns, add filters and sorting, then open the
  generated SQL in a query
- 📁 keep your **own `.sql` script folder** as a menu — it is scanned automatically
  (folders become submenus), and clicking a script opens it in a new query
  (ready-made examples in [`samples/userscripts`](samples/userscripts))
- …and more tools over time (see the roadmap).

## Screenshots

<sub>Click any image to view it full size.</sub>

<table>
  <tr>
    <td width="50%" align="center" valign="top">
      <a href="samples/screen-1.jpg"><img src="samples/screen-1.jpg" width="420" alt="Launch from Object Explorer"></a><br>
      <sub><b>Launch</b> — right-click a database in Object Explorer &rarr; <b>SSMS Toolset</b></sub>
    </td>
    <td width="50%" align="center" valign="top">
      <a href="samples/screen-3.jpg"><img src="samples/screen-3.jpg" width="420" alt="Objects browser and row actions"></a><br>
      <sub><b>Objects browser</b> — search, type filters, Columns/Params with <code>[pk]</code>/<code>[fk]</code> markers, and per-row actions</sub>
    </td>
  </tr>
  <tr>
    <td width="50%" align="center" valign="top">
      <a href="samples/screen-4.jpg"><img src="samples/screen-4.jpg" width="420" alt="Full definition (sp_help)"></a><br>
      <sub><b>Full definition</b> — <code>sp_help</code> result sets shown as titled, copyable cards</sub>
    </td>
    <td width="50%" align="center" valign="top">
      <a href="samples/screen-2.jpg"><img src="samples/screen-2.jpg" width="420" alt="Options menu"></a><br>
      <sub><b>Options</b> — dark/light theme, open queries in a new SSMS query or the built-in tab, optional Columns/Params column</sub>
    </td>
  </tr>
  <tr>
    <td width="50%" align="center" valign="top">
      <a href="samples/screen-builder.png"><img src="samples/screen-builder.png" width="420" alt="Visual SELECT builder"></a><br>
      <sub><b>Builder</b> — tables on a diagram, joins taken from the foreign keys, column grid, and the SQL it writes for you</sub>
    </td>
    <td width="50%" align="center" valign="top">
      <a href="samples/screen-scripts.png"><img src="samples/screen-scripts.png" width="420" alt="User scripts menu"></a><br>
      <sub><b>Scripts</b> — your own <code>.sql</code> folder, auto-scanned into a menu with submenus</sub>
    </td>
  </tr>
</table>

> **Status:** early development, but usable — the panel, object tools, query
> builder and user scripts all run inside SSMS 22 today. See
> [`docs/ROADMAP.md`](docs/ROADMAP.md) for what is done and what is next.

---

## The Builder tab

A visual SELECT designer, in the spirit of the Visual Studio query designer:

1. Pick a table in the picker — type **any part** of the name, the list filters as
   you go, and a single remaining match is selected for you. **Add table** puts it
   on the diagram.
2. Add the next table: every **foreign key** between it and a table already on the
   diagram becomes a join, drawn as a labelled line. Click the label to switch
   between `INNER` / `LEFT` / `RIGHT` / `FULL`, or to remove the join. No foreign
   key (or a view)? Use **Add join…** to pair two columns by hand.
3. Tick the columns you want. Each one becomes a grid row where you set an alias,
   whether it is in the `SELECT` list, sorting, and filters. A filter can be
   written as `> 1000` or `LIKE 'A%'`, or as a bare value — `Paris` becomes
   `= 'Paris'`, `NULL` becomes `IS NULL`.
4. The SQL is regenerated as you work. **Open in query** sends it to a new query
   — connected, *not executed*, like *Select Top 100* — and **Run** executes it in
   the Query tab.

A table that ends up with no join path is still added, but as a `CROSS JOIN` under
an explicit `-- WARNING` comment, so a cartesian product can never happen quietly.

## Your own scripts

Point **`⚙ Options` → `Script folder…`** at a folder of `.sql` files and the
**`Scripts ▾`** menu mirrors it: subfolders become submenus, `01_` prefixes order
the entries and are stripped from the labels, underscores become spaces. The
folder is rescanned on a configurable period (**Auto-scan**, default 15 minutes)
and on demand with **`⟳ Refresh scripts`**. Clicking a script opens it in a query
without running it. There is a ready-made library to try in
[`samples/userscripts`](samples/userscripts).

---

## Requirements

- Windows
- **SQL Server Management Studio 22** (built on the Visual Studio 2026 shell)
- To build from source: **Visual Studio 2022/2026 with the "Visual Studio
  extension development" workload**, or just an MSBuild/.NET toolchain (the VSIX
  build targets come from the `Microsoft.VSSDK.BuildTools` NuGet package).

## Install (once releases exist)

Extensions are installed by copying the extension folder into SSMS's per-user
Extensions directory and restarting SSMS:

```powershell
# from a build or release payload
./build/install.ps1
./build/uninstall.ps1
```

Then restart SSMS 22. If you downloaded the package from the internet, **Unblock**
the zip (file → Properties → Unblock) before extracting, or the shell may refuse
to load the assemblies.

> `VSIXInstaller.exe` is **not** a reliable way to install SSMS extensions — the
> folder-copy above is the supported community approach.

## Build from source

```powershell
./build/build.ps1        # restores + builds the VSIX into ./artifacts
```

See [`CONTRIBUTING.md`](CONTRIBUTING.md) and [`ARCHITECTURE.md`](ARCHITECTURE.md).

## Security & privacy

This extension is designed to keep your credentials and data where SSMS already
keeps them:

- **Connection is inherited from SSMS.** The panel reuses the connection SSMS has
  already authenticated for the database you right-clicked — you are never prompted
  for credentials again, and the tool does not manage its own login.
- **Nothing sensitive is persisted.** The connection string (including a SQL-auth
  password, when that auth mode is in use) is held **in memory only**, for the life
  of the panel. The only file the tool writes to `%LocalAppData%\SsmsToolset\` is
  `settings.ini`, which stores **UI preferences only** (theme, query target, column
  toggles, and the path of your script folder) — never connection or credential data.
- **No logging.** The tool has no log files and writes no diagnostic/telemetry data,
  so credentials and query contents cannot leak through logs.
- **`TrustServerCertificate` is enabled** for the tool's own reconnection to the
  database, matching typical SSMS usage. This trusts the server certificate without
  chain validation; it reconnects only to the same server SSMS already trusts.
- **No temp files.** Opening generated SQL in a *new SSMS query* creates an
  untitled in-memory query and injects the text directly — nothing is written to
  disk unless you choose to Save.
- **Exports are plaintext.** *Copy* and *Export CSV* on the Query tab write the
  result rows you chose to export as plaintext (clipboard / `.csv`). Treat those
  outputs as sensitive if the underlying data is.

## Honest disclaimer

Microsoft classifies **third-party SSMS extensions as unsupported** — SSMS does
not block them from loading, but Microsoft won't investigate issues involving
them, and an SSMS update can break the interop this extension relies on. This
project is a community effort, provided as-is under the [MIT license](LICENSE).
It is not affiliated with or endorsed by Microsoft.

## License

[MIT](LICENSE) © SSMS-Toolset contributors
