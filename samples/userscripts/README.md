# Example user scripts

A ready-made script folder for the Toolset's **`Scripts ▾`** menu. Point the
Toolset at this folder (or at a copy of it) and every `.sql` file below shows up
as a menu item; every subfolder becomes a submenu.

## Use it

1. Open the Toolset panel on a database.
2. **`⚙ Options` → `Script folder…`** → pick this `samples/userscripts` folder.
3. Open **`Scripts ▾`**. Clicking a script loads it into a query **without
   running it** — exactly like *Select Top 100*. Read it, adjust it, then run it
   yourself.

The folder is rescanned automatically (**Options → Auto-scan**, default every
15 minutes) and on demand via **`⟳ Refresh scripts`** at the bottom of the menu.

<p align="center">
  <a href="../screen-scripts.png"><img src="../screen-scripts.png" width="430" alt="The Scripts menu built from this folder"></a><br>
  <sub>This folder, as the Toolset shows it.</sub>
</p>

## What the menu looks like

```
Scripts ▾
├── Health        ▸ ─ Active requests / Blocking sessions / Top waits
├── Space         ▸ ─ Database file sizes / Table sizes
├── Indexes       ▸ ─ Fragmentation / Missing indexes / Unused indexes
├── Maintenance   ▸ ─ Backup ▸ ─ Full backup template
│                 │             Last backup times
│                 │             Log backup template
│                 ├─ Statistics ▸ ─ Stale statistics
│                 │                 Update statistics template
│                 └─ Rebuild fragmented indexes
├── Schema        ▸ ─ Find column everywhere / Foreign keys of table
│                     Object dependencies
├── Quick row counts
├── Server overview
├──────────────────────
└── ⟳ Refresh scripts
```

## Naming conventions the scanner understands

| On disk | In the menu | Why |
| --- | --- | --- |
| `01_Health/` | `Health` | a leading `01_` / `02-` orders the entry, then is stripped |
| `Blocking_sessions.sql` | `Blocking sessions` | underscores become spaces, `.sql` is dropped |
| `.git/`, `bin/`, `obj/`, hidden files | *(not shown)* | ignored |
| an empty folder | *(not shown)* | folders with no scripts are skipped |

Only `.sql` files are picked up, up to 1 MB each, 4 subfolder levels deep by
default (**Options → Scan every / depth** settings live in `settings.ini`).

## About these scripts

They are read-only diagnostics except where the file name says `*_template.sql`:
those either generate statements for you to review (`Rebuild_fragmented_indexes`,
`Update_statistics_template`) or need a path edited before they do anything
(`Full_backup_template`, `Log_backup_template`). A few start with a `DECLARE`
you are meant to edit — the comment at the top of each file says which.

Everything here targets SQL Server 2016 or later.
